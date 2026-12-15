using Adamantium.Core.DependencyInjection;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>A drag's ghost window comes from the context's services, and a context whose services have none drags
/// without one instead of failing.</summary>
[TestFixture]
public class DragGhostServiceTests
{
    [Test]
    public void ServicesWithoutAGhost_GiveTheRootNoGhost()
    {
        IDependencyContainer services = new AdamantiumDependencyContainer();
        IRootVisualComponent root = new MovableTestWindowRoot
        {
            UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession(), services)
        };

        Assert.That(root.UIContext.Provides(typeof(IDragGhost)), Is.False);
        Assert.That(root.DragGhost, Is.Null);
    }

    [Test]
    public void ServicesWithAGhost_GiveTheRootIt()
    {
        IDependencyContainer services = new AdamantiumDependencyContainer();
        var ghost = new NoGhost();
        services.RegisterInstance<IDragGhost>(ghost);
        IRootVisualComponent root = new MovableTestWindowRoot
        {
            UIContext = IUIContext.Create(new UIDispatcher(), null, null, new DragSession(), services)
        };

        Assert.That(root.DragGhost, Is.SameAs(ghost));
    }
}
