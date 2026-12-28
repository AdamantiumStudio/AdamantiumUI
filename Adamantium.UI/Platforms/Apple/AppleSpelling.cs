using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Apple.ObjectiveC;
using Adamantium.UI.Core.Text;

namespace Adamantium.UI.Platforms.Apple;

/// <summary>The spelling and word completion of Apple's systems: the dictionaries of their languages and the user's own
/// words. A language is matched by its tag, then by its first subtag. Called from any thread; one at a time. The system
/// tells no next word.</summary>
internal abstract class AppleSpelling : ISpellChecker, IWordPredictor
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _matched = new(StringComparer.OrdinalIgnoreCase);
    private string[] _languages;

    public bool Supports(string language) => Ask(language, _ => true, false);

    public IReadOnlyList<TextRange> Check(string text, string language)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        List<TextRange> found = [];
        for (var from = 0; from < text.Length;)
        {
            // Word by word: words to complete may be waited for on the elements' thread meanwhile.
            var start = from;
            var misspelled = Ask(language, native => FindMisspelled(text, start, native), default);
            // It may start over at the end.
            if (misspelled.Length == 0 || misspelled.Start < from)
                break;

            found.Add(misspelled);
            from = misspelled.End;
        }

        return found;
    }

    public IReadOnlyList<string> Suggest(string word, string language) => string.IsNullOrEmpty(word)
        ? []
        : Ask<IReadOnlyList<string>>(language, native => Guess(word, native), []);

    public void IgnoreAll(string word, string language)
    {
        if (!string.IsNullOrEmpty(word))
            InPool(() => Ignore(word));
    }

    public void AddToDictionary(string word, string language)
    {
        if (!string.IsNullOrEmpty(word))
            InPool(() => Learn(word));
    }

    public async Task<IReadOnlyList<string>> CompleteAsync(string language, string start,
        IReadOnlyList<string> previousWords, int count, CancellationToken cancellation)
    {
        IReadOnlyList<string> words = [];
        if (!string.IsNullOrEmpty(start) && count > 0)
        {
            await RunCompletionAsync(
                () => words = Ask(language, native => Complete(start, native).Take(count).ToList(), []), cancellation);
        }

        return words;
    }

    public Task<IReadOnlyList<string>> CorrectAsync(string language, string word, IReadOnlyList<string> previousWords,
        int count, CancellationToken cancellation) => string.IsNullOrEmpty(word) || count <= 0
        ? Task.FromResult<IReadOnlyList<string>>([])
        : Task.Run(() => (IReadOnlyList<string>)Suggest(word, language).Take(count).ToList(), cancellation);

    public Task<IReadOnlyList<string>> PredictNextAsync(string language, IReadOnlyList<string> previousWords, int count,
        CancellationToken cancellation) => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>The languages the system checks, as it names them (en_GB).</summary>
    protected abstract string[] FindLanguages();

    /// <summary>The next misspelled word from <paramref name="start"/> on, in a language of the system's; empty for
    /// none.</summary>
    protected abstract TextRange FindMisspelled(string text, int start, string language);

    /// <summary>What <paramref name="word"/> may have been meant as, the likeliest first.</summary>
    protected abstract string[] Guess(string word, string language);

    /// <summary>Runs <paramref name="complete"/> on the thread the system completes words on: any, unless it says
    /// otherwise.</summary>
    protected virtual Task RunCompletionAsync(Action complete, CancellationToken cancellation) =>
        Task.Run(complete, cancellation);

    /// <summary>The words <paramref name="start"/> may go on to, the likeliest first.</summary>
    protected abstract string[] Complete(string start, string language);

    /// <summary>Takes <paramref name="word"/> as spelled right until the application ends.</summary>
    protected abstract void Ignore(string word);

    /// <summary>Adds <paramref name="word"/> to the user's dictionary.</summary>
    protected abstract void Learn(string word);

    private T Ask<T>(string language, Func<string, T> ask, T none)
    {
        var answer = none;
        InPool(() =>
        {
            if (Match(language) is { } native)
                answer = ask(native);
        });
        return answer;
    }

    private void InPool(Action action)
    {
        lock (_gate)
        {
            var pool = ObjCRuntime.PushAutoreleasePool();
            try
            {
                action();
            }
            finally
            {
                ObjCRuntime.PopAutoreleasePool(pool);
            }
        }
    }

    private string Match(string language)
    {
        if (string.IsNullOrEmpty(language))
            return null;

        if (_matched.TryGetValue(language, out var known))
            return known;

        _languages ??= FindLanguages();
        var tag = language.Replace('-', '_');
        var primary = tag.Split('_')[0];
        var match = Find(name => name.Equals(tag, StringComparison.OrdinalIgnoreCase)) ??
                    Find(name => name.Equals(primary, StringComparison.OrdinalIgnoreCase)) ??
                    Find(name => name.StartsWith(primary + "_", StringComparison.OrdinalIgnoreCase));
        _matched[language] = match;
        return match;
    }

    private string Find(Predicate<string> predicate) => Array.Find(_languages, predicate);
}
