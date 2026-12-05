### Fixed

- The markup tests' `AumlCodegenHarness.Compile` returned only the C# compile errors, never the markup generator's: a
  test asserting that markup builds without errors passed whatever the generator reported. It returns both now; the
  two tests whose markup was wrong (two children in a window, `StackPanel.Resources` for `ResourceContext.Resources`)
  are corrected.
