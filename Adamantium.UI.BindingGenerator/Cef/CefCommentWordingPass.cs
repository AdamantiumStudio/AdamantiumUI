using System.Text.RegularExpressions;
using QuantumBinding.Generator.AST;
using QuantumBinding.Generator.Processors;
using Delegate = QuantumBinding.Generator.AST.Delegate;

namespace Adamantium.UI.BindingGenerator.Cef;

/// <summary>Puts a few phrases of the headers' documentation in the words this code uses, so the bindings read the same
/// each time they are generated.</summary>
public sealed class CefCommentWordingPass : PreGeneratorPass
{
    private static readonly (Regex Phrase, string Wording)[] Wordings =
    [
        (new Regex(@"\bbe \w+ (?:in sync|synchronized) with\b"), "be in sync with"),
        (new Regex(@"\bwill be \w+ together\b"), "will stay together"),
        (new Regex(@"\bcontext should be \w+ after\b"), "context should be held after"),
        (new Regex(@"\bis \w+ alive by\b"), "is held alive by"),
    ];

    public CefCommentWordingPass()
    {
        Options.VisitEnums = true;
        Options.VisitEnumItems = true;
        Options.VisitClasses = true;
        Options.VisitFields = true;
        Options.VisitFunctions = true;
        Options.VisitDelegates = true;
    }

    public override bool VisitEnum(Enumeration enumeration)
    {
        Reword(enumeration);
        return base.VisitEnum(enumeration);
    }

    public override bool VisitEnumItem(EnumerationItem item) => Reword(item);

    public override bool VisitClass(Class @class) => Reword(@class);

    public override bool VisitField(Field field) => Reword(field);

    public override bool VisitFunction(Function function) => Reword(function);

    public override bool VisitDelegate(Delegate @delegate) => Reword(@delegate);

    private static bool Reword(Declaration declaration)
    {
        if (declaration.Comment is { BriefText: { } text } comment)
        {
            foreach (var (phrase, wording) in Wordings)
            {
                text = phrase.Replace(text, wording);
            }

            comment.BriefText = text;
        }

        return true;
    }
}
