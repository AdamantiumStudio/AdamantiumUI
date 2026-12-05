using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Adamantium.Localization.Generators;
using Adamantium.UI.Generators;
using Adamantium.UI.LanguageServer;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Adamantium.XamlTests;

/// <summary>
/// Drives the real <see cref="AumlCodeBehindGenerator"/> (parser -> RoslynTypeResolver -> transformer ->
/// AumlSourceGenerator) over an in-memory .auml file and hands back the emitted C#. This is the only way to verify
/// codegen in-process, so every codegen fixture shares it rather than standing up its own.
/// </summary>
internal static class AumlCodegenHarness
{
    // Force the UI assemblies to load so AppDomain.GetAssemblies() (our reference set) includes them.
    private static readonly Type[] _seed =
    [
        typeof(Adamantium.UI.Controls.Window),
        typeof(Adamantium.UI.Controls.Text.TextBlock),
        typeof(Adamantium.UI.Core.Data.Binding),
        typeof(Adamantium.UI.Core.Data.MultiBinding),
        typeof(Adamantium.Core.TypeParsing.TypeParser),   // force-load Adamantium.Core so codegen resolves OUR TypeParser
        typeof(Adamantium.Fonts.FontStyle),   // the font types text properties take that Adamantium.Core does not hold
        typeof(Adamantium.Localization.PluralRules),   // what a table derives from, and a counted phrase calls
        typeof(Adamantium.UI.ApplicationModel.ApplicationBlueprint),   // the application and its blueprint
        typeof(Adamantium.UI.Themes.FluentTheme.Fluent),   // the themes a blueprint starts on
        typeof(Adamantium.UI.Automation.AutomationSession),   // what a scenario's test runs on
    ];

    /// <summary>The project folder the generators are told of, as the build machine's OS writes it.</summary>
    public static readonly string Root = OperatingSystem.IsWindows() ? @"C:\Test\" : "/Test/";

    /// <summary>A file of the test project by its path relative to <see cref="Root"/>.</summary>
    public static string PathOf(string relative) => Root + relative.Replace('/', System.IO.Path.DirectorySeparatorChar);

    /// <summary>A path as a C# string literal writes it.</summary>
    public static string Literal(string path) => path.Replace("\\", "\\\\");

    public const string WindowHeader =
        "<Window x:Namespace=\"Test.App\" " +
        "xmlns=\"http://adamantium/ui\" " +
        "xmlns:x=\"http://adamantium/ui/xaml/extensions\" ";

    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        private readonly SourceText _text = SourceText.From(content);
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
    }

    private sealed class DictOptions(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value);
    }

    private sealed class DictOptionsProvider : AnalyzerConfigOptionsProvider
    {
        private readonly AnalyzerConfigOptions _global;
        public DictOptionsProvider(Dictionary<string, string> values) => _global = new DictOptions(values);
        public override AnalyzerConfigOptions GlobalOptions => _global;
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => _global;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => _global;
    }

    public static string Errors(IReadOnlyList<Diagnostic> errors) =>
        "generator reported errors: " + string.Join(" | ", errors.Select(e => e.GetMessage()));

    /// <summary>The generator's WARNINGS - what it accepted but thinks you did not mean.</summary>
    public static IReadOnlyList<string> Warnings(string auml)
    {
        var result = Driver(auml).RunGenerators(Compilation()).GetRunResult();
        return result.Diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Warning)
            .Select(d => d.GetMessage())
            .ToArray();
    }

    public static string Generate(string auml, out IReadOnlyList<Diagnostic> errors)
    {
        var result = Driver(auml).RunGenerators(Compilation()).GetRunResult();
        errors = result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        return string.Join("\n\n", result.GeneratedTrees.Select(t => t.GetText().ToString()));
    }

    /// <summary>Generates and then COMPILES the output, returning the generator's errors and the compile errors - proves
    /// the markup is taken and the emitted code actually matches the real API, not just the expected text.</summary>
    public static IReadOnlyList<Diagnostic> Compile(string auml)
    {
        Driver(auml).RunGeneratorsAndUpdateCompilation(Compilation(), out var output, out var generated);
        return generated.Concat(output.GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    }

    /// <summary>A driver that RECORDS its incremental steps, plus the compilation to run it against. The only way to
    /// see whether a step was served from cache: a command-line build cannot show it, because every csc invocation
    /// builds a fresh driver and the cache lives in the driver.</summary>
    public static (CSharpGeneratorDriver Driver, CSharpCompilation Compilation) TrackingDriver(string auml)
    {
        var optionsProvider = new DictOptionsProvider(new Dictionary<string, string>
        {
            ["build_property.RootNamespace"] = "Test.App",
            ["build_property.projectdir"] = Root,
        });

        var driver = CSharpGeneratorDriver.Create(
            generators: [new AumlCodeBehindGenerator().AsSourceGenerator()],
            additionalTexts: [new InMemoryAdditionalText(PathOf("MainWindow.auml"), auml)],
            parseOptions: null,
            optionsProvider: optionsProvider,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        return (driver, Compilation());
    }

    /// <summary>Runs the generators over several files (paths relative to the project) with extra build properties, and
    /// compiles the result against <paramref name="references"/> as well, together with the project's own C#
    /// <paramref name="sources"/>.</summary>
    public static GeneratedProject Project(IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, string> properties = null, IEnumerable<MetadataReference> references = null,
        IEnumerable<string> sources = null)
    {
        var options = new Dictionary<string, string>
        {
            ["build_property.RootNamespace"] = "Test.App",
            ["build_property.projectdir"] = Root,
        };
        foreach (var property in properties ?? new Dictionary<string, string>())
        {
            options["build_property." + property.Key] = property.Value;
        }

        var driver = CSharpGeneratorDriver.Create(
            generators:
            [
                new AumlCodeBehindGenerator().AsSourceGenerator(), new LanguageTableGenerator().AsSourceGenerator(),
                new Adamantium.UI.Generators.Scenarios.ScenarioTestGenerator().AsSourceGenerator()
            ],
            additionalTexts: files.Select(f => (AdditionalText)new InMemoryAdditionalText(PathOf(f.Key), f.Value)),
            parseOptions: null,
            optionsProvider: new DictOptionsProvider(options));

        var compilation = Compilation()
            .WithAssemblyName("Probe" + Guid.NewGuid().ToString("N"))
            .AddReferences(references ?? [])
            .AddSyntaxTrees((sources ?? []).Select(source => CSharpSyntaxTree.ParseText(source)));
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        return new GeneratedProject((CSharpCompilation)output, diagnostics);
    }

    private static readonly Lazy<CSharpCompilation> SharedCompilation = new(Compilation);

    /// <summary>The AUML generator's diagnostics for one file at <paramref name="relativePath"/>, its output also compiled
    /// when <paramref name="compile"/> - with one reference set shared by every call, for sweeps that run thousands.</summary>
    public static IReadOnlyList<Diagnostic> Diagnose(string relativePath, string auml, bool compile)
    {
        var driver = CSharpGeneratorDriver.Create(
            generators: [new AumlCodeBehindGenerator().AsSourceGenerator()],
            additionalTexts: [new InMemoryAdditionalText(PathOf(relativePath), auml)],
            parseOptions: null,
            optionsProvider: new DictOptionsProvider(new Dictionary<string, string>
            {
                ["build_property.RootNamespace"] = "Test.App",
                ["build_property.projectdir"] = Root,
            }));

        if (!compile)
        {
            return driver.RunGenerators(SharedCompilation.Value).GetRunResult().Diagnostics;
        }

        driver.RunGeneratorsAndUpdateCompilation(SharedCompilation.Value, out var output, out var diagnostics);
        return diagnostics.Concat(output.GetDiagnostics()).ToArray();
    }

    private static CSharpCompilation Compilation()
    {
        _ = _seed.Length;   // touch the seed so the assemblies are loaded

        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReferenceCache.Shared.Get(a.Location) ?? throw new System.IO.FileNotFoundException(null, a.Location))
            .ToList();

        if (AppDomain.CurrentDomain.GetAssemblies().All(a => a.GetName().Name != "System.Runtime"))
        {
            references.Add(MetadataReferenceCache.Shared.Get(
                System.IO.Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "System.Runtime.dll")));
        }

        return CSharpCompilation.Create("AumlCodegenProbe",
            syntaxTrees: null,
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static CSharpGeneratorDriver Driver(string auml)
    {
        var optionsProvider = new DictOptionsProvider(new Dictionary<string, string>
        {
            ["build_property.RootNamespace"] = "Test.App",
            ["build_property.projectdir"] = Root,
        });

        return CSharpGeneratorDriver.Create(
            generators: [new AumlCodeBehindGenerator().AsSourceGenerator()],
            additionalTexts: [new InMemoryAdditionalText(PathOf("MainWindow.auml"), auml)],
            parseOptions: null,
            optionsProvider: optionsProvider);
    }
}
