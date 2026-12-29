### Changed

- The rendering holds every buffer and texture as `IBuffer` and `ITexture`; it needs an engine whose interfaces have
  `DeviceMemoryBytes` and `GetLevelTexture`.
