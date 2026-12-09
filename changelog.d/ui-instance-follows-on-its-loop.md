### Changed

- A change of the application's language reaches each UI instance on its own loop: its bindings write in the new
  language, then its trees read it. Every tree of the instance follows it, listed by the application as a window or
  not. A binding of an element in no instance follows the language in the one the element joins, and writes again
  there if the language changed meanwhile.
- A change of the OS appearance reaches each instance on its own loop: its theme manager, if it follows the system,
  switches the variant there, and the elements of that instance asking for `ThemeContext.Variant` System are restyled
  there. An element that asked before it was in an instance follows the OS in the one it joins.
- `ThemeManager.SetTheme` and `SetVariant` asked from another thread run on the loop of the manager's instance.
- `Brush.SweepEveryBrush(loop)` sweeps, from the brushes an instance paints with, that instance's elements no longer in
  a tree; another instance's are left to it. `Brush.SweepGeneration` is gone.
- The named brushes of `Brushes` are frozen: every instance shares them, so none can repaint them, and they keep no
  owners.
