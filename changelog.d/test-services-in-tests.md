### Removed

- `IUIContext.Provides`, added for a test harness that registered no drag ghost. A context's root takes its ghost
  and its snapshots from the services as before; a harness that drags registers its own, as the application does.
