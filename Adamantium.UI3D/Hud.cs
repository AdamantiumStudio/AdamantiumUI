using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.Media;

namespace Adamantium.UI3D;

/// <summary>A view of a game's controls drawn over everything its universe's outputs show - menus, a driver's gauges -
/// laid out over the whole output as a window's content is, standing over no entity. Written in markup as a view is, a
/// file of its own with its view model (<c>x:ViewModel</c>); the one a scene or the game starts with
/// (<see cref="StartupHudAttribute"/>) is put on each output by <see cref="HUDProcessor"/>, and any other is shown where its
/// view model is put, as a window's views are: one HUD is swapped for another, or nested in it, by its view model.
/// The mouse goes to the game through its empty places, where nothing but panels with no background lies.</summary>
public class Hud : View
{
    /// <summary>Whether only what lays out the rest is at a point in its parent's space.</summary>
    internal bool IsEmptyAt(Vector2<double> point) => this.GetVisualsAt(point).All(OnlyLaysOut);

    private static bool OnlyLaysOut(IUIComponent visual) => visual switch
    {
        Panel panel => !panel.Background.IsVisible(),
        Border border => !border.Background.IsVisible(),
        Decorator or ContentPresenter or ItemsPresenter => true,
        View view => !view.Background.IsVisible(),
        // Those derived from them - a button, a list - are controls to use.
        Control control when control.GetType() == typeof(ContentControl) || control.GetType() == typeof(ItemsControl) =>
            !control.Background.IsVisible(),
        _ => false
    };
}
