using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Adamantium.UI.Controls.Decorators;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Templates;
using Adamantium.UI.Core.TypeParsers;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What the UI keeps of a type that can be unloaded - a game's code, a plugin: nothing past its use. Each case
/// held such a type for the life of the application, and with it every type of its code.</summary>
[TestFixture]
public class CollectibleTypeTests
{
    // A template set remembers the template it picked by the item's type.
    [Test]
    public void ATemplateSet_DoesNotKeepATypeThatCanBeUnloaded()
    {
        var templates = new DataTemplateSet();
        templates.Templates.Add(new DataTemplate(() => new TemplateResult { RootComponent = new Border() }));

        var type = PickFor(templates);

        Assert.That(Collected(type), Is.True);
    }

    // The index style selectors name types by takes every assembly loaded.
    [Test]
    public void TheSelectorIndex_DoesNotKeepAnAssemblyThatCanBeUnloaded()
    {
        var assembly = IndexedAssembly();

        Assert.That(Collected(assembly), Is.True);
    }

    // The property system remembers by type what each type registers, inherits and starts from.
    [Test]
    public void ThePropertySystem_DoesNotKeepAControlThatCanBeUnloaded()
    {
        var type = ControlOfItsOwnProperty();

        Assert.That(Collected(type), Is.True);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ControlOfItsOwnProperty()
    {
        var type = CollectibleType(typeof(Border));
        var speed = AdamantiumProperty.Register("Speed", typeof(double), type, new PropertyMetadata(2d));
        UIComponent.OpacityProperty.OverrideMetadata(type, new PropertyMetadata(0.5));
        var control = (Border)Activator.CreateInstance(type);
        new StackPanel().Children.Add(control);
        control.Width = 10;
        control.SetValue("Speed", 3d);

        Assert.Multiple(() =>
        {
            Assert.That(control.GetValue(speed), Is.EqualTo(3d));
            Assert.That(control.GetValue(UIComponent.OpacityProperty), Is.EqualTo(0.5), "its own default");
            Assert.That(new Border().GetValue(UIComponent.OpacityProperty), Is.EqualTo(1d), "the base's stays");
            Assert.That(AdamantiumPropertyMap.FindRegistered(type, "Speed"), Is.SameAs(speed));
        });
        return new WeakReference(type);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference PickFor(DataTemplateSet templates)
    {
        var type = CollectibleType();
        var picked = templates.SelectTemplate(Activator.CreateInstance(type), null);
        Assert.That(picked, Is.Not.Null);
        return new WeakReference(type);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference IndexedAssembly()
    {
        var type = CollectibleType();
        SelectorParser.IndexLoadedAssemblies();
        return new WeakReference(type.Assembly);
    }

    private static Type CollectibleType() => CollectibleType(typeof(object));

    private static Type CollectibleType(Type parent)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Collectible" + Guid.NewGuid().ToString("N")),
            AssemblyBuilderAccess.RunAndCollect);
        var module = assembly.DefineDynamicModule("Collectible");
        var type = module.DefineType("Collectible.Thing", TypeAttributes.Public, parent);
        type.DefineDefaultConstructor(MethodAttributes.Public);
        return type.CreateType();
    }

    private static bool Collected(WeakReference reference)
    {
        for (var attempt = 0; attempt < 10 && reference.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        return !reference.IsAlive;
    }
}
