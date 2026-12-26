### Added

- `IRemoteUniverse.HoldsBackInput`: while true, the input the panel gives the host - the pointer, buttons, wheel, keys,
  text and focus - is stored, in order, and sent once it is false again; `PointerSent` is raised as it is sent. For one
  that asks the host something by another way - the editor, through the debugger at a stop - and wants what the user
  did after it to reach the host after it too. Input sent while some is still unsent goes behind it,
  so one send that fails does not let later input overtake the rest.
