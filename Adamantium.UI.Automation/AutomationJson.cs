using System.Text.Json.Serialization;

namespace Adamantium.UI.Automation;

/// <summary>How <see cref="AutomationProtocol"/> writes and reads its lines, generated at build time.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AutomationRequest), TypeInfoPropertyName = "Request")]
[JsonSerializable(typeof(AutomationReply), TypeInfoPropertyName = "Reply")]
internal sealed partial class AutomationJson : JsonSerializerContext;
