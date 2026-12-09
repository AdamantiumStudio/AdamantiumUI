using System;
using Serilog.Core;
using Serilog.Events;

namespace Adamantium.UI.Automation;

internal sealed class LogJournalSink : ILogEventSink
{
    public void Emit(LogEvent logEvent) =>
        ErrorJournal.Add("Log", logEvent.Exception == null
            ? logEvent.RenderMessage()
            : $"{logEvent.RenderMessage()}: {Describe(logEvent.Exception)}");

    // The exception that started it: a view built by reflection that threw says TargetInvocationException alone.
    private static string Describe(Exception exception)
    {
        var root = exception.GetBaseException();
        var text = $"{exception.GetType().Name}: {exception.Message}";
        return ReferenceEquals(root, exception) ? text : $"{text} <- {root.GetType().Name}: {root.Message}";
    }
}
