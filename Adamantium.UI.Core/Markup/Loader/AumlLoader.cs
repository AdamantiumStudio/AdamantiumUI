using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml;
using Adamantium.Core.Reflection;
using Adamantium.Localization;
using Adamantium.UI.Core.Localization;
using Adamantium.UI.Markup;
using Adamantium.UI.Markup.AST;
using Adamantium.UI.Markup.Building;
using Adamantium.UI.Markup.CodeGeneration;
using Adamantium.UI.Markup.CodeGeneration.Reflection;
using Adamantium.UI.Markup.Parsers;

namespace Adamantium.UI.Core.Markup;

/// <summary>
/// Runtime AUML loader: parses markup, resolves it through the engine's own <c>DefaultAumlTransformer</c>
/// (backed by a <see cref="ReflectionTypeResolver"/> over the real loaded assemblies), lowers it to the build plan the
/// generator compiles, and runs that plan by reflection. Used by the live designer to turn an editor buffer into a
/// renderable tree without compiling.
/// </summary>
public static class AumlLoader
{
    private static readonly ConditionalWeakTable<Assembly, LanguageTableShape[]> TablesByAssembly = new();

    /// <summary>Builds the element tree of an AUML text without compiling it.</summary>
    /// <param name="aumlText">The AUML markup.</param>
    /// <param name="assemblies">Where the types it names are looked up, besides the UI's own.</param>
    /// <param name="typeMapper">Optional substitution applied to every resolved type before instantiation
    /// (e.g. map a root <c>IWindow</c> to a headless virtual window). Returns the type to instantiate.</param>
    public static AumlLoadResult Load(string aumlText, IEnumerable<Assembly> assemblies = null, Func<Type, Type> typeMapper = null)
    {
        var result = new AumlLoadResult();
        var sink = new ListDiagnosticSink(result.Diagnostics);
        var lowered = Lower(aumlText, assemblies, sink);
        result.FirstErrorAt = sink.FirstErrorAt;
        result.Ast = lowered?.Ast;
        result.Plan = lowered?.Plan;
        if (lowered?.Plan == null)
        {
            return result;
        }

        var executor = new BuildPlanExecutor(lowered.Resolver, lowered.Assemblies, typeMapper, result.Diagnostics);
        try
        {
            var root = lowered.EntityType == EntityType.Unknown ? null : CreateRoot(lowered.Ast, lowered.Resolver, typeMapper);
            result.Root = executor.Run(lowered.Plan, root);
        }
        catch (Exception e)
        {
            result.Diagnostics.Add($"Instantiate error: {e.Message}");
        }

        result.SourceMap = executor.SourceMap;
        return result;
    }

    internal static LoweredDocument Lower(string aumlText, IEnumerable<Assembly> assemblies, ListDiagnosticSink sink,
        string sourceFilePath = null)
    {
        AumlDocument doc;
        try { doc = AumlParser.Parse(aumlText); }
        catch (XmlException e)
        {
            sink.ReportFailure($"Parse error: {e.Message}", new AumlSourceSpan(e.LineNumber, e.LinePosition));
            return null;
        }
        catch (Exception e) { sink.ReportFailure($"Parse error: {e.Message}", default); return null; }

        if (doc.Root == null) { sink.ReportFailure("Empty / invalid AUML", default); return null; }

        // What the build reports and does not build, the preview reports and does not build either.
        if (doc.HasErrors)
        {
            foreach (var error in doc.Errors)
            {
                sink.ReportError(null, error.Message, error.At);
            }

            if (doc.Errors.Count == 0)
            {
                foreach (var message in doc.Logger.Messages)
                {
                    sink.ReportLogMessage(null, message);
                }
            }

            return null;
        }
        doc.RelativeFilePath ??= "preview.auml";
        doc.RootNamespace ??= "Adamantium.Designer.Preview";
        doc.SourceFilePath = sourceFilePath;

        var asmList = (assemblies ?? AppDomain.CurrentDomain.GetAssemblies()).ToList();
        var resolver = new ReflectionTypeResolver(asmList);
        try
        {
            var container = Transformer(asmList).Transform(doc, resolver, sink);
            // A root of no known type is reported and leaves nothing to build.
            if (container.RootNode == null)
            {
                return new LoweredDocument(doc.Root, EntityType.Unknown, null, resolver, asmList);
            }

            var plan = AumlLowering.Lower(container, sink);
            return new LoweredDocument(doc.Root, container.RootEntityType, plan, resolver, asmList);
        }
        catch (Exception e)
        {
            sink.ReportFailure($"Resolve error: {e.Message}", default);
            return new LoweredDocument(doc.Root, EntityType.Unknown, null, resolver, asmList);
        }
    }

    /// <summary>Applies edited markup to <paramref name="liveRoot"/>, built from <paramref name="previous"/>, in place.
    /// <see cref="AumlLoadResult.Reconciled"/> is false when the root type changed or the markup does not build, and the
    /// caller must rebuild.</summary>
    public static AumlLoadResult Reconcile(object liveRoot, AumlLoadResult previous, string newAumlText,
        IEnumerable<Assembly> assemblies = null, Func<Type, Type> typeMapper = null)
    {
        var result = new AumlLoadResult { Root = liveRoot };
        var oldRoot = RootElementOf(previous?.Plan);
        if (liveRoot == null || oldRoot == null)
        {
            result.Diagnostics.Add("No live tree to reconcile");
            return result;
        }

        var sink = new ListDiagnosticSink(result.Diagnostics);
        var lowered = Lower(newAumlText, assemblies, sink);
        result.FirstErrorAt = sink.FirstErrorAt;
        result.Ast = lowered?.Ast;
        result.Plan = lowered?.Plan;
        var newRoot = RootElementOf(lowered?.Plan);
        if (newRoot == null
            || !string.Equals(oldRoot.Node.TypeReference?.Name, newRoot.Node.TypeReference?.Name, StringComparison.Ordinal))
        {
            return result;
        }

        var executor = new BuildPlanExecutor(lowered.Resolver, lowered.Assemblies, typeMapper, result.Diagnostics);
        var reconciler = new BuildPlanReconciler(executor, lowered.Resolver, result.Diagnostics, liveRoot);
        try
        {
            reconciler.Reconcile(liveRoot, oldRoot, newRoot);
            result.Reconciled = true;
        }
        catch (Exception e)
        {
            result.Diagnostics.Add($"Reconcile error: {e.Message}");
        }

        result.NeedsRebuild = reconciler.MissedChanges;
        AddReused(executor.SourceMap, previous.SourceMap, reconciler.Moved);
        result.SourceMap = executor.SourceMap;
        return result;
    }

    // What the edit left alone was not built again: it stands where the edited markup has it now.
    private static void AddReused(Dictionary<object, AumlSourceSpan> map, IReadOnlyDictionary<object, AumlSourceSpan> before,
        IReadOnlyDictionary<AumlSourceSpan, AumlSourceSpan> moved)
    {
        foreach (var (element, was) in before)
        {
            if (moved.TryGetValue(was, out var now))
            {
                map.TryAdd(element, now);
            }
        }
    }

    private static ElementStep RootElementOf(BuildPlan plan)
    {
        return plan?.Steps.OfType<ElementStep>().FirstOrDefault();
    }

    private static object CreateRoot(AumlAstObjectNode root, ITypeResolver resolver, Func<Type, Type> typeMapper)
    {
        var type = (resolver.Resolve(root.TypeReference.GetFullTypeName()) as ReflectionResolvedType)?.ClrType
                   ?? throw new TypeLoadException($"Unknown type '{root.TypeReference.GetFullTypeName()}'");
        return Activator.CreateInstance(typeMapper?.Invoke(type) ?? type);
    }

    private static DefaultAumlTransformer Transformer(IEnumerable<Assembly> assemblies) => new()
    {
        LanguageTables = assemblies.Where(a => !a.IsDynamic).SelectMany(LanguageTablesOf).ToList(),
    };

    private static LanguageTableShape[] LanguageTablesOf(Assembly assembly) => TablesByAssembly.GetValue(assembly, static a =>
    {
        var strings = typeof(LocalizedStrings).Assembly;
        if (a != strings && AssemblyReferences.Get(a).All(r => r.Name != strings.GetName().Name))
        {
            return [];
        }

        try
        {
            return a.GetTypes()
                .Where(t => t.IsSubclassOf(typeof(LocalizedStrings)))
                .Select(t => Localize.TableOf(t) is ILanguageTable table
                    ? new LanguageTableShape(t.FullName, table.Keys.ToDictionary(k => k, table.PlaceholdersOf))
                    : null)
                .Where(s => s != null)
                .ToArray();
        }
        catch (ReflectionTypeLoadException)
        {
            return [];
        }
    });
}
