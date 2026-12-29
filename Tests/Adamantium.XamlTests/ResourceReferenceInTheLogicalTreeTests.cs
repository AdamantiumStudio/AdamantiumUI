using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Controls;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Extensions;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>A resource reference on a component that stands in the logical tree alone - a property grid's line - is
/// looked up when it joins that tree, among the resources of the view it stands in.</summary>
[TestFixture]
public class ResourceReferenceInTheLogicalTreeTests
{
    [Test]
    public void AReferenceOnAPropertyLine_IsResolvedFromTheViewsResources()
    {
        var current = typeof(UIAppContext).GetProperty(nameof(UIAppContext.Current));
        var saved = current.GetValue(null);
        try
        {
            var app = new FakeApp(new AdamantiumDependencyContainer()) { ResourceManager = new ResourceManager() };
            current.SetValue(null, app);
            var named = new DataTemplate(() => new TemplateResult { RootComponent = new Border() });
            var view = new Border();
            var resources = new ResourceDictionary();
            resources.Add("Named", named);
            app.ResourceManager.AddSource(view, resources, ResourceScope.Local);

            var line = new SelectorDefinition { Header = "Kind" };
            ResourceResolver.SetDeferred(line, nameof(SelectorDefinition.ItemTemplate), "Named");
            var before = line.ItemTemplate;
            var section = new PropertySection { Header = "General", IsExpanded = true };
            section.Properties.Add(line);
            view.Child = section;
            var window = new Window { Width = 100, Height = 100, Content = view };
            TreeLoop.Of(window);
            WindowExtension.UpdateTree(window);

            Assert.Multiple(() =>
            {
                Assert.That(before, Is.Null, "the view's resource is not the application's: not found before it joins");
                Assert.That(line.ItemTemplate, Is.SameAs(named));
            });
        }
        finally
        {
            current.SetValue(null, saved);
        }
    }
}
