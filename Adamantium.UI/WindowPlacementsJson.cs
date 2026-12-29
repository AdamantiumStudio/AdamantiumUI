using System.Collections.Generic;
using System.Text.Json.Serialization;
using Adamantium.UI.Controls;

namespace Adamantium.UI;

/// <summary>How <see cref="FileWindowPlacementStore"/> reads and writes its file, generated at build time.</summary>
[JsonSerializable(typeof(Dictionary<string, WindowPlacement>), TypeInfoPropertyName = "Placements")]
internal sealed partial class WindowPlacementsJson : JsonSerializerContext;
