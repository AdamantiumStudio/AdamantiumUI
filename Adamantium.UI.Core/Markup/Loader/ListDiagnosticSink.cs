using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.UI.Markup.AST;
using Adamantium.UI.Markup.CodeGeneration;

namespace Adamantium.UI.Core.Markup;

/// <summary>Collects the transformer's diagnostics into a flat string list for the loader result.</summary>
internal sealed class ListDiagnosticSink : IDiagnosticSink
{
    private readonly List<string> _messages;
    public ListDiagnosticSink(List<string> messages) => _messages = messages;

    public bool HasErrors { get; private set; }

    /// <summary>Whether <paramref name="message"/> says something went wrong: it is no warning or note of a sink.</summary>
    public static bool IsError(string message) =>
        !message.StartsWith("warning:", StringComparison.Ordinal) && !message.StartsWith("info:", StringComparison.Ordinal);

    /// <summary>Where the first error with a known place is; default while there is none.</summary>
    public AumlSourceSpan FirstErrorAt { get; private set; }

    public void ReportError(string hintName, string message, IAumlLineInfo at = null)
    {
        HasErrors = true;
        NotePlace(at is { Line: > 0 } ? new AumlSourceSpan(at.Line, at.Position) : default);
        _messages.Add($"error: {message}{Where(at)}");
    }

    public void ReportWarning(string hintName, string message, IAumlLineInfo at = null) => _messages.Add($"warning: {message}{Where(at)}");
    public void ReportInfo(string hintName, string message, IAumlLineInfo at = null) => _messages.Add($"info: {message}{Where(at)}");
    public void ReportLogMessage(string hintName, LogMessage message) => _messages.Add(message?.ToString());

    /// <summary>Says what stopped the loading itself, and where; default for no known place.</summary>
    public void ReportFailure(string message, AumlSourceSpan at)
    {
        NotePlace(at);
        _messages.Add(message);
    }

    private void NotePlace(AumlSourceSpan at)
    {
        if (FirstErrorAt == default)
        {
            FirstErrorAt = at;
        }
    }

    private static string Where(IAumlLineInfo at) => at == null || at.Line <= 0 ? string.Empty : $" ({at.Line},{at.Position})";
}
