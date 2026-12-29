using Adamantium.Core.Collections;
using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media.Animation;

namespace Adamantium.UI.Core.Resources;

public class ThemeManager : IThemeManager
{
    private readonly Dictionary<string, ITheme> _themesMap;
    private readonly TrackingCollection<ITheme> _themes;
    private readonly IResourceManager _resourceManager;
    private readonly Func<IEnumerable<IRootVisualComponent>> _roots;

    // The style sets this manager's application gives every theme, and how many of the libraries' (shared by every
    // instance) its themes have taken.
    private readonly StyleSetsOfEveryTheme _styleSetsOfEveryTheme = new();
    private int _sharedStyleSetsTaken;
    private readonly Lock _styleSetsGate = new();

    // Versions are drawn from one sequence, so an element styled by another instance's manager never matches this one's.
    private static int _versions;

    public IReadOnlyList<ITheme> Themes => _themes;

    // Set when the application asked for ThemeVariant.System, so a later change of the OS appearance is followed
    // rather than being a one-off resolution that goes stale at sunset.
    // Written on the loop, read from any thread (FollowsSystem).
    private volatile bool _followingSystem;
    private ThemeManagerSystemFollower _systemFollower;

    /// <summary>A theme manager whose themes' palettes and dictionaries go to <paramref name="resources"/>: the two are an
    /// instance's together. <paramref name="roots"/> gives the roots of the instance's trees - an application's windows -
    /// which a theme swap restyles and waits on.</summary>
    public ThemeManager(IResourceManager resources, Func<IEnumerable<IRootVisualComponent>> roots)
    {
        _roots = roots;
        _themes = new TrackingCollection<ITheme>();
        _themesMap = new Dictionary<string, ITheme>();
        _resourceManager = resources;
        resources.ThemeManager = this;
        Version = Interlocked.Increment(ref _versions);
        PaletteVersion = Version;
    }

    /// <summary>The resources the themes' palettes and dictionaries go to.</summary>
    public IResourceManager ResourceManager => _resourceManager;

    // Told on whatever thread the platform heard it; the variant changes on the loop of the instance (SetVariant).
    internal void OnSystemAppearanceChanged()
    {
        if (_followingSystem) SetVariant(ThemeVariant.System);
    }

    public event EventHandler<ThemeChangedEventArgs> ThemeChanging;
    public event EventHandler<ThemeChangedEventArgs> ThemeChanged;

    public bool IsThemeChanging { get; private set; }

    // The windows whose cascade this swap is waiting on, and the args to report when they have all settled. Non-null only
    // while a swap is in flight.
    private List<IUIComponent> _swapping;
    private ThemeChangedEventArgs _swapArgs;

    // The loops the swapping windows lay out on: each tells when one of its trees settles.
    private List<IUIContext> _settleContexts;

    /// <summary>A MINIMUM time the busy overlay stays up once a swap begins. 0 = finish the moment the cascade drains (the
    /// default). A UX floor stops a fast swap from flashing the overlay for a few frames; set higher to actually SEE the
    /// swap loader spin (the demo). Independent of the cascade: completion waits for BOTH the cascade to settle AND this to
    /// elapse.</summary>
    public double MinSwapSeconds { get; set; }

    private double _swapElapsed;   // seconds since the swap began, on the loop heartbeat
    private bool _cascadeSettled;  // has every swapping window's layout drained?
    private ITheme _pendingOld;    // outgoing theme whose palette a deferred swap must still deactivate

    public int Version { get; private set; }

    public int PaletteVersion { get; private set; }

    /// <inheritdoc />
    public bool FollowsSystem => _followingSystem;

    /// <summary>Switch the current theme's variant. See <see cref="IThemeManager.SetVariant"/> for why this is not a
    /// theme swap: everything a swap is expensive FOR - rebuilt templates, re-applied styles, a property write per
    /// element - is exactly what a variant does not touch.</summary>
    public bool SetVariant(ThemeVariant variant)
    {
        // On the loop of the instance, whoever asks: its brushes are repainted there.
        if (AppDispatcher is { IsClaimed: true, IsLoopThread: false } elsewhere)
        {
            // Answered here, as on the loop: whether the theme has that variant to apply.
            if (CurrentTheme is not Theme asked)
                return false;
            var applied = variant.FollowsSystem ? asked.ResolveSystemVariant(SystemAppearance.PrefersDark) : variant;
            if ((variant.FollowsSystem && applied.IsUnspecified) || !asked.Declares(applied))
                return false;

            elsewhere.Post(() => SetVariant(variant));
            return true;
        }

        if (CurrentTheme is not Theme theme) return false;

        if (variant.FollowsSystem)
        {
            var resolved = theme.ResolveSystemVariant(SystemAppearance.PrefersDark);
            if (resolved.IsUnspecified) return false;   // this theme has no light/dark notion to follow

            // Remembered, so the application KEEPS following: the OS changes its mind at sunset, and an application
            // that resolved "system" once and forgot would be right only until then.
            _followingSystem = true;
            _systemFollower ??= new ThemeManagerSystemFollower(this);
            if (!theme.ApplyVariant(resolved)) return false;
            PaletteVersion = Interlocked.Increment(ref _versions);
            _resourceManager.NotifyResourcesChanged();
            return true;
        }

        _followingSystem = false;
        _systemFollower?.Stop();
        _systemFollower = null;
        if (!theme.ApplyVariant(variant)) return false;
        PaletteVersion = Interlocked.Increment(ref _versions);

        // A variant rewrites the palette, so everything holding a LIVE reference to a keyed resource has to re-resolve.
        // Solid fills came through without this because the brush OBJECT survives a variant and tells its owners itself;
        // a raw COLOR has no such thread - a gradient stop is handed a value, and only this tells it there is a new one.
        _resourceManager.NotifyResourcesChanged();

        // Nothing else: recolored brushes notify their owners, including inheritors (see InheritedBrushRepaintTests).
        return true;
    }

    public void SetTheme(ITheme theme)
    {
        // On the loop of the instance, whoever asks: its trees are restyled there.
        if (AppDispatcher is { IsClaimed: true, IsLoopThread: false } elsewhere)
        {
            elsewhere.Post(() => SetTheme(theme));
            return;
        }

        if (CurrentTheme == theme) return;

        Version = Interlocked.Increment(ref _versions);
        PaletteVersion = Version;   // a swap replaces the palette, which is a repaint by any other name
        var oldTheme = CurrentTheme;
        CurrentTheme = theme;

        // Announce the swap BEFORE the cascade so a busy indicator is already up when the tree starts churning.
        _swapArgs = new ThemeChangedEventArgs(oldTheme, theme);
        // A swap still waiting keeps the theme it started from: that one's palette is live and read, the one between never was.
        _pendingOld ??= oldTheme;
        IsThemeChanging = true;
        ThemeChanging?.Invoke(this, _swapArgs);

        _swapElapsed = 0;
        _cascadeSettled = false;

        // The FIRST theme application (startup) has no overlay to protect and runs before the loop is pumping tickers, so
        // swap the palette + start the cascade synchronously.
        if (oldTheme == null)
        {
            BeginContentCascade();
            if (MinSwapSeconds > 0) Context?.Animations.AddTicker(HoldTick);
            TryFinishSwap();
            return;
        }

        // No loop to wait a frame on (no application): the swap goes through at once.
        if (Context is not { } context)
        {
            BeginContentCascade();
            TryFinishSwap();
            return;
        }

        // A real swap: this frame only raises the busy overlay; the palette swap and re-style wait a frame so the spinner
        // is laid out and composited first.
        var contentStarted = false;
        var raisedAt = context.Animations.Ticks;
        var recordedAt = context.Compositor.Recorded;
        context.Animations.AddTicker(dt =>
        {
            _swapElapsed += dt;
            if (!contentStarted)
            {
                if (!context.Compositor.RecordedSince(recordedAt, raisedAt)) return false;
                contentStarted = true;
                BeginContentCascade();
            }
            TryFinishSwap();
            return _swapArgs == null;   // done once the swap has completed (its args are cleared)
        });
    }

    // The dispatcher of the context the themes are of: its trees swap on its thread.
    private IDispatcher AppDispatcher => Context?.Dispatcher ?? _resourceManager.Dispatcher;

    /// <summary>The context that wears these themes, told as it takes them: its animations pace a swap, and its brushes are
    /// swept after one.</summary>
    internal IUIContext Context { get; set; }

    private bool HoldTick(double dt)
    {
        _swapElapsed += dt;
        TryFinishSwap();
        return _swapArgs == null;
    }

    // Swap the live palette + queue the whole-tree re-style, and begin listening for its settle. Split out of SetTheme so a
    // real swap can defer it one frame (letting the busy overlay lay out first) while the initial application runs it inline.
    private void BeginContentCascade()
    {
        // Palette activation is SYMMETRIC and LAZY: deactivate the outgoing theme's resource sources, then activate the
        // incoming one's - only the CURRENT theme's palette is live in the Theme provider, so N themes cost nothing until
        // chosen. This is the single owner of the "exactly one palette live" invariant.
        var left = _pendingOld;
        if (left != null) _resourceManager.RemoveSources(left);
        ActivateThemeSources(CurrentTheme);
        _pendingOld = null;

        // What reads the theme outside the tree (a drawing of an icon), a scope's sibling of it too, moves with the
        // palette; the restyle below moves the elements.
        if (left is Theme concrete)
        {
            foreach (var theme in concrete.WithItsSiblings()) Data.ThemeResourceExpression.Retarget(theme);
        }
        else if (left != null)
        {
            Data.ThemeResourceExpression.Retarget(left);
        }

        _swapping = [];
        foreach (var root in _roots?.Invoke() ?? [])
        {
            if (root is AdamantiumComponent scoped && ThemeContext.GetTheme(scoped) != null) continue;

            if (root is IUIComponent visual) _swapping.Add(visual);
            root.InvalidateStyles();
        }

        // The restyle + resource re-resolution (brushes) settles over the next few frames through paths that don't all mark
        // the render dirty, so force full render walks until the layout signals the cascade has fully drained - otherwise
        // re-styled controls stay blank until an unrelated mark (a mouse-over) forces a rebuild. In each swapping window's
        // instance.
        foreach (var window in _swapping) RenderDirty.ForceStructuralUntilSettled(window);

        if (_swapping.Count == 0) _cascadeSettled = true;
        else ListenForSettle();
    }

    private void ListenForSettle()
    {
        StopListeningForSettle();
        _settleContexts = [];
        foreach (var window in _swapping)
        {
            if (window.UIContext is not { } context || _settleContexts.Contains(context)) continue;

            _settleContexts.Add(context);
            context.LayoutSettled += OnLayoutSettled;
        }
    }

    private void StopListeningForSettle()
    {
        if (_settleContexts == null) return;

        foreach (var context in _settleContexts) context.LayoutSettled -= OnLayoutSettled;
        _settleContexts = null;
    }

    private void OnLayoutSettled(LayoutManager manager)
    {
        // One window going quiet does not mean the swap is over - every window the swap touched must owe no layout work.
        if (_swapping == null) return;
        foreach (var window in _swapping)
            if (!LayoutManager.For(window).IsSettled) return;

        _cascadeSettled = true;
        TryFinishSwap();
    }

    // Complete only when the cascade has drained AND the minimum overlay time has elapsed.
    private void TryFinishSwap()
    {
        if (_swapArgs == null) return;   // already completed
        if (!_cascadeSettled || _swapElapsed < MinSwapSeconds) return;
        CompleteSwap();
    }

    private void CompleteSwap()
    {
        StopListeningForSettle();

        // The swap has drained: sweep brushes still holding the discarded elements (see Brush.SweepEveryBrush).
        if (Context is { } swept)
            Media.Brush.SweepEveryBrush(swept);

        var args = _swapArgs;
        _swapping = null;
        _swapArgs = null;
        IsThemeChanging = false;
        ThemeChanged?.Invoke(this, args);
    }

    // (Re)register the theme's resources into the resource manager: its ResourceContext.Resources block (the palette,
    // the icons - each its own linked dictionary file) and, for a theme that still states one, the single
    // ResourceContext.Source link. Both are stored as attached-property values, so we can re-add them every time the
    // theme becomes current.
    private void ActivateThemeSources(ITheme theme)
    {
        if (theme is not AdamantiumComponent component) return;

        var link = ResourceContext.GetSource(component);
        if (link?.Source != null)
            _resourceManager.AddSource(component, link.Source, link.Scope);

        var resources = ResourceContext.GetResources(component);
        if (resources != null)
            ResourceContext.RegisterResources(component, resources);

        (theme as Theme)?.TakeRegisteredStyles();
    }

    internal void RefreshFromMarkup()
    {
        if (CurrentTheme is not Theme theme)
        {
            return;
        }

        theme.VariantRoot.RefreshFromMarkup();
        PaletteVersion = Interlocked.Increment(ref _versions);
        _resourceManager.NotifyResourcesChanged();
        foreach (var root in _roots?.Invoke() ?? [])
        {
            root.InvalidateStyles();
            RenderDirty.ForceStructuralUntilSettled(root as IUIComponent);
        }
    }

    public void ApplyTheme(ITheme theme, IFundamentalUIComponent component)
    {
        theme?.Initialize();
        ApplyStyles(theme, component);
    }

    public void ApplyTheme(string name, IFundamentalUIComponent component)
    {
        if (!_themesMap.TryGetValue(name, out var theme)) return;
        
        ApplyTheme(theme, component);
    }
    
    public void ApplyExternalStyles(IFundamentalUIComponent component, params ReadOnlySpan<Style> styles)
    {
        if (styles.Length == 0) 
            return;
        
        component.AttachStyles(styles);
    }

    public void ApplyStyles(ITheme theme, IFundamentalUIComponent component)
    {
        if (theme == null) return;

        var styles = theme.FindStylesForComponent(component);
        if (styles.Length > 0)
        {
            component.AttachStyles(styles);
        }
    }

    public void ApplyStyles(IFundamentalUIComponent component)
    {
        var styles = FindStylesForComponent(component);
        component.AttachStyles(styles);
    }

    public void RemoveStyles(IFundamentalUIComponent component)
    {
        component.DetachStyles();
    }

    public Style[] FindStylesForComponent(IFundamentalUIComponent component)
    {
        TakeSharedStyleSets();
        if (CurrentTheme == null) return [];

        var styles = CurrentTheme.FindStylesForComponent(component);

        return styles;
    }

    public ITheme CurrentTheme { get; private set; }

    public void AddTheme(string name, ITheme theme)
    {
        if (!_themesMap.TryAdd(name, theme)) return;

        (theme as Theme)?.BelongTo(_resourceManager);
        theme.Initialize();
        lock (_styleSetsGate)
        {
            foreach (var set in _styleSetsOfEveryTheme.From(0)) theme.AddStyleSet(set.MakeFor(theme));
            foreach (var set in StyleSetsOfEveryTheme.Shared.From(0)[.._sharedStyleSetsTaken]) theme.AddStyleSet(set.MakeFor(theme));
            _themes.Add(theme);
        }

        TakeSharedStyleSets();
    }

    /// <summary>Gives the themes the style sets libraries added since this manager last looked (see
    /// <see cref="FundamentalUIComponent.AddStyleSetToThemes{T}()"/>).</summary>
    internal void TakeSharedStyleSets()
    {
        if (Volatile.Read(ref _sharedStyleSetsTaken) == StyleSetsOfEveryTheme.Shared.Count) return;

        lock (_styleSetsGate)
        {
            var added = StyleSetsOfEveryTheme.Shared.From(_sharedStyleSetsTaken);
            foreach (var set in added)
            {
                foreach (var theme in _themes) theme.AddStyleSet(set.MakeFor(theme));
            }

            Volatile.Write(ref _sharedStyleSetsTaken, _sharedStyleSetsTaken + added.Length);
        }
    }

    public void AddStyleSet<T>() where T : StyleSet, new() => AddStyleSet(typeof(T));

    public void AddStyleSet(Type styleSetType) => AddStyleSet(styleSetType, null);

    public void AddStyleSet<T>(IReadOnlyDictionary<Type, Type> byTheme) where T : StyleSet, new() =>
        AddStyleSet(typeof(T), byTheme);

    private void AddStyleSet(Type styleSetType, IReadOnlyDictionary<Type, Type> byTheme)
    {
        lock (_styleSetsGate)
        {
            if (!_styleSetsOfEveryTheme.Add(styleSetType, byTheme)) return;

            var set = new StyleSetOfEveryTheme(styleSetType, byTheme);
            foreach (var theme in _themes) theme.AddStyleSet(set.MakeFor(theme));
        }
    }

    public void RemoveTheme(string name)
    {
        _themesMap.Remove(name);
        var theme = _themes.FirstOrDefault(x => x.Name == name);
        if (theme != null)
        {
            _themes.Remove(theme);
        }
    }

    public ITheme this[string name] => !_themesMap.ContainsKey(name) ? null : _themesMap[name];

    public ITheme this[int index] => _themes[index];
    
    /// <summary>Applies the theme that is in force AT <paramref name="control"/> - which is the application's only when
    /// no ancestor declares a scope of its own. See <see cref="ThemeContext"/>.</summary>
    public void ApplyCurrentTheme(IFundamentalUIComponent control)
    {
        TakeSharedStyleSets();
        ApplyTheme(ThemeContext.For(control) ?? CurrentTheme, control);
    }

}