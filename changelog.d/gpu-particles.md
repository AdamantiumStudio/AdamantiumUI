### Added

- `AdamantiumProperty.Register(name, type, owner, defaultValue, options, callback)`: a property registered with its
  default, metadata options and change callback, without building its `PropertyMetadata` by hand.
- `ParticleView`: particles drawn by the card, emitted over the view's box as a stream (`Rate`) or a `Burst` at once,
  flying past its edges. What they do and look like are its properties, in DIPs and seconds; it takes frames only
  while particles may be living (`IsQuiet` says when none can be). `Look="Flame"` draws them as flame tongues.
- `EmitParticlesAction`: a trigger action that bursts the particle view it names, such as sparks round a button laid
  over it, on the button's `ButtonBase.Click`.

- Sandbox: a Particles tab: presets of fire, sparks, stars, confetti, fireworks, snow, smoke, a fountain, magic and
  sand on one live plate with every setting at hand, and sparks, stars and confetti round buttons on their click.
- `ParticleView.SizeSpread`, and the `Paper` and `Streak` looks the engine draws.

### Changed

- A trigger declared on an element finds its `TargetName` among the names its markup declares, as
  `{Binding ElementName}` does, after the parts of its template and the keyed resources: a button's trigger reaches its
  sibling.
