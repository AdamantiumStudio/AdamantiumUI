using Adamantium.UI.Markup.AST;
using Adamantium.UI.Markup.AST.MarkupExtension;
using Adamantium.UI.Markup.AST.TypeReference;

namespace Adamantium.UI.Markup.CodeGeneration;

/// <summary>What markup writes as a binding - one answer for the transformer, which judges where one may stand, and the
/// generator, which builds it.</summary>
internal static class MarkupBindings
{
    private const string BindingFullName = "Adamantium.UI.Core.Data.Binding";

    /// <summary>A binding written in braces - <c>{Binding}</c>, <c>{MultiBinding}</c>, and <c>{Ancestor}</c> and
    /// <c>{Self}</c>, which are bindings too - or as an element: <c>&lt;Binding/&gt;</c>, <c>&lt;MultiBinding&gt;</c>,
    /// <c>&lt;Ancestor/&gt;</c>, <c>&lt;Self/&gt;</c>; told by name, as a <c>{ResourceReference}</c> is. And one of a
    /// type deriving from Binding (<see cref="DerivedBindingType"/>), told by its type.</summary>
    internal static bool IsBinding(IAumlAstNode node, ITypeResolver types) => node switch
    {
        AumlAstMarkupExtensionNode extension => IsBindingType(extension.TypeReference, types),
        AumlAstObjectNode element => IsBindingType(element.TypeReference, types),
        _ => false,
    };

    private static bool IsBindingType(IAumlAstTypeReference reference, ITypeResolver types) =>
        IsNamedBinding(reference) || DerivedBindingType(reference, types) != null;

    /// <summary>The type of a binding written under a name of its own - a type deriving from Binding, as a library's
    /// binding to its own kind of source - or null for the bindings markup knows by name and anything else.</summary>
    internal static IResolvedType DerivedBindingType(IAumlAstTypeReference reference, ITypeResolver types)
    {
        if (reference?.Name is null || IsNamedBinding(reference) || reference.Name == "TemplateBinding" || types == null)
        {
            return null;
        }

        var type = TypeOf(reference, types);
        return type != null && type.InheritsFrom(BindingFullName) ? type : null;
    }

    // Found as the transformer resolves a type, whether the reference is resolved yet or not: an extension written with no
    // prefix by its short name, one of an xml namespace by its short name there.
    private static IResolvedType TypeOf(IAumlAstTypeReference reference, ITypeResolver types)
    {
        if (string.IsNullOrEmpty(reference.Namespace))
        {
            return types.ResolveByShortName(reference.Name);
        }

        if (reference.IsXmlNamespaceDeclaration)
        {
            return types.GetResolvedAssemblyByXmlDefinition(reference.Namespace)?.GetTypeByShortName(reference.Name)
                   ?? types.ResolveByShortName(reference.Name);
        }

        return string.IsNullOrEmpty(reference.Assembly)
            ? types.FindAssemblyByNamespace(reference.Namespace)?.GetTypeByFullName(reference.GetFullTypeName())
            : types.ResolveAssembly(reference.Assembly)?.GetTypeByShortName(reference.Name);
    }

    private static bool IsNamedBinding(IAumlAstTypeReference reference) =>
        reference?.Name is "Binding" or "MultiBinding" or "Ancestor" or "Self";

    /// <summary>An <c>&lt;Ancestor/&gt;</c> or a <c>&lt;Self/&gt;</c> as the same thing written in braces, its attributes
    /// as named arguments - so the one builder of each serves both.</summary>
    internal static AumlAstMarkupExtensionNode InBraces(AumlAstObjectNode element)
    {
        var extension = new AumlAstMarkupExtensionNode(element, element.TypeReference);
        foreach (var property in element.GetProperties())
        {
            if (property.Property is AumlAstPropertyReference reference && property.Values.Count > 0)
            {
                extension.Arguments.Add(new MarkupArgument(property, reference.Name, property.Values[0]));
            }
        }

        return extension;
    }
}
