using Adamantium.UI.Core.Resources;

namespace Adamantium.UI.Core.Templates;

public abstract class UiTemplate
{
    internal AumlTemplateContainer Container { get; set; }
    
    public UIComponentFactory Content { get; set; }
    
    public TriggerCollection Triggers { get; set; }

    /// <summary>Whether the global styles - the application's, the scene's - may style what it builds. False: what a
    /// template builds is its own, styled by the theme and the scopes within it; true, and every global style matching one
    /// of its elements - by type or by class - styles it, as the same element written outside a template.</summary>
    public bool CanOverride { get; set; }

    public abstract TemplateResult Build(IUIComponent templatedParent);
}