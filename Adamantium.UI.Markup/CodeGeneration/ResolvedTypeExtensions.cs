using System.Linq;

namespace Adamantium.UI.Markup.CodeGeneration;

public static class ResolvedTypeExtensions
{
    /// <summary>Whether <paramref name="owner"/> has an attached property of the name: a static setter of the element and
    /// the value.</summary>
    public static bool Attaches(this IResolvedType owner, string property) =>
        owner.Members.Any(member => member.Name == "Set" + property && member.IsStatic
                                    && member.MemberKind == ResolvedMemberKind.Method && member.ParameterNames.Count == 2);
}
