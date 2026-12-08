### Changed

- Each UI instance has its own render marks: `DispatcherLoop.RenderMarks` holds the scope its elements mark into until
  a stage claims them (`Default`), the scopes its windows and stages record from, and its frame. The process-wide
  `RenderDirtyRouter.Default`, its list of scopes and `RenderDirty.Clear`/`AnyHasWork`/`ForceStructuralUntilSettled`
  are gone: an instance's frame clears, wakes and forces only its own scopes.
- A scope joins an instance when a root of it claims the scope (`ClaimRenderScope`); window, popup and adorner stages
  register theirs with their window's instance. `RenderDirtyScope.Retire` replaces `RenderDirtyRouter.Forget`.
- A scope keeps a late paint mark by its instance's frame (`RenderMarks.Frame`, moved on by `EndFrame`), not by
  `Compositor.Frame`.
- An element in no instance's tree marks nothing: nothing draws it, and joining a tree marks it whole.
- A theme swap and a DPI change force full walks in the instances of the windows they reach;
  `VisualTreeNotifications.StateSwapStarted` names the element whose tree swaps.
- `RenderDirtyScope.NotifyLayoutQuiescent` is `NotifyLayoutSettled`.
