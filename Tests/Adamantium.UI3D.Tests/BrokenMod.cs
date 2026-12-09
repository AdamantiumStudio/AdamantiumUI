using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Adamantium.UI3D.Tests;

/// <summary>A mod's assembly as it comes when a dependency is missing: one of its types derives from a type of an
/// assembly that is not there, so not all its types load. It brings two dictionaries besides: one giving
/// <see cref="Key"/>, one whose constructor throws.</summary>
public static class BrokenMod
{
    public const string Key = "ModColor";

    private const string Dependency = "namespace Missing { public class Base { } }";

    private const string Mod = """
        namespace Mod
        {
            public class Broken : Missing.Base { }

            public sealed class ModPlates : Adamantium.UI.Core.Resources.ResourceDictionary
            {
                public ModPlates() { Add("ModColor", "red"); }
            }

            public sealed class Throwing : Adamantium.UI.Core.Resources.ResourceDictionary
            {
                public Throwing() { throw new System.InvalidOperationException("broken"); }
            }
        }
        """;

    /// <summary>The mod loaded into a context of its own, without its dependency.</summary>
    public static Assembly Load()
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location))
            .Select(assembly => (MetadataReference)MetadataReference.CreateFromFile(assembly.Location))
            .ToList();
        var dependency = Compile("Missing" + Guid.NewGuid().ToString("N"), Dependency, references);
        references.Add(MetadataReference.CreateFromImage(dependency));
        var mod = Compile("Mod" + Guid.NewGuid().ToString("N"), Mod, references);
        return new AssemblyLoadContext("Mod", isCollectible: true).LoadFromStream(new MemoryStream(mod));
    }

    private static byte[] Compile(string name, string source, IEnumerable<MetadataReference> references)
    {
        var compilation = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        if (!emitted.Success)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, emitted.Diagnostics));
        }

        return image.ToArray();
    }
}
