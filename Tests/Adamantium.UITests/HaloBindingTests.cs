using System;
using System.ComponentModel;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Rendering;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What an aura or a shadow is bound to is read where the element wearing it stands.</summary>
[TestFixture]
public class HaloBindingTests
{
    private sealed class Lamp : INotifyPropertyChanged
    {
        private double _reach;

        public event PropertyChangedEventHandler PropertyChanged;

        public bool IsWatched => PropertyChanged != null;

        public double Reach
        {
            get => _reach;
            set
            {
                _reach = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Reach)));
            }
        }
    }

    private static Aura BoundAura()
    {
        var aura = new Aura();
        BindingEngine.SetBinding(aura, Aura.RadiusProperty, new Binding { Path = new PropertyPath("Reach") });
        return aura;
    }

    private static Shadow BoundShadow()
    {
        var shadow = new Shadow();
        BindingEngine.SetBinding(shadow, Shadow.BlurRadiusProperty, new Binding { Path = new PropertyPath("Reach") });
        return shadow;
    }

    // In the order markup uses: the element gets its glow, then joins its parent, and the data comes last.
    [Test]
    public void AnAuraAndAShadow_FollowTheDataOfTheirElement()
    {
        var panel = new StackPanel();
        _ = new VisualRoot(panel, 200, 200);
        var aura = BoundAura();
        var shadow = BoundShadow();
        panel.Children.Add(new Border { Aura = aura, Shadow = shadow });

        var lamp = new Lamp { Reach = 20 };
        panel.DataContext = lamp;
        var first = (aura.Radius, shadow.BlurRadius);
        lamp.Reach = 30;
        TreeLoop.Flush(panel);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo((20.0, 20.0)), "the data came");
            Assert.That((aura.Radius, shadow.BlurRadius), Is.EqualTo((30.0, 30.0)), "and changed");
        });
    }

    [Test]
    public void AnAura_FindsAnElementByItsName()
    {
        var panel = new StackPanel();
        _ = new VisualRoot(panel, 200, 200);
        panel.Children.Add(new Border { Name = "Lamp", Width = 24 });
        var aura = new Aura();
        BindingEngine.SetBinding(aura, Aura.RadiusProperty,
            new Binding { ElementName = "Lamp", Path = new PropertyPath("Width") });

        panel.Children.Add(new Border { Aura = aura });

        Assert.That(aura.Radius, Is.EqualTo(24));
    }

    [Test]
    public void AnAuraTakenOff_WatchesTheDataNoMore()
    {
        var lamp = new Lamp { Reach = 20 };
        var border = new Border { DataContext = lamp };
        _ = new VisualRoot(border, 200, 200);
        var aura = BoundAura();
        border.Aura = aura;
        Assert.That(aura.Radius, Is.EqualTo(20));

        border.Aura = null;

        Assert.Multiple(() =>
        {
            Assert.That(lamp.IsWatched, Is.False);
            Assert.That(aura.InheritanceParent, Is.Null);
        });
    }

    [Test]
    public void AnAuraTakenOff_ReadsTheDataOfTheNextElementWearingIt()
    {
        var first = new Border { DataContext = new Lamp { Reach = 20 } };
        var second = new Border { DataContext = new Lamp { Reach = 40 } };
        _ = new VisualRoot(first, 200, 200);
        _ = new VisualRoot(second, 200, 200);
        var aura = BoundAura();
        first.Aura = aura;
        first.Aura = null;

        second.Aura = aura;

        Assert.That(aura.Radius, Is.EqualTo(40));
    }
}
