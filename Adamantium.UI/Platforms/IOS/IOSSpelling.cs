using System;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Text;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>The spelling of iPadOS, by one checker of the application's: the words it ignores are that one's.</summary>
internal sealed class IOSSpelling(IApplicationPlatform platform) : AppleSpelling
{
    private IntPtr _checker;

    private IntPtr Checker => _checker != IntPtr.Zero ? _checker : _checker = UITextChecker.Create();

    protected override string[] FindLanguages() => UITextChecker.Languages;

    protected override TextRange FindMisspelled(string text, int start, string language)
    {
        var found = UITextChecker.FindMisspelled(Checker, text, start, language);
        return found.IsFound ? new TextRange((int)found.Location, (int)found.Length) : default;
    }

    protected override string[] Guess(string word, string language) => UITextChecker.Guess(Checker, word, language);

    // Asked on any other than the main thread, iPadOS answers with no words at all.
    protected override Task RunCompletionAsync(Action complete, CancellationToken cancellation) =>
        platform.InvokeAsync(complete);

    protected override string[] Complete(string start, string language) =>
        UITextChecker.Complete(Checker, start, language);

    protected override void Ignore(string word) => UITextChecker.Ignore(Checker, word);

    protected override void Learn(string word) => UITextChecker.Learn(word);
}
