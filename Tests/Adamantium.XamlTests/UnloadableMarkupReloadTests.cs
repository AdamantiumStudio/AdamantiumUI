using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Markup;
using Adamantium.UI.LanguageServer;
using Adamantium.UI.Markup;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A saved .auml reaches the views of code that can be unloaded - a game's, loaded anew as it is built again: an
/// edit takes the types of the code it belongs to, says whether it is wholly there, and holds nothing once the code goes.
/// </summary>
[TestFixture]
[NonParallelizable]
public class UnloadableMarkupReloadTests
{
    private const string Header =
        "xmlns=\"http://adamantium/ui\" xmlns:game=\"clr-namespace:Game;assembly=Game\"";

    private static readonly string Before = $"<game:Plate {Header}/>";
    private static readonly string After = $"<game:Plate {Header}><game:Badge/></game:Plate>";

    private byte[] _game;
    private string _directory;
    private string _file;

    [OneTimeSetUp]
    public void CompileTheGame()
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location))
            .Select(assembly => MetadataReferenceCache.Shared.Get(assembly.Location))
            .Append(MetadataReferenceCache.Shared.Get(Path.Combine(
                System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "System.Runtime.dll")));
        var compilation = CSharpCompilation.Create("Game",
            [CSharpSyntaxTree.ParseText("namespace Game; public class Plate : Adamantium.UI.Controls.Panels.StackPanel; "
                + "public class Badge : Adamantium.UI.Controls.Panels.StackPanel;")],
            references, new CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream);
        Assert.That(emitted.Success, Is.True, string.Join(" | ", emitted.Diagnostics));
        _game = stream.ToArray();
    }

    [SetUp]
    public void StartAfresh()
    {
        MarkupHotReload.Reset();
        MarkupHotReload.Dispatch = action => action();
        MarkupHotReload.Mode = MarkupReloadMode.Manual;
        Design.IsDesignMode = false;
        _directory = Path.Combine(Path.GetTempPath(), "auml-unloadable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _file = Path.Combine(_directory, "Plate.auml");
        File.WriteAllText(_file, Before);
    }

    [TearDown]
    public void CleanUp()
    {
        MarkupHotReload.Reset();
        MarkupHotReload.Mode = MarkupReloadMode.OnSave;
        Directory.Delete(_directory, true);
    }

    // As one build replaces another, both follow the file: each edit is made of its own code's types.
    [Test]
    public async Task AnEdit_TakesTheTypesOfTheCodeItIsIn_WhileAnotherLoadOfItIsThere()
    {
        var old = LoadGame();
        var fresh = LoadGame();
        var oldPlate = MakePlate(old);
        var freshPlate = MakePlate(fresh);

        File.WriteAllText(_file, After);
        var reports = await MarkupHotReload.ApplyAsync([_file]);

        Assert.Multiple(() =>
        {
            Assert.That(reports.Select(report => report.IsWhole), Is.EqualTo(new[] { true, true }),
                string.Join(" | ", reports.SelectMany(report => report.Messages)));
            Assert.That(oldPlate.Children.Single().GetType().Assembly, Is.SameAs(oldPlate.GetType().Assembly));
            Assert.That(freshPlate.Children.Single().GetType().Assembly, Is.SameAs(freshPlate.GetType().Assembly));
        });
        old.Unload();
        fresh.Unload();
    }

    [Test]
    public void AnEditedPlatesCode_IsUnloaded_AndItsFileNoLongerFollowed()
    {
        var code = EditAndUnload();
        for (var attempt = 0; attempt < 20 && code.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.Multiple(() =>
        {
            Assert.That(code.IsAlive, Is.False, "nothing of the edit holds the code");
            Assert.That(MarkupHotReload.ApplyAsync([_file]).GetAwaiter().GetResult(), Is.Empty);
        });
    }

    [Test]
    public async Task AnEditOfTheRootItself_IsNotWhole_AndStaysSo()
    {
        var code = LoadGame();
        MakePlate(code);

        File.WriteAllText(_file, $"<game:Badge {Header}/>");
        var changed = (await MarkupHotReload.ApplyAsync([_file])).Single();
        var again = (await MarkupHotReload.ApplyAsync([_file])).Single();

        Assert.Multiple(() =>
        {
            Assert.That(changed.IsWhole, Is.False);
            Assert.That(again.IsWhole, Is.False, "asked once more, it is no more in place than before");
        });
        code.Unload();
    }

    // A map is read once, as its code comes: edited in place, nothing would read it.
    [Test]
    public async Task AnEditedMap_IsNotWhole()
    {
        const string header = "xmlns=\"clr-namespace:Adamantium.XamlTests.Singletons;assembly=Adamantium.XamlTests\"";
        var before = $"<RouteMap {header}><Stop Name=\"Harbor\"/></RouteMap>";
        var map = new Singletons.RouteMap();
        File.WriteAllText(_file, before);
        MarkupHotReload.Track(map, _file, MarkupHash.Of(before));

        File.WriteAllText(_file, $"<RouteMap {header}><Stop Name=\"Mill\"/></RouteMap>");
        var report = (await MarkupHotReload.ApplyAsync([_file])).Single();

        Assert.That(report.IsWhole, Is.False);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private WeakReference EditAndUnload()
    {
        var code = LoadGame();
        var plate = MakePlate(code);
        File.WriteAllText(_file, After);
        var report = MarkupHotReload.ApplyAsync([_file]).GetAwaiter().GetResult().Single();
        Assert.That(report.IsWhole, Is.True, string.Join(" | ", report.Messages));
        Assert.That(plate.Children, Has.Count.EqualTo(1));
        code.Unload();
        return new WeakReference(code);
    }

    private AssemblyLoadContext LoadGame()
    {
        var code = new AssemblyLoadContext("Game", true);
        code.LoadFromStream(new MemoryStream(_game));
        return code;
    }

    private StackPanel MakePlate(AssemblyLoadContext code)
    {
        var plate = (StackPanel)Activator.CreateInstance(code.Assemblies.Single().GetType("Game.Plate"));
        MarkupHotReload.Track(plate, _file, MarkupHash.Of(Before));
        return plate;
    }
}
