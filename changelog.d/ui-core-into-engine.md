### Changed

- The UI's base moved to the engine's repository, as it was: `Adamantium.UI.Core`, `Adamantium.UI.Markup`,
  `Adamantium.Navigation` and `Adamantium.UI.EventGenerators` are engine projects and packages now - the base of the
  scene's controls too. Namespaces stay; the UI's projects reference them as `AdamantiumEngineReference`s. The UI's
  package carries the markup and the event generator among its analyzers, from the engine's packages too.
- `AdamantiumEngineReference` roles say what they are: `EffectsCompiler` is `AnalyzerAndLibrary` (an analyzer whose
  assembly the project takes too) and `NetStandardAnalyzer` is `Analyzer` (an assembly a generator loads, as an analyzer
  only). Built from the engine's packages, both hand the package's assembly to the compiler as an analyzer, as the
  projects are from source - in place of each project's own `Analyzer` item for `Core.Shared`.
- CI takes the engine from its branch of the same name when there is one - a change made in both repositories at once -
  else from master.
