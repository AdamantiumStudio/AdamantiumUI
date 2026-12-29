using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Adamantium.UI.LanguageServer;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A host that builds a project itself says what it compiles it against, and the server knows the project's
/// types with no build output beside it - those of a project elsewhere it references too.</summary>
[TestFixture]
public class AumlHostReferencesTests
{
    private const string Markup =
        """
        <View xmlns="http://adamantium/ui" xmlns:game="clr-namespace:Game" xmlns:shared="clr-namespace:Shared">
            <StackPanel><game:Own/><shared:Lent/><game:Nowhere/></StackPanel>
        </View>
        """;

    private string _root;
    private string _file;

    [SetUp]
    public void WriteProjects()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aumlhost-{Guid.NewGuid():N}");
        var game = Directory.CreateDirectory(Path.Combine(_root, "Game")).FullName;
        var shared = Directory.CreateDirectory(Path.Combine(_root, "Shared")).FullName;
        File.WriteAllText(Path.Combine(game, "Game.csproj"),
            """<Project><ItemGroup><ProjectReference Include="..\Shared\Shared.csproj"/></ItemGroup></Project>""");
        File.WriteAllText(Path.Combine(shared, "Shared.csproj"), "<Project/>");
        File.WriteAllText(Path.Combine(game, "Own.cs"), "namespace Game; public class Own : Adamantium.UI.Controls.Buttons.Button;");
        File.WriteAllText(Path.Combine(shared, "Lent.cs"), "namespace Shared; public class Lent : Adamantium.UI.Controls.Buttons.Button;");
        _file = Path.Combine(game, "Main.auml");
        File.WriteAllText(_file, Markup);
    }

    [TearDown]
    public void RemoveProjects() => Directory.Delete(_root, true);

    [Test]
    public void TypesOfTheProject_AndOfAProjectItReferences_AreKnown_WithNothingBuilt()
    {
        using var workspace = new AumlWorkspace();
        workspace.UseReferences(References());

        var model = workspace.GetModelForFile(_file);

        Assert.Multiple(() =>
        {
            Assert.That(workspace.WhyNoModel(_file), Is.Null);
            Assert.That(model.GetElement("clr-namespace:Game", "Own"), Is.Not.Null);
            Assert.That(model.GetElement("clr-namespace:Shared", "Lent"), Is.Not.Null);
        });
    }

    [Test]
    public void TheServer_TakesThemAsItIsInitialized()
    {
        var uri = new Uri(_file).AbsoluteUri;
        JsonObject[] session =
        [
            new()
            {
                ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "initialize",
                ["params"] = new JsonObject
                {
                    ["initializationOptions"] = new JsonObject
                    {
                        ["references"] = new JsonArray([.. References().Select(path => (JsonNode)path)])
                    }
                }
            },
            new()
            {
                ["jsonrpc"] = "2.0", ["method"] = "textDocument/didOpen",
                ["params"] = new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri, ["text"] = Markup } }
            },
            new() { ["jsonrpc"] = "2.0", ["method"] = "exit" }
        ];
        var input = new MemoryStream();
        foreach (var message in session)
        {
            input.Write(LspServer.Frame(message.ToJsonString()));
        }

        input.Position = 0;
        var output = new MemoryStream();
        using (var workspace = new AumlWorkspace())
        {
            new LspServer(workspace, input, output).Run();
        }

        output.Position = 0;
        var problems = LspServer.ReadFrames(output)
            .Where(message => message["method"]?.GetValue<string>() == "textDocument/publishDiagnostics")
            .SelectMany(message => message["params"]["diagnostics"].AsArray())
            .Select(problem => problem["message"].GetValue<string>())
            .ToList();
        Assert.That(problems, Has.Count.EqualTo(1).And.All.Contains("Nowhere"), string.Join(Environment.NewLine, problems));
    }

    private static IReadOnlyList<string> References() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator);
}
