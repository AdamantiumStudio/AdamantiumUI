using System.Runtime.InteropServices;
using Adamantium.UI.LanguageServer;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>The path of a binding to the world is completed from what it starts from in the running plate.</summary>
[TestFixture]
public class UniverseBindingCompletionTests
{
    private const string Namespaces =
        "xmlns=\"http://adamantium/ui\" xmlns:x=\"http://adamantium/ui/xaml/extensions\" " +
        "xmlns:game=\"clr-namespace:Adamantium.UI3D.Tests;assembly=Adamantium.UI3D.Tests\"";

    private CompletionEngine _engine;

    [OneTimeSetUp]
    public void BuildModel()
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { AppContext.BaseDirectory, RuntimeEnvironment.GetRuntimeDirectory() })
        {
            foreach (var dll in Directory.GetFiles(folder, "*.dll"))
            {
                byName.TryAdd(Path.GetFileName(dll), dll);
            }
        }

        _engine = new CompletionEngine(AumlTypeModel.Build(byName.Values));
    }

    [Test]
    public void APath_OffersTheMembersOfThePlatesComponent()
    {
        var labels = Labels("Component=\"game:Health\"", "{UniverseBinding |}");

        Assert.That(labels, Does.Contain(nameof(Health.Current)));
        Assert.That(labels, Does.Not.Contain(nameof(Mana.Left)));
    }

    [TestCase("{UniverseBinding |, Component=game:Mana}")]
    [TestCase("{UniverseBinding Component=game:Mana, Path=|}")]
    [TestCase("{UniverseBinding |, Component={x:Type game:Mana}}")]
    public void AComponentTheBindingNames_GoesBeforeThePlates(string binding)
    {
        var labels = Labels("Component=\"game:Health\"", binding);

        Assert.That(labels, Does.Contain(nameof(Mana.Left)));
        Assert.That(labels, Does.Not.Contain(nameof(Health.Current)));
    }

    [Test]
    public void WithNoComponent_APathStartsFromTheEntity() =>
        Assert.That(Labels("", "{UniverseBinding Na|}"), Does.Contain("Name"));

    [Test]
    public void APathThroughAMember_OffersThatMembersOwn() =>
        Assert.That(Labels("Component=\"game:Health\"", "{UniverseBinding Owner.Na|}"), Does.Contain("Name"));

    private IReadOnlyList<string> Labels(string component, string binding)
    {
        var marked = $"<UIRoot3D {Namespaces} {component}><TextBlock Text=\"{binding}\"/></UIRoot3D>";
        var caret = marked.IndexOf('|');
        return _engine.Complete(marked.Remove(caret, 1), caret).Select(item => item.Label).ToList();
    }
}
