using System.Linq;
using System.Runtime.CompilerServices;
using Adamantium.Localization;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;

namespace Adamantium.UI.Core.Localization;

/// <summary>The bindings of one instance that write again when the application's language changes - a {Localize}, a value
/// written in the language's culture - kept by its loop. Held weakly: a binding dropped without closing is not kept alive
/// by the language.</summary>
internal sealed class LanguageFollowers
{
    // The value says whether the binding is still in use: the table itself gives out its keys until their finalization is
    // over, when what they hold may be finalized already.
    private readonly ConditionalWeakTable<BindingExpressionBase, WeakReference<BindingExpressionBase>> _followers = new();

    /// <summary>Has <paramref name="binding"/> follow the language in the instance of its element - as it is written now,
    /// in the language now; one of an element in no instance follows it in the one the element joins, written again
    /// there if the language changed meanwhile.</summary>
    public static void Follow(BindingExpressionBase binding)
    {
        // The language it was first written in: connected again later, it may keep what it wrote then.
        if (!binding.FollowsLanguage) binding.LanguageHeard = Languages.Current;
        binding.FollowsLanguage = true;
        FollowIn(binding, LoopOf(binding));
    }

    public static void Unfollow(BindingExpressionBase binding)
    {
        binding.FollowsLanguage = false;
        Leave(binding);
    }

    private static void FollowIn(BindingExpressionBase binding, DispatcherLoop loop)
    {
        if (loop != null && ReferenceEquals(loop, binding.FollowsLanguageIn)) return;

        Leave(binding);
        if (loop != null)
        {
            loop.LanguageFollowers._followers.GetValue(binding,
                static follower => new WeakReference<BindingExpressionBase>(follower));
            binding.FollowsLanguageIn = loop;
            return;
        }

        if (binding.WaitsForLanguageLoop || binding.DataContextSource is not FundamentalUIComponent element) return;

        binding.WaitsForLanguageLoop = true;
        element.PostToLoop(() => CatchUp(binding));
    }

    // The element joined an instance: the binding follows the language there, and says again what it wrote in another.
    private static void CatchUp(BindingExpressionBase binding)
    {
        binding.WaitsForLanguageLoop = false;
        if (!binding.FollowsLanguage) return;

        FollowIn(binding, LoopOf(binding));
        if (binding.FollowsLanguageIn == null || binding.LanguageHeard == Languages.Current) return;

        binding.LanguageHeard = Languages.Current;
        binding.OnLanguageChanged();
    }

    private static void Write(BindingExpressionBase binding)
    {
        binding.LanguageHeard = Languages.Current;
        binding.OnLanguageChanged();
    }

    // The instance of the binding's element; for one of no element - a column's header, an object of a dictionary - the
    // instance whose loop makes it.
    private static DispatcherLoop LoopOf(BindingExpressionBase binding) =>
        binding.TargetLoop ?? (binding.DataContextSource == null ? DispatcherLoop.OfThisThread : null);

    private static void Leave(BindingExpressionBase binding)
    {
        binding.FollowsLanguageIn?.LanguageFollowers._followers.Remove(binding);
        binding.FollowsLanguageIn = null;
    }

    /// <summary>On <paramref name="loop"/>'s thread: its bindings write in the new language first, so what follows the
    /// language otherwise - a window, a docked pane's title - finds them written; then what is in its trees reads it on
    /// the next layout pass.</summary>
    public void TellTheLanguage(DispatcherLoop loop)
    {
        foreach (var follower in _followers.Select(follower => follower.Value).ToList())
        {
            if (!follower.TryGetTarget(out var binding)) continue;

            // Its element moved into another instance's tree: that one follows the language for it, on its thread.
            if (binding.TargetLoop is { } moved && !ReferenceEquals(moved, loop))
            {
                FollowIn(binding, moved);
                moved.RunOnLoop(() => Write(binding));
                continue;
            }

            Write(binding);
        }

        foreach (var root in loop.LayoutManagers.Select(entry => entry.Key).ToList())
        {
            if (root is FundamentalUIComponent element && root.VisualParent == null)
            {
                element.UpdateLanguage();
            }
        }
    }
}
