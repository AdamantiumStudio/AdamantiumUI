using System.Text.Json;
using System.Text.Json.Serialization;
using Adamantium.UI.Automation;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>The lines of the agent's pipe: <c>adam-auto</c> of one version drives an application of another.</summary>
[TestFixture]
public class AutomationProtocolTests
{
    // How the lines were written before their code was generated.
    private static readonly JsonSerializerOptions ByReflection = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly AutomationRequest Request = new()
    {
        Command = AutomationCommand.ScrollIntoView, Target = "id=Cut", Targets = ["id=A", "name=\"Б\""], Value = "1,2",
        Depth = 3, TimeoutMs = 500, Properties = ["Width"], Since = 7, AllowErrors = true
    };

    private static readonly AutomationReply Reply = new()
    {
        Ok = true, Error = "none", Text = "text", Mark = 9,
        Elements =
        [
            new ElementInfo { RuntimeId = 1, Name = "Cut", Bounds = [1, 2.5, 3, 4], IsSelected = false, Zoom = 1.5 }
        ],
        Details = new ElementDetails
        {
            Element = new ElementInfo { AutomationId = "Cut", Patterns = ["Invoke"] },
            Properties = [new PropertyValueInfo { Name = "Width", Value = "10" }],
            Bindings = [new BindingInfo()],
            Layout = "0,0"
        },
        Errors = [new ErrorEntry { Sequence = 2, Kind = "Binding", Message = "broken" }]
    };

    [Test]
    public void ARequest_IsWrittenAsBefore_AndReadBack()
    {
        var line = AutomationProtocol.Write(Request);

        Assert.That(line, Is.EqualTo(JsonSerializer.Serialize(Request, ByReflection)));
        Assert.That(AutomationProtocol.Write(AutomationProtocol.ReadRequest(line)), Is.EqualTo(line));
    }

    [Test]
    public void AReply_IsWrittenAsBefore_AndReadBack()
    {
        var line = AutomationProtocol.Write(Reply);

        Assert.That(line, Is.EqualTo(JsonSerializer.Serialize(Reply, ByReflection)));
        Assert.That(AutomationProtocol.Write(AutomationProtocol.ReadReply(line)), Is.EqualTo(line));
    }
}
