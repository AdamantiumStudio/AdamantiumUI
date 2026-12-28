using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Navigation;
using NUnit.Framework;

namespace Adamantium.UITests.ViewsOfOneName.Cargo
{
    public sealed class ManifestView : Border { }

    public sealed class ManifestViewModel { }
}

namespace Adamantium.UITests.ViewsOfOneName.Crew.Views
{
    public sealed class ManifestView : Border { }
}

namespace Adamantium.UITests.ViewsOfOneName.Crew.ViewModels
{
    public sealed class ManifestViewModel { }
}

namespace Adamantium.UITests
{
    [TestFixture]
    public class ViewsOfOneNameTests
    {
        [Test]
        public void EachViewModelGetsTheViewBesideIt()
        {
            var locator = new ViewLocator();

            Assert.That(locator.ResolveViewType(typeof(ViewsOfOneName.Cargo.ManifestViewModel)),
                Is.EqualTo(typeof(ViewsOfOneName.Cargo.ManifestView)));
            Assert.That(locator.ResolveViewType(typeof(ViewsOfOneName.Crew.ViewModels.ManifestViewModel)),
                Is.EqualTo(typeof(ViewsOfOneName.Crew.Views.ManifestView)));
        }
    }
}
