### Fixed

- A row whose item is shown through a template - a key said in words by `{Localize …, Key={Binding}}`, an enum's value
  in the application's words - is called for automation by the text the template shows ("Uniform to fill"), not by the
  item itself ("UniformToFill"). Scenarios and screen readers find and read a row by what is on the screen. Text with no
  template is called by the text, as before.
