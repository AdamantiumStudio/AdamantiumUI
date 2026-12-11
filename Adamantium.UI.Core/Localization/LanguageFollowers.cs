using System.Linq;
using System.Runtime.CompilerServices;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core.Localization;

/// <summary>The bindings of one context that write again when the application's language changes - a {Localize}, a value
/// written in the language's culture - kept by the context. Held weakly: a binding dropped without closing is not kept alive
/// by the language.</summary>
internal sealed class LanguageFollowers
{
    // The value says whether the binding is still in use: the table itself gives out its keys until their finalization is
    // over, when what they hold may be finalized already.
    private readonly ConditionalWeakTable<BindingExpressionBase, WeakReference<BindingExpressionBase>> _followers = new();

    /// <summary>Has <paramref name="binding"/> follow the language in the instance of its element; one of an element in no
    /// instance follows it in the one the element joins, and writes again there.</summary>
    public static void Follow(BindingExpressionBase binding)
    {
        binding.Language ??= new LanguageFollowing();
        FollowIn(binding, ContextOf(binding));
    }

    public static void Unfollow(BindingExpressionBase binding)
    {
        Leave(binding);
        binding.Language = null;
    }

    private static void FollowIn(BindingExpressionBase binding, UIContext context)
    {
        var following = binding.Language;
        if (context != null && ReferenceEquals(context, following.In))
            return;

        Leave(binding);
        if (context != null)
        {
            context.LanguageFollowers._followers.GetValue(binding,
                static follower => new WeakReference<BindingExpressionBase>(follower));
            following.In = context;
            return;
        }

        if (following.WaitsToJoin || binding.DataContextSource is not FundamentalUIComponent element)
            return;

        following.WaitsToJoin = true;
        element.PostToLoop(() => Join(binding, following));
    }

    // The element joined an instance: the binding follows the language there, and writes again - the language may have
    // changed while it waited. Not one closed meanwhile.
    private static void Join(BindingExpressionBase binding, LanguageFollowing following)
    {
        following.WaitsToJoin = false;
        if (!ReferenceEquals(binding.Language, following))
            return;

        FollowIn(binding, ContextOf(binding));
        if (following.In != null)
            binding.OnLanguageChanged();
    }

    // The context of the binding's element; for one of no element - a column's header, an object of a dictionary - the
    // context whose loop makes it.
    private static UIContext ContextOf(BindingExpressionBase binding) =>
        binding.TargetContext ?? (binding.DataContextSource == null ? UIContext.OfThisThread : null);

    private static void Leave(BindingExpressionBase binding)
    {
        if (binding.Language is not { In: { } context } following)
            return;

        context.LanguageFollowers._followers.Remove(binding);
        following.In = null;
    }

    /// <summary>On <paramref name="context"/>'s thread: its bindings write in the new language first, so what follows the
    /// language otherwise - a window, a docked pane's title - finds them written; then what is in its trees reads it on
    /// the next layout pass.</summary>
    public void TellTheLanguage(UIContext context)
    {
        foreach (var follower in _followers.Select(follower => follower.Value).ToList())
        {
            if (!follower.TryGetTarget(out var binding) || binding.Language == null)
                continue;

            // Its element moved into another context's tree: that one follows the language for it, on its thread.
            if (binding.TargetContext is { } moved && !ReferenceEquals(moved, context))
            {
                FollowIn(binding, moved);
                moved.Dispatcher.Loop.RunOnLoop(binding.OnLanguageChanged);
                continue;
            }

            binding.OnLanguageChanged();
        }

        foreach (var root in context.LayoutManagers.Select(entry => entry.Key).ToList())
        {
            if (root is FundamentalUIComponent element && root.VisualParent == null)
            {
                element.UpdateLanguage();
            }
        }
    }
}
