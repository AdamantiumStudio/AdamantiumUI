using System.IO;
using System.Linq;
using Adamantium.UI.Sandbox.Localization;
using Adamantium.UI.Sandbox.ViewModels;
using NUnit.Framework;

namespace Adamantium.UI.Sandbox.Tests;

/// <summary>A folder of the Trees page reads its contents as it opens, and says when it cannot.</summary>
[TestFixture]
public class TreeNodeTests
{
    [Test]
    public void AFolder_ShowsWhatIsInIt_AsItOpens()
    {
        var node = TreeNode.Directory(TestContext.CurrentContext.TestDirectory);

        node.IsExpanded = true;

        Assert.That(node.Children.Select(child => child.Title), Does.Contain("Adamantium.UI.Sandbox.Tests.dll"));
    }

    [Test]
    public void AFolderThatCannotBeRead_SaysSo()
    {
        var node = TreeNode.Directory(Path.Combine(TestContext.CurrentContext.TestDirectory, "no such folder"));

        node.IsExpanded = true;

        Assert.That(node.Children.Select(child => child.Title), Is.EqualTo(new[] { TreesStrings.CannotRead }));
    }
}
