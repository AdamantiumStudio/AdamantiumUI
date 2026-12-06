### Fixed

- Rider showed each `AdamantiumEngineReference`, `AdamantiumVulkanReference` and `QuantumBindingUtilsReference` of a
  project as a missing file in its tree: they name an assembly, not a file, and are hidden now. The project and package
  references made from them are shown as before.
