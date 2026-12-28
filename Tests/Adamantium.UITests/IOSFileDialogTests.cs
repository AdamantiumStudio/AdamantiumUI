using Adamantium.UI.Core;
using Adamantium.UI.Platforms.IOS;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What the iPad's sheets are asked for, which offer no kinds of file to pick from.</summary>
[TestFixture]
public class IOSFileDialogTests
{
    [TestCase("Table.csv", "txt", "Table.csv")]
    [TestCase("Table", "csv", "Table.csv")]
    [TestCase("Table", null, "Table.png")]
    [TestCase("Sales 11/12", "csv", "Sales 11_12.csv")]
    [TestCase(null, "csv", "Untitled.csv")]
    [TestCase("  ", "csv", "Untitled.csv")]
    public void AFileToSave_HasANameWithAnExtension(string name, string extension, string expected) =>
        Assert.That(IOSFileDialog.NameOf(new SaveFileRequest
        {
            FileName = name,
            DefaultExtension = extension,
            FileTypes = [new FileType("Any", "*"), new FileType("Picture", "png", "jpg")],
        }), Is.EqualTo(expected));

    [Test]
    public void AFileOfNoKnownKind_IsSavedUnderTheNameAlone() => Assert.Multiple(() =>
    {
        Assert.That(IOSFileDialog.NameOf(new SaveFileRequest { FileName = "Notes" }), Is.EqualTo("Notes"));
        Assert.That(IOSFileDialog.NameOf(null), Is.EqualTo("Untitled"));
    });

    [Test]
    public void FilesOfAllKindsOnOffer_CanBeOpened_AndEveryFileWithOneOfAny()
    {
        FileType[] kinds = [new FileType("Picture", "png", "jpg"), new FileType("Table", "csv")];
        Assert.Multiple(() =>
        {
            Assert.That(IOSFileDialog.ExtensionsOf(kinds), Is.EqualTo(new[] { "png", "jpg", "csv" }));
            Assert.That(IOSFileDialog.ExtensionsOf([.. kinds, new FileType("Any", "*")]), Is.Empty);
            Assert.That(IOSFileDialog.ExtensionsOf(null), Is.Empty);
        });
    }
}
