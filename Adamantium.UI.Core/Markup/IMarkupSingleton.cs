namespace Adamantium.UI.Core.Markup;

/// <summary>A kind of object an assembly writes in markup once: the markup generator makes a file with it at the root a
/// class filled from the markup as it is made, names that class to the assembly (<see cref="MarkupSingletonAttribute"/>),
/// and refuses a second file whose root is the same kind. Files of different such kinds stand side by side.</summary>
public interface IMarkupSingleton
{
}
