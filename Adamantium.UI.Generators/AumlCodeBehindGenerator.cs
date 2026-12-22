using System.Collections.Generic;
using Adamantium.UI.Markup;
using Microsoft.CodeAnalysis;
using System.Linq;
using Adamantium.UI.Markup.AST;
using Adamantium.UI.Markup.CodeGeneration;
using Adamantium.Localization;
using Adamantium.UI.Generators.Roslyn;
using Adamantium.UI.Markup.Parsers;
using Adamantium.UI.Markup.Localization;

namespace Adamantium.UI.Generators
{
    [Generator]
    public class AumlCodeBehindGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            // Two strings, not the provider: the provider is a fresh object per run and would invalidate everything.
            var buildProperties = context.AnalyzerConfigOptionsProvider.Select((options, _) =>
            {
                options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var rootNamespace);
                options.GlobalOptions.TryGetValue("build_property.projectdir", out var projectDir);
                options.GlobalOptions.TryGetValue("build_property.NeutralLanguage", out var neutralLanguage);
                options.GlobalOptions.TryGetValue("build_property.AdamantiumRequireAutomationId", out var requireAutomationId);
                options.GlobalOptions.TryGetValue("build_property." + CheckFileProperty, out var checkFile);
                options.GlobalOptions.TryGetValue("build_property." + HotReloadProperty, out var hotReload);
                options.GlobalOptions.TryGetValue("build_property.TargetFramework", out var targetFramework);
                return (RootNamespace: rootNamespace, ProjectDir: projectDir, NeutralLanguage: neutralLanguage,
                    RequireAutomationId: string.Equals(requireAutomationId, "true", System.StringComparison.OrdinalIgnoreCase),
                    CheckFile: string.IsNullOrEmpty(checkFile) ? null : checkFile,
                    HotReload: string.Equals(hotReload, "true", System.StringComparison.OrdinalIgnoreCase),
                    ForBrowser: targetFramework != null && targetFramework.Contains("-browser"));
            });

            // Parsing is its own PER-FILE step, so Roslyn caches each document: it used to sit inside the output below,
            // which carries the Compilation, and every code edit reparsed all 2 MB of markup.
            var parsedFiles = context.AdditionalTextsProvider
                .Where(file => file.Path.EndsWith(".auml"))
                .Select((text, cancellationToken) => (
                    Path: text.Path,
                    Content: text.GetText(cancellationToken).ToString()))
                .Combine(buildProperties)
                .Select((pair, _) => ParseDocument(pair.Left.Path, pair.Left.Content, pair.Right.RootNamespace, pair.Right.ProjectDir))
                .WithTrackingName(ParseStepName)
                .Collect();

            // The project's own tables are not compiled yet when a view is: their strings come from the language files.
            var languageFiles = context.AdditionalTextsProvider
                .Where(file => file.Path.EndsWith(LanguageFileParser.Extension, System.StringComparison.OrdinalIgnoreCase))
                .Select((file, cancellationToken) => (file.Path, Content: file.GetText(cancellationToken)?.ToString() ?? string.Empty))
                .Combine(buildProperties)
                .Select((pair, _) => LanguageFileParser.Parse(pair.Left.Path, pair.Left.Content, pair.Right.ProjectDir))
                .Collect();

            var sourceProvider = parsedFiles.Combine(context.CompilationProvider).Combine(buildProperties).Combine(languageFiles);

            context.RegisterSourceOutput(sourceProvider, (spc, source) =>
            {
                var (((parsed, compilation), properties), languages) = source;

                var resourceDictionaries = new List<ResourceDictionaryInfo>();
                var blueprints = new List<(string File, string ClassName, EarlyBlueprintValues Early)>();
                // The files whose root is each kind of markup singleton: one of a kind to an assembly.
                var singletons = new Dictionary<string, List<string>>();

                if (string.IsNullOrEmpty(properties.RootNamespace))
                {
                    spc.ReportDiagnostic(Diagnostic.Create("AUI001", "Build", MarkupMessages.NoRootNamespaceOption(), DiagnosticSeverity.Error, DiagnosticSeverity.Error, true, 0));
                    return;
                }

                var typeResolver = new RoslynTypeResolver(compilation);
                var transformer = new DefaultAumlTransformer
                {
                    LanguageTables = LanguageTableShapes.Of(languages, properties.RootNamespace, properties.NeutralLanguage),
                };
                var codeGenerator = new AumlSourceGenerator
                {
                    HotReload = properties.HotReload, ForBrowser = properties.ForBrowser
                };

                var metadata = new List<AumlDocument>();

                // Report what parsing found, and work on a COPY: the parsed document belongs to the cache.
                foreach (var file in parsed)
                {
                    var diagnostics = new RoslynDiagnosticSink(spc, file.Path);
                    var judged = IsChecked(file.Path, properties.CheckFile);

                    if (file.Document.HasErrors && !judged)
                    {
                        continue;
                    }

                    if (file.Document.HasErrors)
                    {
                        if (file.Document.Errors.Count > 0)
                        {
                            foreach (var error in file.Document.Errors)
                            {
                                diagnostics.ReportError(System.IO.Path.GetFileNameWithoutExtension(file.Path), error.Message, error.At);
                            }
                        }
                        else
                        {
                            foreach (var message in file.Document.Logger.Messages)
                            {
                                diagnostics.ReportLogMessage(file.Path, message);
                            }
                        }

                        continue;
                    }

                    var aumlDoc = file.Document.Clone();
                    var relativePath = aumlDoc.RelativeFilePath;

                    foreach (var finding in judged ? QuickAccessMenuCheck.Run(aumlDoc) : [])
                    {
                        spc.ReportDiagnostic(Diagnostic.Create("AUI010", "Ribbon",
                            MarkupMessages.QuickAccessMenuControls(relativePath, finding.Line, finding.Position, finding.Command),
                            DiagnosticSeverity.Warning, DiagnosticSeverity.Warning, true, 1));
                    }

                    metadata.Add(aumlDoc);
                }

                // Pre-register every control document (Window/View/Page) as a generated type BEFORE any body
                // is transformed, so cross-document references (e.g. <local:ControlsView/>) resolve regardless of file
                // processing order, including a view embedded inside another view. The language tables likewise.
                transformer.PreRegisterLanguageTables(typeResolver, properties.RootNamespace);
                foreach (var aumlDoc in metadata)
                {
                    try
                    {
                        transformer.PreRegisterDocument(aumlDoc, typeResolver);
                    }
                    catch
                    {
                        // A malformed document surfaces its real error during the transform below; pre-registration
                        // is best-effort and must never abort the whole generation.
                    }
                }

                // Metadata transform and code generation based on sorted metadata
                var sortedMetadata = metadata.OrderBy(meta => GetGenerationPriority(meta.Root));

                foreach (var aumlDoc in sortedMetadata)
                {
                    if (!IsChecked(aumlDoc.SourceFilePath, properties.CheckFile))
                    {
                        continue;
                    }

                    var diagnostics = new RoslynDiagnosticSink(spc, aumlDoc.SourceFilePath);

                    try
                    {
                        var aumlMetadataContainer = transformer.Transform(aumlDoc, typeResolver, diagnostics);
                        if (diagnostics.HasErrors)
                        {
                            // Still the project's blueprint: its entry point is written, so the build reports the
                            // mistake in it and not also "no Main".
                            if (aumlMetadataContainer?.RootEntityType == EntityType.ApplicationBlueprint)
                            {
                                blueprints.Add((aumlDoc.RelativeFilePath, null, new EarlyBlueprintValues()));
                            }

                            continue;
                        }

                        // A fragment root (no Window/View/Page/Theme/StyleSet/ResourceDictionary) has no class to emit.
                        // The transformer still walks and judges it - the runtime loader previews exactly such markup -
                        // so the decision NOT to generate is stated here, where generation is decided.
                        if (aumlMetadataContainer.RootEntityType == EntityType.Unknown)
                        {
                            continue;
                        }

                        codeGenerator.GenerateSourceCode(aumlMetadataContainer, new RoslynOutputSink(spc), diagnostics);

                        if (properties.RequireAutomationId)
                        {
                            foreach (var finding in AutomationIdCheck.Run(aumlDoc, compilation))
                            {
                                spc.ReportDiagnostic(Diagnostic.Create("AUI011", "Automation",
                                    MarkupMessages.NoAutomationId(aumlDoc.RelativeFilePath, finding.Line, finding.Position, finding.Type),
                                    DiagnosticSeverity.Warning, DiagnosticSeverity.Warning, true, 1));
                            }
                        }

                        if (aumlMetadataContainer.RootEntityType == EntityType.ResourceDictionary)
                        {
                            var info = new ResourceDictionaryInfo(
                                $"/{aumlDoc.RelativeFilePath}",
                                $"{aumlMetadataContainer.FullClassName}");
                            resourceDictionaries.Add(info);
                        }

                        if (aumlMetadataContainer.RootEntityType == EntityType.ApplicationBlueprint)
                        {
                            blueprints.Add((aumlDoc.RelativeFilePath, aumlMetadataContainer.FullClassName,
                                ApplicationEntryPoint.EarlyValuesOf(aumlMetadataContainer)));
                        }

                        if (aumlMetadataContainer.RootEntityType == EntityType.MarkupSingleton
                            && aumlMetadataContainer.RootNode is AumlAstObjectNode singletonRoot)
                        {
                            var kind = singletonRoot.TypeReference.GetFullTypeName();
                            if (!singletons.TryGetValue(kind, out var files))
                            {
                                files = [];
                                singletons.Add(kind, files);
                            }

                            files.Add(aumlDoc.RelativeFilePath);
                        }
                    }
                    catch (System.Exception ex)
                    {
                        // Don't let one bad document silently abort generation (CS8785); surface where it broke.
                        var flat = ex.ToString().Replace("\r", "").Replace("\n", " | ");
                        spc.ReportDiagnostic(Diagnostic.Create("AUI900", "Build", MarkupMessages.GenerationFailed(aumlDoc.RelativeFilePath, flat), DiagnosticSeverity.Error, DiagnosticSeverity.Error, true, 0));
                    }
                }

                if (properties.CheckFile != null)
                {
                    return;
                }

                foreach (var singleton in singletons)
                {
                    if (singleton.Value.Count > 1)
                    {
                        spc.ReportDiagnostic(Diagnostic.Create("AUI012", "Build",
                            MarkupMessages.MarkupSingletonTwice(singleton.Key, string.Join(", ", singleton.Value)),
                            DiagnosticSeverity.Error, DiagnosticSeverity.Error, true, 0));
                    }
                }

                if (resourceDictionaries.Any())
                {
                    codeGenerator.GenerateResourceMap(new RoslynOutputSink(spc), resourceDictionaries);
                    codeGenerator.GenerateAssemblyAttribute(new RoslynOutputSink(spc));
                }

                ApplicationEntryPoint.Emit(spc, compilation, blueprints, codeGenerator, properties.RootNamespace);
            });
        }
        
        /// <summary>The build property naming the one markup file to judge - an editor's open file: every file is read so
        /// it can refer to the others, only that one is transformed and generated, and nothing the project as a whole
        /// would get - the resource map, the entry point - is made.</summary>
        public const string CheckFileProperty = "AdamantiumCheckFile";

        /// <summary>The build property that has every view, window and control report itself to the markup hot reload:
        /// true in a debug build unless the project says otherwise.</summary>
        public const string HotReloadProperty = "AdamantiumAumlHotReload";

        private static bool IsChecked(string path, string checkFile) =>
            checkFile == null || string.Equals(path, checkFile, System.StringComparison.OrdinalIgnoreCase);

        /// <summary>What the parse step is tracked under, so a test can see whether it came from cache - which a
        /// build cannot show, every csc run building a fresh driver.</summary>
        internal const string ParseStepName = "AumlParse";

        // Text and two strings, nothing else: anything needing the compilation belongs in the output step, or this
        // stops being cacheable.
        private static ParsedAumlFile ParseDocument(string path, string content, string rootNamespace, string projectDir)
        {
            AumlDocument document;
            try
            {
                document = AumlParser.Parse(content);
            }
            catch (System.Xml.XmlException e)
            {
                var logger = new Adamantium.Core.Shared.Logger();
                logger.Error(e.Message);
                document = new AumlDocument
                {
                    Logger = logger,
                    HasErrors = true,
                    Errors = [new AumlParseError(XmlProblem.MessageOf(e), new LineInfo(e.LineNumber, e.LinePosition))]
                };
            }

            var relativePath = path.Replace(projectDir ?? string.Empty, string.Empty).Replace("\\", "/");
            if (relativePath.StartsWith("/"))
            {
                relativePath = relativePath.Substring(1);
            }

            document.RelativeFilePath = relativePath;
            document.SourceFilePath = path;
            document.SourceHash = MarkupHash.Of(content);
            document.RootNamespace = rootNamespace;

            return new ParsedAumlFile(path, document);
        }

        private readonly struct ParsedAumlFile(string path, AumlDocument document)
        {
            public string Path { get; } = path;

            public AumlDocument Document { get; } = document;
        }

        private int GetGenerationPriority(AumlAstObjectNode rootNode)
        {
            return rootNode.TypeReference.Name switch
            {
                "ResourceDictionary" => 0,
                "StyleSet" => 1,
                // Before the theme that names them: a theme lists its variants as elements, so their classes have to
                // exist by the time it is generated.
                "ThemeVariantDefinition" => 2,
                "Theme" => 3,
                _ => 99
            };
        }
    }
}