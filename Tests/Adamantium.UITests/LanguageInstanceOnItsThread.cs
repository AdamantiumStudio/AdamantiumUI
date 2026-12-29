using System;
using System.Threading;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Input;

namespace Adamantium.UITests;

/// <summary>A UI instance on a thread of its own: a text written in the language's culture, and the thread it was written
/// on.</summary>
internal sealed class LanguageInstanceOnItsThread
{
    private readonly ManualResetEventSlim _ready = new();
    private volatile bool _changed;

    public int Thread { get; private set; }
    public int WrittenOn { get; private set; }
    public string Text { get; private set; }
    public Exception Failure { get; private set; }

    public void Run(ManualResetEventSlim languageChanged)
    {
        try
        {
            Thread = Environment.CurrentManagedThreadId;
            var context = IUIContext.Create(new UIDispatcher(), null, null, new DragSession());
            context.Dispatcher.Claim();
            var root = new Rendering.TestRoot { UIContext = context };
            var text = new TextBlock();
            root.Add(text);
            text.SetBinding(TextBlock.TextProperty,
                new Binding("Value") { Source = new FormattedReading(), StringFormat = "{0:N1}" });
            context.Dispatcher.Drain();
            context.Bindings.Flush();
            text.PropertyChanged += (_, e) =>
            {
                if (e.Property != TextBlock.TextProperty)
                    return;
                WrittenOn = Environment.CurrentManagedThreadId;
                _changed = true;
            };
            _ready.Set();

            languageChanged.Wait(TimeSpan.FromSeconds(30));
            for (var turn = 0; turn < 1000 && !_changed; turn++)
            {
                context.Dispatcher.Drain();
                context.Bindings.Flush();
                System.Threading.Thread.Sleep(1);
            }

            Text = text.Text;
        }
        catch (Exception failure)
        {
            Failure = failure;
            _ready.Set();
        }
    }

    public void WaitReady() => _ready.Wait(TimeSpan.FromSeconds(30));
}
