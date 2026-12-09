using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Resources;

public static class ResourceResolver
{
    // Keyed weakly: remembering an ask must not keep the brush - or the element it will later be asked about - alive.
    private static readonly ConditionalWeakTable<IAdamantiumComponent, List<(string Property, string Key, ValuePriority Priority)>> _pending = new();

    /// <summary>Answers a <c>{ResourceReference}</c> written on a plain object's property - a template selector, a
    /// converter: now, in the resources of the instance <paramref name="anchor"/> - the element it is written under - is
    /// of, or of the loop building it; when there is none yet - a window built before the application's loop runs, a
    /// plate before it joins the scene - once the element joins its tree, in its instance.</summary>
    /// <param name="anchor">The nearest element the object is written under; null when there is none.</param>
    /// <param name="target">The object the property is on.</param>
    /// <param name="property">The property's name.</param>
    /// <param name="key">The resource's key.</param>
    public static void ResolveOnPlainObject(IAdamantiumComponent anchor, object target, string property, string key)
    {
        var resources = (anchor != null ? ResourceContext.ResourcesFor(anchor) : null)
                        ?? Dispatcher.DispatcherLoop.OfThisThread?.ResourceManager;
        if (resources != null)
        {
            Assign(target, property, resources.FindResourceInScope(key, ResourceScope.Local) ?? resources.FindResource(key));
            return;
        }

        if (anchor is not IUIComponent visual)
        {
            return;
        }

        EventHandler<VisualTreeAttachmentEventArgs> joined = null;
        joined = (_, _) =>
        {
            if (ResourceContext.ResourcesOf(visual) is not { } scoped)
            {
                return;
            }

            visual.AttachedToVisualTreeEvent -= joined;
            Assign(target, property, scoped.FindResource(visual, key));
        };
        visual.AttachedToVisualTreeEvent += joined;
    }

    private static void Assign(object target, string property, object value)
    {
        if (value != null)
        {
            target.GetType().GetProperty(property)?.SetValue(target, value);
        }
    }

    /// <summary>Applies a <c>{ResourceReference}</c> written directly on any component's property: resolves Theme/Global
    /// now and, for visual-tree targets, re-resolves tree-scoped on attach.</summary>
    /// <param name="target">The component the property is on.</param>
    /// <param name="property">The property's name.</param>
    /// <param name="key">The resource's key.</param>
    /// <param name="priority">The priority a literal written there would get: Template inside a ControlTemplate, so
    /// triggers can still change it; Local on an element.</param>
    public static void SetDeferred(IAdamantiumComponent target, string property, string key,
        ValuePriority priority = ValuePriority.Local)
    {
        var resourceManager = ResourceContext.ResourcesFor(target);

        var baseline = resourceManager?.FindResource(key);
        if (baseline != null)
            target.SetValue(property, baseline, priority);

        if (target is IUIComponent visual)
        {
            // Remembered as well as re-resolved on attach. Attaching is not the only thing that changes the answer:
            // an element inside a theme SCOPE resolves against that scope's theme, and the scope can be switched while
            // the element sits still - a preview pane changing its variant. Without the record there would be nothing
            // to ask again with, and the pane would keep the colors it happened to attach with.
            _pending.GetValue(target, static _ => []).Add((property, key, priority));

            visual.AttachedToVisualTreeEvent += (_, _) =>
            {
                // The application's resources as they are when the element arrives: there may have been none yet when
                // the reference was written - a template built before the application context was.
                var scoped = ResourceContext.ResourcesOf(visual)?.FindResource(visual, key);
                if (scoped != null)
                    visual.SetValue(property, scoped, priority);
            };
            return;
        }

        if (target is IFundamentalUIComponent logical)
        {
            // In the LOGICAL tree alone - a property grid's line - it never reaches the visual one, so it is answered as
            // it joins its logical parent, whose resources a view declares.
            _pending.GetValue(target, static _ => []).Add((property, key, priority));

            logical.AttachedToLogicalTree += (_, _) =>
            {
                var scoped = ResourceContext.ResourcesOf(logical)?.FindResource(logical, key);
                if (scoped != null)
                    logical.SetValue(property, scoped, priority);
            };
            return;
        }

        // A NON-VISUAL target - a brush, a gradient stop - takes no part in the visual tree, so a resource declared on a
        // VIEW was simply never found and the brush painted nothing, silently. Remember the ask instead: the target
        // reaches a tree later, when an element takes it for one of its properties (see Resolve).
        _pending.GetValue(target, static _ => []).Add((property, key, priority));
    }

    /// <summary>Answers the resources asked of <paramref name="element"/> while it was in no instance from the one it
    /// joined: built before its window, as a template's part is, it had nothing to ask.</summary>
    internal static void Join(FundamentalUIComponent element)
    {
        if (element.ResourceManager is not { } resources || !_pending.TryGetValue(element, out var asks))
        {
            return;
        }

        foreach (var ask in asks)
        {
            if (resources.FindResource(element, ask.Key) is { } value) element.SetValue(ask.Property, value, ask.Priority);
        }
    }

    /// <summary>Whether this target is still waiting on a resource that only a tree can answer.</summary>
    public static bool HasPending(IAdamantiumComponent target) => _pending.TryGetValue(target, out _);

    /// <summary>Re-resolves every attribute <c>{ResourceReference}</c> in the subtree after its theme scope changed; styles
    /// are handled by re-theming. A walk, for a rare explicit act.</summary>
    public static void ReResolveSubtree(IUIComponent root)
    {
        if (root == null) return;

        ResolveThrough(root, root);
        if (root is IResolvesOwnResources own)
        {
            own.ResolveResources();
        }

        foreach (var binding in Data.BindingEngine.GetBindings(root))
        {
            binding.ResolveSubstitutesAgain();
        }

        ReResolveParts(root);
        foreach (var child in root.VisualChildren) ReResolveSubtree(child);
    }

    // Parts that sit in the logical tree only, as inlines do: no visual walk reaches them.
    private static void ReResolveParts(IFundamentalUIComponent owner)
    {
        foreach (var part in owner.LogicalChildren)
        {
            if (part is IUIComponent)
            {
                continue;
            }

            if (part is IResolvesOwnResources own)
            {
                own.ResolveResources();
            }

            ReResolveParts(part);
        }
    }

    /// <summary>Answer a non-visual target's deferred resources from <paramref name="anchor"/>'s position in the tree.
    /// Called when the target finally has one. Entries are kept, not consumed: a theme swap re-resolves through the same
    /// anchor, and the ask is what stays true, not the answer.</summary>
    public static void Resolve(IAdamantiumComponent target, IUIComponent anchor)
    {
        if (anchor == null || !_pending.TryGetValue(target, out _))
        {
            return;
        }

        ResolveThrough(target, anchor);

        // And AGAIN when the anchor enters the tree: markup assigns a brush to its element BEFORE that element is added
        // to its parent, so the walk above starts from an element that has no ancestors yet.
        anchor.AttachedToVisualTreeEvent += (_, _) => ResolveThrough(target, anchor);
    }

    // What a deferred {ResourceReference} on a non-visual target's property answers from where the anchor stands, written
    // nowhere: for a target shared by elements in different theme scopes, as a text style is, each asks for its own.
    internal static bool TryAnswer(IAdamantiumComponent target, string property, IUIComponent anchor, out object answer)
    {
        answer = null;
        var resourceManager = ResourceContext.ResourcesOf(anchor);
        if (anchor == null || resourceManager == null || !_pending.TryGetValue(target, out var asks))
        {
            return false;
        }

        foreach (var ask in asks)
        {
            if (ask.Property == property)
            {
                answer = resourceManager.FindResource(anchor, ask.Key);
                return answer != null;
            }
        }

        return false;
    }

    /// <summary>Answers a non-visual target's deferred resources from where <paramref name="anchor"/> stands now, once and
    /// with nothing subscribed: for a target that hears of its own attaching, as an inline does.</summary>
    public static void ResolveFrom(IAdamantiumComponent target, IUIComponent anchor)
    {
        if (anchor != null)
        {
            ResolveThrough(target, anchor);
        }
    }

    private static void ResolveThrough(IAdamantiumComponent target, IUIComponent anchor)
    {
        if (!_pending.TryGetValue(target, out var asks))
        {
            return;
        }

        var resourceManager = ResourceContext.ResourcesOf(anchor);
        if (resourceManager == null)
        {
            return;
        }

        var resolvedAny = false;
        foreach (var ask in asks)
        {
            var scoped = resourceManager.FindResource(anchor, ask.Key);
            if (scoped == null)
            {
                continue;
            }

            target.SetValue(ask.Property, scoped);
            resolvedAny = true;
        }

        // RE-RECORD, not a paint re-bake: a texture is asked for while the unit is routed into a batch, so an ImageBrush
        // that got its source this way would otherwise stay empty for ever - the value there, nobody looking again.
        if (resolvedAny)
        {
            anchor.InvalidateRender(false);
        }
    }
}
