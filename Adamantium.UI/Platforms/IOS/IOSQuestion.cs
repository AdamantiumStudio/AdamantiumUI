using System;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Answers a question of UIKit's: an error goes to the log, as it cannot go through UIKit.</summary>
internal static class IOSQuestion
{
    /// <summary>What <paramref name="answer"/> gives, or <paramref name="none"/> where it fails or there is no one to
    /// ask.</summary>
    public static TAnswer Ask<TAsked, TAnswer>(TAsked asked, Func<TAsked, TAnswer> answer, TAnswer none)
        where TAsked : class
    {
        if (asked == null)
        {
            return none;
        }

        try
        {
            return answer(asked);
        }
        catch (Exception e)
        {
            Serilog.Log.Logger.Warning(e, "A question of UIKit's went unanswered");
            return none;
        }
    }

    /// <summary>Has <paramref name="asked"/> do what UIKit asks for; false where it fails or there is no one to ask.
    /// </summary>
    public static bool Do<TAsked>(TAsked asked, Action<TAsked> act) where TAsked : class => Ask(asked, target =>
    {
        act(target);
        return true;
    }, false);
}
