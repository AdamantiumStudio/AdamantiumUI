using Adamantium.MacOS.AppKit;
using Adamantium.UI.Core.Text;
using Adamantium.UI.Platforms.Apple;

namespace Adamantium.UI.Platforms.MacOS;

/// <summary>The spelling of macOS, in one document of the application's: the words it ignores are that one's.</summary>
internal sealed class MacOSSpelling : AppleSpelling
{
    private nint _document;

    private nint Document => _document != 0 ? _document : _document = NSSpellChecker.CreateDocument();

    protected override string[] FindLanguages() => NSSpellChecker.Languages;

    protected override TextRange FindMisspelled(string text, int start, string language)
    {
        var (at, length) = NSSpellChecker.FindMisspelled(text, start, language, Document);
        return new TextRange(at, length);
    }

    protected override string[] Guess(string word, string language) => NSSpellChecker.Guess(word, language, Document);

    protected override string[] Complete(string start, string language) =>
        NSSpellChecker.Complete(start, language, Document);

    protected override void Ignore(string word) => NSSpellChecker.Ignore(word, Document);

    protected override void Learn(string word) => NSSpellChecker.Learn(word);
}
