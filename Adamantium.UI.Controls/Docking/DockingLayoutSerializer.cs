using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Adamantium.Navigation;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Controls.Docking;

/// <summary>Reads and writes a <see cref="DockingLayout"/> as versioned JSON naming panes by id. The area decides which ids
/// it can still produce; the caller's <c>keepPane</c> decides what is saved.</summary>
public static class DockingLayoutSerializer
{
    private static readonly string[] PaneTables = ["restore", "states", "hidden"];

    public const int Version = 1;

    /// <summary>Writes a layout as text.</summary>
    /// <param name="layout">The layout written.</param>
    /// <param name="keepPane">Whether a pane is written; null writes every pane.</param>
    /// <param name="restoreKeyOf">What the application needs in order to make a pane again (<see cref="Pane.RestoreKey"/>).
    /// Written beside the id, so a pane that was opened by code - and therefore does not exist at start-up - can be
    /// recreated instead of silently dropped.</param>
    /// <param name="stateOf">A pane's own state - what it scrolled to, which of its tabs was open - or null.</param>
    /// <param name="layoutVersion">The application's version of its panes, so a later one can tell an old file.</param>
    /// <param name="hidden">Tools put away, with the zone each comes back to - so a closed tool stays closed.</param>
    /// <param name="activePane">The pane being worked in, which is worked in again once the layout is loaded.</param>
    public static string Save(DockingLayout layout, Func<string, bool> keepPane = null, Func<string, string> restoreKeyOf = null,
        Func<string, string> stateOf = null, int layoutVersion = 0, IEnumerable<KeyValuePair<string, DockZone>> hidden = null,
        string activePane = null)
    {
        if (layout == null) return null;

        var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            if (layoutVersion != 0) writer.WriteNumber("layoutVersion", layoutVersion);

            var put = new Dictionary<string, DockZone>();
            foreach (var pair in hidden ?? [])
            {
                if (keepPane?.Invoke(pair.Key) != false)
                {
                    put[pair.Key] = pair.Value;
                }
            }

            if (activePane != null && keepPane?.Invoke(activePane) != false)
            {
                writer.WriteString("active", activePane);
            }

            // id -> what makes it again, for the ones that need making. Written once for the whole layout rather than
            // beside every mention: a pane appears in exactly one group, but the table reads far better than a key
            // buried in a tree, and a future reader can see at a glance what a file expects the application to provide.
            var keys = CollectRestoreKeys(layout, keepPane, restoreKeyOf, put.Keys);
            if (keys.Count > 0)
            {
                writer.WriteStartObject("restore");
                foreach (var pair in keys) writer.WriteString(pair.Key, pair.Value);
                writer.WriteEndObject();
            }

            var states = CollectRestoreKeys(layout, keepPane, stateOf, put.Keys);
            if (states.Count > 0)
            {
                writer.WriteStartObject("states");
                foreach (var pair in states) writer.WriteString(pair.Key, pair.Value);
                writer.WriteEndObject();
            }

            if (put.Count > 0)
            {
                writer.WriteStartObject("hidden");
                foreach (var pair in put)
                {
                    writer.WriteString(pair.Key, pair.Value.ToString());
                }

                writer.WriteEndObject();
            }

            writer.WriteStartArray("roots");

            foreach (var root in layout.Roots)
            {
                WriteRoot(writer, root, keepPane);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>What a saved layout expects the application to be able to make: pane id -> restore key. Read BEFORE the
    /// layout is applied, so the panes can be brought into being and the arrangement then simply finds them.</summary>
    public static IReadOnlyDictionary<string, string> ReadRestoreKeys(string text) => ReadTable(text, "restore");

    /// <summary>What each pane said of its own state when the layout was saved: pane id -> state.</summary>
    public static IReadOnlyDictionary<string, string> ReadStates(string text) => ReadTable(text, "states");

    /// <summary>The tools that were put away when the layout was saved: pane id -> the zone it comes back to.</summary>
    public static IReadOnlyDictionary<string, DockZone> ReadHidden(string text)
    {
        var hidden = new Dictionary<string, DockZone>();
        foreach (var pair in ReadTable(text, "hidden"))
        {
            if (Enum.TryParse<DockZone>(pair.Value, out var zone))
            {
                hidden[pair.Key] = zone;
            }
        }

        return hidden;
    }

    private static Dictionary<string, string> ReadTable(string text, string name)
    {
        var keys = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(text)) return keys;

        try
        {
            using var document = JsonDocument.Parse(text);
            if (!document.RootElement.TryGetProperty(name, out var table) || table.ValueKind != JsonValueKind.Object)
            {
                return keys;
            }

            foreach (var pair in table.EnumerateObject())
            {
                if (pair.Value.ValueKind == JsonValueKind.String && pair.Value.GetString() is { Length: > 0 } key)
                {
                    keys[pair.Name] = key;
                }
            }
        }
        catch (JsonException)
        {
            // A corrupt file is the caller's problem to report once, on Load - not twice.
        }

        return keys;
    }

    /// <summary>The application's version of its panes a layout was saved with; 0 when it gave none.</summary>
    public static int ReadLayoutVersion(string text) => ReadRoot(text, root =>
        root.TryGetProperty("layoutVersion", out var version) && version.TryGetInt32(out var value) ? value : 0);

    /// <summary>The pane that was being worked in when the layout was saved, or null.</summary>
    public static string ReadActivePane(string text) => ReadRoot(text, root =>
        root.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.String ? active.GetString() : null);

    private static T ReadRoot<T>(string text, Func<JsonElement, T> read)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            return read(document.RootElement);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>The same layout with its pane ids renamed - a pane the application has since given another id keeps its
    /// place. <paramref name="rename"/> returns the new id; one that names no pane any more is dropped on load.</summary>
    public static string RenamePanes(string text, Func<string, string> rename) =>
        rename == null ? text : MapPanes(text, rename, null);

    /// <summary>The same layout without the panes of <paramref name="leftOut"/>: they are gone from it - from its tree,
    /// its edge bars, the panes it would make again and the tools it put away - as if never saved.</summary>
    public static string WithoutPanes(string text, IReadOnlyCollection<string> leftOut) =>
        leftOut is not { Count: > 0 } ? text : MapPanes(text, null, leftOut);

    // Every pane id of the layout renamed - left as it is where rename gives none, or there is no rename - and those of
    // leftOut taken out.
    private static string MapPanes(string text, Func<string, string> rename, IReadOnlyCollection<string> leftOut)
    {
        string Mapped(string id) => leftOut != null && leftOut.Contains(id) ? null : rename?.Invoke(id) ?? id;

        if (string.IsNullOrWhiteSpace(text)) return text;

        JsonNode root;
        try
        {
            root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException)
        {
            return text;
        }

        if (root is not JsonObject layout) return text;

        foreach (var table in PaneTables)
        {
            if (layout[table] is not JsonObject entries) continue;

            var mapped = new JsonObject();
            foreach (var pair in entries.ToList())
            {
                if (Mapped(pair.Key) is { } id) mapped[id] = pair.Value?.DeepClone();
            }

            layout[table] = mapped;
        }

        if (layout["active"] is JsonValue value && value.TryGetValue<string>(out var active))
        {
            if (Mapped(active) is { } id) layout["active"] = id;
            else layout.Remove("active");
        }

        RenameIn(layout["roots"]);
        return layout.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

        // Every "panes" list wherever it stands - the tree, the edge bars.
        void RenameIn(JsonNode node)
        {
            switch (node)
            {
                case JsonArray array:
                    foreach (var item in array) RenameIn(item);
                    break;

                case JsonObject element:
                    foreach (var pair in element.ToList())
                    {
                        if (pair.Key == "panes" && pair.Value is JsonArray ids)
                        {
                            // A group's active tab is its index: it shifts down by whatever is taken out ahead of it.
                            var active = element["active"] is JsonValue saved && saved.TryGetValue<int>(out var index)
                                ? index
                                : (int?)null;
                            var shift = 0;
                            for (var i = ids.Count - 1; i >= 0; i--)
                            {
                                if (ids[i] is not JsonValue value || !value.TryGetValue<string>(out var id)) continue;

                                if (Mapped(id) is { } mapped)
                                {
                                    ids[i] = mapped;
                                    continue;
                                }

                                ids.RemoveAt(i);
                                if (i < active) shift++;
                            }

                            if (active is { } was)
                                element["active"] = Math.Clamp(was - shift, 0, Math.Max(ids.Count - 1, 0));
                        }
                        else
                        {
                            RenameIn(pair.Value);
                        }
                    }
                    break;
            }
        }
    }

    private static Dictionary<string, string> CollectRestoreKeys(DockingLayout layout, Func<string, bool> keep, Func<string, string> keyOf,
        IEnumerable<string> hidden)
    {
        var keys = new Dictionary<string, string>();
        if (keyOf == null) return keys;

        foreach (var id in hidden)
        {
            Collect(id);
        }

        foreach (var root in layout.Roots)
        {
            foreach (var id in DockingLayout.PanesIn(root.Content)) Collect(id);

            foreach (var bar in root.Bars.Values)
            {
                foreach (var group in bar)
                {
                    foreach (var id in group.PaneIds) Collect(id);
                }
            }
        }

        return keys;

        void Collect(string id)
        {
            if (!Keep(id, keep)) return;

            var key = keyOf(id);
            if (!string.IsNullOrEmpty(key)) keys[id] = key;
        }
    }

    /// <summary>Reads a layout back, or null for text this version does not understand. Ids <paramref name="knownPane"/>
    /// rejects are dropped, with any groups and splits left empty.</summary>
    public static DockingLayout Load(string text, Func<string, bool> knownPane = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;

            if (!root.TryGetProperty("version", out var version) || version.GetInt32() > Version) return null;
            if (!root.TryGetProperty("roots", out var roots) || roots.ValueKind != JsonValueKind.Array) return null;

            var layout = new DockingLayout();
            foreach (var element in roots.EnumerateArray())
            {
                var read = ReadRoot(element, layout, knownPane);
                if (read != null) layout.Roots.Add(read);
            }

            if (layout.Roots.Count == 0) return null;

            // Dropping ids leaves the same debris any other removal does - a split down to one child, a group down to
            // none - and a loaded layout has to arrive in the shape the rest of the code expects, not in a special one.
            layout.Normalize();
            return layout.Main != null ? layout : null;
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static void WriteRoot(Utf8JsonWriter writer, DockingRoot root, Func<string, bool> keep)
    {
        writer.WriteStartObject();
        writer.WriteBoolean("main", root.IsMain);

        // The ONE piece of absolute geometry in a layout, and only worth writing for a window that has one: everything
        // below is fractions, which is what lets a saved layout survive a different screen untouched.
        if (root.Bounds.Width > 0 && root.Bounds.Height > 0)
        {
            writer.WriteStartArray("bounds");
            writer.WriteNumberValue(root.Bounds.X);
            writer.WriteNumberValue(root.Bounds.Y);
            writer.WriteNumberValue(root.Bounds.Width);
            writer.WriteNumberValue(root.Bounds.Height);
            writer.WriteEndArray();
        }

        // The window's OWN document area travels with its tree: which node is the area has to survive the round trip, or
        // the center stops existing the moment the layout is loaded and the next document opens wherever it likes.
        if (WriteNode(writer, "content", root.DocumentWell, root.Content, keep) == false)
        {
            writer.WriteNull("content");
        }

        // The edge bars are written SEPARATELY from the tree, because that is where they live.
        var wroteBars = false;
        foreach (var bar in root.Bars)
        {
            if (bar.Value.Count == 0) continue;

            if (!wroteBars)
            {
                writer.WriteStartObject("bars");
                wroteBars = true;
            }

            writer.WriteStartArray(bar.Key.ToString());
            foreach (var group in bar.Value) WriteGroup(writer, root.DocumentWell, group, keep);
            writer.WriteEndArray();
        }

        if (wroteBars) writer.WriteEndObject();

        writer.WriteEndObject();
    }

    // Returns false when the node writes nothing at all - every pane in it was dropped by keepPane.
    private static bool WriteNode(Utf8JsonWriter writer, string name, PaneNode well, PaneNode node, Func<string, bool> keep)
    {
        switch (node)
        {
            case PaneGroupNode group when Written(group, well, keep):
                writer.WritePropertyName(name);
                WriteGroup(writer, well, group, keep);
                return true;

            case PaneSplitNode split when Written(split, well, keep):
                writer.WritePropertyName(name);
                WriteSplit(writer, well, split, keep);
                return true;

            default:
                return false;
        }
    }

    // The document area is written even with nothing saved in it - documents never are. It is a PLACE: lost, the tools
    // closed up over the hole, and one of them came back as the documents.
    private static bool Written(PaneNode node, PaneNode well, Func<string, bool> keep) =>
        HasSavedPane(node, keep) || Contains(node, well);

    private static bool Contains(PaneNode node, PaneNode wanted)
    {
        if (wanted == null) return false;
        if (ReferenceEquals(node, wanted)) return true;
        return node is PaneSplitNode split && split.Children.Any(child => Contains(child, wanted));
    }

    private static void WriteSplit(Utf8JsonWriter writer, PaneNode well, PaneSplitNode split, Func<string, bool> keep)
    {
        // A divided document area with nothing saved in it comes back as the one empty group it would close up to.
        if (ReferenceEquals(split, well) && !HasSavedPane(split, keep))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("panes");
            writer.WriteEndArray();
            writer.WriteString("length", split.Length.ToString());
            writer.WriteBoolean("well", true);
            writer.WriteEndObject();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("split", split.Orientation.ToString());
        writer.WriteString("length", split.Length.ToString());

        // A SPLIT can be the document area too, once the area has been divided. Written only on the group
        // before, a saved split area came back as an ordinary row and its editors as tools.
        if (ReferenceEquals(split, well)) writer.WriteBoolean("well", true);

        writer.WriteStartArray("children");

        foreach (var child in split.Children)
        {
            switch (child)
            {
                case PaneGroupNode group when Written(group, well, keep):
                    WriteGroup(writer, well, group, keep);
                    break;
                case PaneSplitNode nested when Written(nested, well, keep):
                    WriteSplit(writer, well, nested, keep);
                    break;
            }
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteGroup(Utf8JsonWriter writer, PaneNode well, PaneGroupNode group, Func<string, bool> keep)
    {
        writer.WriteStartObject();

        writer.WriteStartArray("panes");
        foreach (var id in group.PaneIds)
        {
            if (Keep(id, keep)) writer.WriteStringValue(id);
        }
        writer.WriteEndArray();

        writer.WriteNumber("active", ActiveAmongSaved(group, keep));
        writer.WriteString("length", group.Length.ToString());
        writer.WriteString("restore", group.RestoreLength.ToString());
        if (group.RestoresAcross)
        {
            writer.WriteBoolean("across", true);
        }

        if (group.State != PaneGroupState.Docked) writer.WriteString("state", group.State.ToString());

        if (ReferenceEquals(group, well)) writer.WriteBoolean("well", true);

        writer.WriteEndObject();
    }

    private static DockingRoot ReadRoot(JsonElement element, DockingLayout layout, Func<string, bool> known)
    {
        // Which node this window's document area is, collected as the tree is read - it is a node in that tree, so it
        // cannot be named before the tree exists.
        PaneNode well = null;

        var content = element.TryGetProperty("content", out var contentElement) && contentElement.ValueKind == JsonValueKind.Object
            ? ReadNode(contentElement, layout, known, ref well)
            : null;

        var root = new DockingRoot(content, element.TryGetProperty("main", out var main) && main.GetBoolean());

        if (element.TryGetProperty("bounds", out var bounds) && bounds.ValueKind == JsonValueKind.Array
            && bounds.GetArrayLength() == 4)
        {
            root.Bounds = new Rect(
                bounds[0].GetDouble(), bounds[1].GetDouble(),
                bounds[2].GetDouble(), bounds[3].GetDouble());
        }

        if (element.TryGetProperty("bars", out var bars) && bars.ValueKind == JsonValueKind.Object)
        {
            foreach (var bar in bars.EnumerateObject())
            {
                if (!Enum.TryParse<DockZone>(bar.Name, out var edge) || !root.Bars.ContainsKey(edge)) continue;

                foreach (var group in bar.Value.EnumerateArray())
                {
                    var read = ReadGroup(group, known, ref well);
                    if (!read.IsEmpty) root.Bars[edge].Add(read);
                }
            }
        }

        root.DocumentWell = well;

        return content != null || HasBarredPanes(root) ? root : null;
    }

    private static PaneNode ReadNode(JsonElement element, DockingLayout layout, Func<string, bool> known, ref PaneNode well)
    {
        if (element.TryGetProperty("split", out var orientation))
        {
            var split = new PaneSplitNode
            {
                Orientation = Enum.TryParse<Orientation>(orientation.GetString(), out var value) ? value : Orientation.Horizontal,
                Length = ReadLength(element, "length")
            };

            if (element.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in children.EnumerateArray())
                {
                    var node = ReadNode(child, layout, known, ref well);
                    if (node != null) split.Add(node);
                }
            }

            var isTheWell = element.TryGetProperty("well", out var isWell) && isWell.GetBoolean();

            // A split that lost every child to a dropped document is not a split any more - but the document area stays,
            // as the empty group it closes up to.
            if (split.Children.Count == 0)
            {
                if (!isTheWell) return null;

                var empty = new PaneGroupNode { Length = split.Length, ActiveIndex = -1 };
                well = empty;
                return empty;
            }

            if (isTheWell) well = split;
            return split;
        }

        // An empty group is dropped, unless it is the document area: that is a place, not a group of panes.
        var group = ReadGroup(element, known, ref well);
        return group.IsEmpty && !ReferenceEquals(group, well) ? null : group;
    }

    private static PaneGroupNode ReadGroup(JsonElement element, Func<string, bool> known, ref PaneNode well)
    {
        var group = new PaneGroupNode
        {
            Length = ReadLength(element, "length"),
            RestoreLength = ReadLength(element, "restore"),
            RestoresAcross = element.TryGetProperty("across", out var across) && across.ValueKind == JsonValueKind.True
        };

        var dropped = 0;
        if (element.TryGetProperty("panes", out var panes) && panes.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            var saved = element.TryGetProperty("active", out var savedActive) && savedActive.TryGetInt32(out var a) ? a : 0;

            foreach (var pane in panes.EnumerateArray())
            {
                var id = pane.GetString();
                if (string.IsNullOrEmpty(id)) continue;

                if (known != null && !known(id))
                {
                    if (index < saved) dropped++;   // the active tab shifts down by whatever vanished ahead of it
                    index++;
                    continue;
                }

                group.PaneIds.Add(id);
                index++;
            }
        }

        group.ActiveIndex = element.TryGetProperty("active", out var active) && active.TryGetInt32(out var wasActive)
            ? group.IsEmpty ? -1 : Math.Clamp(wasActive - dropped, 0, group.PaneIds.Count - 1)
            : group.IsEmpty ? -1 : 0;

        if (element.TryGetProperty("state", out var state)
            && Enum.TryParse<PaneGroupState>(state.GetString(), out var parsed))
        {
            group.State = parsed;
        }

        // A REVEALED panel is not a state to come back in: it is a glance at a tool, and a layout that reopens with a
        // flyout hanging over it restores a gesture rather than an arrangement.
        if (group.State == PaneGroupState.Revealed) group.State = PaneGroupState.Collapsed;

        // An EMPTY area still counts: the center is a place, and a layout saved with nothing open in it comes back with
        // the place, not without one.
        if (element.TryGetProperty("well", out var isWell) && isWell.GetBoolean()) well = group;

        return group;
    }

    private static PaneLength ReadLength(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? PaneLength.Parse(value.GetString())
            : PaneLength.Star;
    }

    private static bool Keep(string paneId, Func<string, bool> keep) => keep == null || keep(paneId);

    private static bool HasSavedPane(PaneNode node, Func<string, bool> keep)
    {
        switch (node)
        {
            case PaneGroupNode group:
                foreach (var id in group.PaneIds)
                {
                    if (Keep(id, keep)) return true;
                }
                return false;

            case PaneSplitNode split:
                foreach (var child in split.Children)
                {
                    if (HasSavedPane(child, keep)) return true;
                }
                return false;

            default:
                return false;
        }
    }

    // Which tab is active among the ones that survive the filter: dropping the documents ahead of it would otherwise
    // leave the index pointing past the end, or at somebody else.
    private static int ActiveAmongSaved(PaneGroupNode group, Func<string, bool> keep)
    {
        var active = -1;
        var written = 0;

        for (var i = 0; i < group.PaneIds.Count; i++)
        {
            if (!Keep(group.PaneIds[i], keep)) continue;

            if (i == group.ActiveIndex) active = written;
            written++;
        }

        return active >= 0 ? active : written > 0 ? 0 : -1;
    }

    private static bool HasBarredPanes(DockingRoot root)
    {
        foreach (var bar in root.Bars.Values)
        {
            if (bar.Count > 0) return true;
        }

        return false;
    }
}
