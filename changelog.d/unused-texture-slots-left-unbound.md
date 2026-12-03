### Fixed

- Drawing a stroke or a picture no longer logs "`StrokeEffect.SourceTexture` / `SourceTextureArray` / `SourceSampler` /
  `BrushEffect.SourceTextureArray` is not bound to a live resource". The texture parameters a pass does not read are
  left empty on purpose (`GraphicsResource.UnboundResource`): a one-colour, gradient or pattern stroke reads no picture,
  and a picture reads only one of the two texture parameters.
