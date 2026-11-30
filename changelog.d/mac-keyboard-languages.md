### Fixed

- The user's languages on macOS (`PlatformSettings.UserLanguages`) add the languages of the keyboard layouts they switch
  between to those of Language & Region: the ABC layout's English was missing where the system spoke only another
  language, so the on-screen keyboard offered no English. The list follows the layouts as they change.
