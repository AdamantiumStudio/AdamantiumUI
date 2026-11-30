using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Data;

/// <summary>
/// The live connection behind <c>{ThemeResource Key}</c>: pushes a brush property of the ACTIVE theme onto a target
/// property - onto a property of a color, the color of that solid brush - and refreshes it whenever that theme
/// property, or that brush's color, changes - so accent/focus edits apply at runtime with no theme reload. Mirrors
/// <see cref="TemplateBindingExpression"/>, but its source is the global current theme (not a templated parent), and
/// it detaches itself when the target unloads.
/// </summary>
public class ThemeResourceExpression : BindingExpressionBase
{
    private readonly string _key;
    private readonly ValuePriority _priority;
    private readonly object _token;
    private AdamantiumComponent _theme;
    private AdamantiumProperty _sourceProperty;
    // For a property of a color: the theme's brush its color comes from. The theme recolors that brush in place as its
    // accent changes, so its color is followed too.
    private Media.SolidColorBrush _colorSource;

    public ThemeResourceExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty, string key,
        ValuePriority priority = ValuePriority.Template, object token = null)
    {
        Target = target;
        TargetProperty = targetProperty;
        _key = key;
        _priority = priority;
        _token = token;
    }

    public override void EstablishConnection()
    {
        CloseConnection();
        if (_released) return;

        _theme = ThemeAtTarget();
        if (_theme == null || TargetProperty == null || string.IsNullOrEmpty(_key))
        {
            _theme = null;
            return;
        }

        _sourceProperty = AdamantiumPropertyMap.FindRegistered(_theme.GetType(), _key);
        if (_sourceProperty == null)
        {
            _theme = null;   // a theme without the key is not one this reads
            return;
        }

        UpdateTarget();
        Subscribe(_theme, _sourceProperty, this);
        if (Target is IInputComponent input) input.Unloaded += OnTargetUnloaded;
    }

    public override void UpdateTarget()
    {
        if (_theme == null || _sourceProperty == null || TargetProperty == null) return;
        var value = _theme.GetValue(_sourceProperty);
        var takesColor = TakesColor(TargetProperty.PropertyType);
        if (value == null)
        {
            if (takesColor) FollowColorOf(null);
            return;
        }

        // A property of a color takes the color of the theme's solid brush, its opacity in the alpha; a brush of no one
        // color gives it nothing.
        if (takesColor && value is Media.Brush brush)
        {
            FollowColorOf(brush as Media.SolidColorBrush);
            if (_colorSource == null)
            {
                Diagnostics.PropertyTrace.Log($"{{ThemeResource {_key}}} is a {brush.GetType().Name}, of no one color: " +
                    $"{Target.GetType().Name}.{TargetProperty.Name} is given none from it.");
                return;
            }

            value = ColorOf(_colorSource);
        }

        // A trigger {ThemeResource} pushes onto the per-token trigger stack (so it coexists with other triggers on the
        // same property); a base/template one writes its priority slot directly.
        if (_priority == ValuePriority.Trigger && _token != null)
            Target.SetTriggerValue(TargetProperty, value, _token);
        else if (Resources.Style.GetContributingStyle(_priority, _token) is { } style)
            Target.SetStyleValue(TargetProperty, value, style);
        else
            Target.SetValue(TargetProperty, value, _priority);
    }

    private static bool TakesColor(System.Type type) =>
        type == typeof(Mathematics.Color) || System.Nullable.GetUnderlyingType(type) == typeof(Mathematics.Color);

    private static Mathematics.Color ColorOf(Media.SolidColorBrush brush)
    {
        var color = brush.Color;
        var alpha = (byte)System.Math.Clamp(System.Math.Round(color.A * brush.Opacity), 0, 255);
        return new Mathematics.Color(color.R, color.G, color.B, alpha);
    }

    // The brush whose color and opacity are followed from now on, or none.
    private void FollowColorOf(Media.SolidColorBrush brush)
    {
        if (ReferenceEquals(brush, _colorSource)) return;

        if (_colorSource != null)
        {
            Unsubscribe(_colorSource, Media.SolidColorBrush.ColorProperty, this);
            Unsubscribe(_colorSource, Media.Brush.OpacityProperty, this);
        }

        _colorSource = brush;
        if (brush != null)
        {
            Subscribe(brush, Media.SolidColorBrush.ColorProperty, this);
            Subscribe(brush, Media.Brush.OpacityProperty, this);
        }
    }

    public override void CloseConnection()
    {
        FollowColorOf(null);
        if (_theme != null)
        {
            Unsubscribe(_theme, _sourceProperty, this);
            _theme = null;
        }
        if (Target is IInputComponent input) input.Unloaded -= OnTargetUnloaded;
        if (Target is IUIComponent returning) returning.AttachedToVisualTreeEvent -= OnReturned;
    }

    // Unloaded lets go of the theme, which outlives the target; a target moved elsewhere connects again once it is in a
    // tree again - see ObservableResourceExpression.
    private void OnTargetUnloaded(object sender, RoutedEventArgs e)
    {
        CloseConnection();
        if (Target is IUIComponent visual) visual.AttachedToVisualTreeEvent += OnReturned;
    }

    private void OnReturned(object sender, Core.RoutedEvents.VisualTreeAttachmentEventArgs e) => EstablishConnection();

    // Set by ThemeResource once it lets this go: nothing connects it again, not even a Retarget already walking.
    private bool _released;

    internal void Release()
    {
        _released = true;
        CloseConnection();
    }

    // The theme in force AT THE TARGET: a scope's for an element in one, and for a component outside the tree (a drawing
    // of an icon) that of the element it hangs under - the Image showing it.
    private AdamantiumComponent ThemeAtTarget() =>
        (DataContextSource is { } element
            ? Resources.ThemeContext.For(element)
            : UIAppContext.Current?.ThemeManager?.CurrentTheme) as AdamantiumComponent;

    /// <summary>Connects again if the theme in force at the target is another one now - for a component outside the
    /// tree, which no restyle reaches, when a scope's values reach it.</summary>
    internal void FollowScope()
    {
        if (_released || ReferenceEquals(ThemeAtTarget(), _theme)) return;
        EstablishConnection();
    }

    /// <summary>Moves every component outside the tree reading <paramref name="left"/> to the theme in force for it now,
    /// for what replaces a theme: a swap, a scope following the system to its other variant.</summary>
    internal static void Retarget(Resources.ITheme left)
    {
        if (left is not AdamantiumComponent theme) return;

        List<ThemeResourceExpression> moving = null;
        lock (RoutersLock)
        {
            if (!Routers.TryGetValue(theme, out var router)) return;

            foreach (var consumers in router.ByProperty.Values)
            {
                foreach (var handle in consumers)
                {
                    if (handle.TryGetTarget(out var expression) && expression.Target is not IFundamentalUIComponent)
                        (moving ??= []).Add(expression);
                }
            }
        }

        // Outside the lock, as OnThemeChanged: connecting again subscribes again.
        if (moving == null) return;
        foreach (var expression in moving) expression.FollowScope();
    }

    // ---- Routing ---------------------------------------------------------------------------------------------------
    // One subscription per theme - and per theme brush whose color a property of a color follows; each consumer is woken
    // only for the property it reads.
    private sealed class Router
    {
        // Sets for O(1) removal via each expression's own _handle; weak because the router lives as long as the theme,
        // and some consumers never close their connection.
        public readonly Dictionary<AdamantiumProperty, HashSet<WeakReference<ThemeResourceExpression>>> ByProperty = new();
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AdamantiumComponent, Router> Routers = new();
    private static readonly object RoutersLock = new();

    // The handle this expression is registered under - kept so Unsubscribe can drop the exact entry rather than hunt for
    // it, and so the router never holds a strong reference back to us.
    private WeakReference<ThemeResourceExpression> _handle;

    private static void Subscribe(AdamantiumComponent theme, AdamantiumProperty property, ThemeResourceExpression e)
    {
        lock (RoutersLock)
        {
            if (!Routers.TryGetValue(theme, out var router))
            {
                Routers.Add(theme, router = new Router());
                theme.PropertyChanged += OnThemeChanged;
            }

            if (!router.ByProperty.TryGetValue(property, out var consumers))
            {
                router.ByProperty[property] = consumers = new HashSet<WeakReference<ThemeResourceExpression>>();
            }

            e._handle ??= new WeakReference<ThemeResourceExpression>(e);
            consumers.Add(e._handle);

            // Swept here too, now and then: a brush or theme property that never changes never sweeps in OnThemeChanged,
            // and consumers outside the tree never close their connection.
            if (consumers.Count % 64 == 0)
            {
                consumers.RemoveWhere(handle => !handle.TryGetTarget(out _));
            }
        }
    }

    private static void Unsubscribe(AdamantiumComponent theme, AdamantiumProperty property, ThemeResourceExpression e)
    {
        lock (RoutersLock)
        {
            // The router itself STAYS, with the theme's subscription, as long as the theme does: dropping the one
            // subscription only to take it again on the next consumer buys nothing.
            if (e._handle != null &&
                Routers.TryGetValue(theme, out var router) &&
                router.ByProperty.TryGetValue(property, out var consumers))
            {
                consumers.Remove(e._handle);
            }
        }
    }

    private static void OnThemeChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        ThemeResourceExpression[] woken;
        lock (RoutersLock)
        {
            if (sender is not AdamantiumComponent theme || !Routers.TryGetValue(theme, out var router)) return;
            if (!router.ByProperty.TryGetValue(e.Property, out var consumers) || consumers.Count == 0) return;

            // A SNAPSHOT: applying a value can re-establish a connection (a style re-applying under it), which would
            // mutate the very set being walked. It is also the sweep - an entry whose expression has been collected is
            // dropped here, which is why nothing has to remember to unsubscribe for the set to stay bounded.
            var alive = new List<ThemeResourceExpression>(consumers.Count);
            List<WeakReference<ThemeResourceExpression>> dead = null;
            foreach (var handle in consumers)
            {
                if (handle.TryGetTarget(out var expression))
                {
                    alive.Add(expression);
                }
                else
                {
                    (dead ??= new List<WeakReference<ThemeResourceExpression>>()).Add(handle);
                }
            }

            if (dead != null)
            {
                foreach (var handle in dead) consumers.Remove(handle);
            }

            woken = alive.ToArray();
        }

        foreach (var expression in woken) expression.UpdateTarget();
    }
}
