using System;
using System.IO;
using System.Threading;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Input;
using NUnit.Framework;

namespace Adamantium.UITests;

/// <summary>What answers later - a picture read again, a lookup made by a background build - answers the UI instance that
/// asked, on its loop; what is read from several threads at once holds.</summary>
[TestFixture]
public class AsyncAnswersTests
{
    private static string Texture(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Adamantium.UI.Sandbox.Content", "Textures", name);
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(name);
    }

    [Test]
    public void APictureReadAgain_IsTakenOnTheLoopThatAskedForIt()
    {
        var first = new Uri(Texture("photo-layers.jp2"));
        var second = new Uri(Texture("color-wide.jpg"));
        var loopThread = 0;
        int? reloadedOn = null;
        Exception failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                loopThread = Environment.CurrentManagedThreadId;
                var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
                var dispatcher = context.Dispatcher;
                dispatcher.Claim();
                SynchronizationContext.SetSynchronizationContext(context.SynchronizationContext);
                var bitmap = new BitmapImage(first);
                bitmap.LoadTask.Wait(TimeSpan.FromSeconds(30));

                bitmap.Reloaded += (_, _) => reloadedOn = Environment.CurrentManagedThreadId;
                bitmap.UriSource = second;
                for (var turn = 0; turn < 3000 && !bitmap.LoadTask.IsCompleted; turn++)
                {
                    dispatcher.Drain();
                    Thread.Sleep(1);
                }
            }
            catch (Exception caught)
            {
                failure = caught;
            }
        });
        thread.Start();
        Assert.That(thread.Join(TimeSpan.FromMinutes(1)), Is.True, "the dispatcher hung");

        Assert.Multiple(() =>
        {
            Assert.That(failure, Is.Null, failure?.ToString());
            Assert.That(reloadedOn, Is.EqualTo(loopThread), "taken on the dispatcher that asked for it");
        });
    }

    [Test]
    public void AnInstancesResources_HoldWhileItsLoopChangesThem_AndABuildReadsThem()
    {
        var provider = new ResourceProvider();
        var owner = new Adamantium.UI.Controls.Decorators.Border();
        var lasting = new ResourceDictionary { ["Lasting"] = 1 };
        provider.AddSource(owner, lasting);
        Exception failure = null;
        using var stop = new CancellationTokenSource();

        var changing = new Thread(() =>
        {
            try
            {
                for (var i = 0; i < 20000 && failure == null; i++)
                {
                    var element = new Adamantium.UI.Controls.Decorators.Border();
                    var dictionary = new ResourceDictionary { ["Key" + (i % 50)] = i };
                    provider.AddSource(element, dictionary);
                    provider.RemoveOwner(element);
                }
            }
            catch (Exception caught)
            {
                failure = caught;
            }
            finally
            {
                stop.Cancel();
            }
        });
        var reading = new Thread(() =>
        {
            try
            {
                var styles = new System.Collections.Generic.List<Style>();
                while (!stop.IsCancellationRequested && failure == null)
                {
                    provider.FindResource("Lasting");
                    provider.FindResource("Key7");
                    styles.Clear();
                    provider.CollectStyles(styles);
                }
            }
            catch (Exception caught)
            {
                failure = caught;
            }
        });
        changing.Start();
        reading.Start();
        Assert.That(changing.Join(TimeSpan.FromMinutes(1)) && reading.Join(TimeSpan.FromMinutes(1)), Is.True, "a thread hung");

        Assert.Multiple(() =>
        {
            Assert.That(failure, Is.Null, failure?.ToString());
            Assert.That(provider.FindResource("Lasting"), Is.EqualTo(1));
        });
    }
}
