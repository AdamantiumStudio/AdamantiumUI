using System.Linq;

namespace Adamantium.UI.Markup.CodeGeneration;

public static class ResolvedTypeExtensions
{
    /// <summary>Whether <paramref name="owner"/> has an attached property of the name: a static setter of the element and
    /// the value.</summary>
    public static bool Attaches(this IResolvedType owner, string property) =>
        owner.Members.Any(member => member.Name == "Set" + property && member.IsStatic
                                    && member.MemberKind == ResolvedMemberKind.Method && member.ParameterNames.Count == 2);

    /// <summary>The property an argument without a name goes to, marked <c>[DefaultProperty]</c>, or null.</summary>
    public static IResolvedProperty DefaultProperty(this IResolvedType extension) =>
        extension.FindPropertyWithAttribute("Adamantium.UI.Core.MarkupExtensions.DefaultPropertyAttribute", out var property)
            ? property
            : null;
}
