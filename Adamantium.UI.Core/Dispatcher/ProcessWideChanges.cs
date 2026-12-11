using System.Runtime.CompilerServices;
using Adamantium.Localization;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>What the whole process tells - the OS appearance, the application's language, its code updated - carried to
/// every context of the UI, each on its own thread, for its own trees. The contexts are held weakly, so one gone takes
/// nothing with it.</summary>
internal static class ProcessWideChanges
{
    private static readonly ConditionalWeakTable<UIContext, object> Contexts = new();

    // As the assembly loads, before any of the UI subscribes: on the thread that changed the language, its context's
    // bindings are written in it before anything else listening to the language reads them; another's on its own thread.
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Listen()
    {
        SystemAppearance.Changed += (_, _) => Tell(ThemeContext.RestyleSystemFollowers);
        Languages.Changed += (_, _) => Tell(static context => context.LanguageFollowers.TellTheLanguage(context));
    }
#pragma warning restore CA2255

    /// <summary>Has <paramref name="context"/> hear what the process tells from now on.</summary>
    public static void Hear(UIContext context) => Contexts.TryAdd(context, null);

    /// <summary>Has every context do <paramref name="work"/> on its own thread - for its own trees.</summary>
    public static void TellEveryContext(Action<UIContext> work) => Tell(work);

    private static void Tell(Action<UIContext> work)
    {
        foreach (var entry in Contexts)
        {
            var context = entry.Key;
            context.Dispatcher.Loop.RunOnLoop(() => work(context));
        }
    }
}
