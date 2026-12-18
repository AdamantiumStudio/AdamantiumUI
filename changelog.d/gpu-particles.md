### Added

- `AdamantiumPropertyGroup` (`Adamantium.UI.Core`): registers a class's properties that share an owner, options and
  change callback by `RegisterProperty(name, type, default)`, instead of a private helper written in each class.
- `ParticleView`: particles drawn by the card, emitted over the view's box as a stream (`Rate`) or a `Burst` at once,
  flying past its edges. What they do and look like are its properties, in DIPs and seconds; it takes frames only
  while particles may be living (`IsQuiet` says when none can be). `Look="Flame"` draws them as flame tongues.
- `EmitParticlesAction`: a trigger action that bursts the particle view it names, such as sparks round a button laid
  over it, on the button's `ButtonBase.Click`.

- Sandbox: a Particles tab, with sparks and stars round buttons on their click and a fire at a rate chosen.

### Changed

- A trigger declared on an element finds its `TargetName` among the names its markup declares, as
  `{Binding ElementName}` does, after the parts of its template and the keyed resources: a button's trigger reaches its
  sibling.
