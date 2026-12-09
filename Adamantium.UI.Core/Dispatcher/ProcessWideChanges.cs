using System.Runtime.CompilerServices;
using Adamantium.Localization;
using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Core.Dispatcher;

/// <summary>What the whole process tells - the OS appearance, the application's language, its code updated - carried to
/// every loop, each on its own thread, for its own instance's trees. The loops are held weakly, so a loop gone takes nothing with it.</summary>
internal static class ProcessWideChanges
{
    private static readonly ConditionalWeakTable<DispatcherLoop, object> Loops = new();

    // As the assembly loads, before any of the UI subscribes: on the thread that changed the language, its loop's bindings
    // are written in it before anything else listening to the language reads them; another loop's are on its own thread.
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Listen()
    {
        SystemAppearance.Changed += (_, _) => Tell(ThemeContext.RestyleSystemFollowers);
        Languages.Changed += (_, _) => Tell(static loop => loop.LanguageFollowers.TellTheLanguage(loop));
    }
#pragma warning restore CA2255

    /// <summary>Has <paramref name="loop"/> hear what the process tells from now on.</summary>
    public static void Hear(DispatcherLoop loop) => Loops.TryAdd(loop, null);

    /// <summary>Has every loop do <paramref name="work"/> on its own thread - for its own instance's trees.</summary>
    public static void TellEveryLoop(Action<DispatcherLoop> work) => Tell(work);

    private static void Tell(Action<DispatcherLoop> work)
    {
        foreach (var entry in Loops)
        {
            var loop = entry.Key;
            loop.RunOnLoop(() => work(loop));
        }
    }
}
