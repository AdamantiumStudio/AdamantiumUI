### Changed

- Each UI instance's loop has its own animations and compositor: `DispatcherLoop.Animations` and
  `DispatcherLoop.Compositor` replace the static `AnimationManager` and `Compositor`. An animation plays in the instance
  of its target's element; a target no element holds (a shared brush) plays in its trigger host's, or in that of an
  element painting with it, and waits until something takes it.
- Tickers are added through the element they belong to: `IDispatcherComponent.AddTicker` and `AddEndlessTicker`. An
  element in no instance's tree starts its ticker once it joins one. `EasedValue`, `TimedEase`, `FlingValue` and
  `PanInertia` take the element they move for.
- The noise and fractal flow clocks are each instance's own (`PhaseClock`). An element painting with a flowing brush,
  or glowing with a living aura, holds its instance's clock; a fill drawn from code flows with a `FlowClock` its element
  holds and gives the brush as its `Clock`. The render cache draws at its instance's phase.
- Command requeries are each loop's own: `CommandManager.InvalidateRequerySuggested` takes the element whose instance
  asks again, and the filtered ask is `InvalidateRequerySuggestedIfTargeted`; `RequeryNow` takes the element too. A
  command source answers on its own loop.
