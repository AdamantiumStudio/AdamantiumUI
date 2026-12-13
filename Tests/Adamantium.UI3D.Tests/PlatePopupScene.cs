using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;

namespace Adamantium.UI3D.Tests;

/// <summary>A scene of one plate whose control opened a popup: the overlay, the plate, the popup and its card.</summary>
internal sealed record PlatePopupScene(SceneOverlay Overlay, UIRoot3D Plate, Popup Popup, Border Card);
