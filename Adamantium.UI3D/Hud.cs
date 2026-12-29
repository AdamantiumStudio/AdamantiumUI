using Adamantium.UI.Controls;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI3D;

/// <summary>A view of a game's controls drawn over everything its universe's outputs show - menus, a driver's gauges -
/// laid out over the whole output as a window's content is, standing over no entity. Written in markup as a view is, a
/// file of its own with its view model (<c>x:ViewModel</c>); the one a scene or the game starts with
/// (<see cref="StartupHudAttribute"/>) is put on each output by <see cref="HUDProcessor"/>, and any other is shown where its
/// view model is put, as a window's views are: one HUD is swapped for another, or nested in it, by its view model.
/// It takes the mouse as any control does; one the game is to be reached through sets
/// <see cref="UIComponent.IsSelfHitTestVisible"/> to false on itself and on the panels laying it out.</summary>
public class Hud : View
{
}
