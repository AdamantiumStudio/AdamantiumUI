using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Adamantium.Core.Commands;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Controls.Primitives;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Text;

/// <summary>A link inside a <see cref="TextBlock"/>'s inlines, as WPF's: a <see cref="Span"/>, underlined unless it says
/// otherwise, that a click, Enter or Space activates while it has the keyboard. Activated, it raises
/// <see cref="Click"/>, runs its <see cref="Command"/>, and asks to go to its <see cref="NavigateUri"/>: unless a
/// <see cref="RequestNavigate"/> handler takes that on, a web or mail address opens in the system's own handler; any
/// other scheme (a file, a custom protocol) goes nowhere without a handler. While its command cannot run the link is
/// disabled, as a button is.</summary>
public partial class Hyperlink : Span
{
    private CommandSourceListener<Hyperlink> _commandListener;
    private TextBlock _heardBlock;

    public static readonly AdamantiumProperty NavigateUriProperty = AdamantiumProperty.Register(nameof(NavigateUri),
        typeof(Uri), typeof(Hyperlink), new PropertyMetadata(null));

    public static readonly AdamantiumProperty CommandProperty = AdamantiumProperty.Register(nameof(Command),
        typeof(ICommand), typeof(Hyperlink), new PropertyMetadata(null, OnCommandChanged));

    public static readonly AdamantiumProperty CommandParameterProperty = AdamantiumProperty.Register(
        nameof(CommandParameter), typeof(object), typeof(Hyperlink), new PropertyMetadata(null, OnCommandParameterChanged));

    public static readonly AdamantiumProperty IsEnabledProperty = AdamantiumProperty.RegisterReadOnly(nameof(IsEnabled),
        typeof(bool), typeof(Hyperlink), new PropertyMetadata(true, PropertyMetadataOptions.AffectsMeasure));

    static Hyperlink()
    {
        TextDecorationsProperty.OverrideMetadata(typeof(Hyperlink),
            new PropertyMetadata(Adamantium.Graphics.Fonts.TextDecorations.Underline));
    }

    /// <summary>Raised when the link is activated, before its command runs and before it navigates.</summary>
    public event EventHandler Click;

    /// <summary>Raised when the link asks to go to its <see cref="NavigateUri"/>; set
    /// <see cref="HandledEventArgs.Handled"/> to go there yourself instead of the system's handler.</summary>
    public event EventHandler<HyperlinkNavigateEventArgs> RequestNavigate;

    /// <summary>Where the link goes; null goes nowhere.</summary>
    public Uri NavigateUri
    {
        get => GetValue<Uri>(NavigateUriProperty);
        set => SetValue(NavigateUriProperty, value);
    }

    /// <summary>Run when the link is activated, if it can execute with <see cref="CommandParameter"/>.</summary>
    public ICommand Command
    {
        get => GetValue<ICommand>(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>What <see cref="Command"/> is run with.</summary>
    public object CommandParameter
    {
        get => GetValue<object>(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public bool IsEnabled
    {
        get => GetValue<bool>(IsEnabledProperty);
        private set => SetReadOnlyValue(IsEnabledProperty, value);
    }

    /// <summary>Does what a click on the link does; nothing while it is disabled.</summary>
    public void Activate()
    {
        if (!IsEnabled)
        {
            return;
        }

        Click?.Invoke(this, EventArgs.Empty);
        CommandManager.ExecuteFrom(Command, CommandParameter, Block(), null);
        if (NavigateUri is not { } uri)
        {
            return;
        }

        var navigate = new HyperlinkNavigateEventArgs(uri);
        RequestNavigate?.Invoke(this, navigate);
        if (!navigate.Handled)
        {
            Open(uri);
        }
    }

    /// <summary>Opens <paramref name="uri"/> as a link no handler took: hands a web or mail address to the system's own
    /// handler; false for any other scheme, which goes nowhere, or when the system refuses to start a handler.</summary>
    public static bool Open(Uri uri)
    {
        if (!CanOpen(uri))
        {
            return false;
        }

        if (OperatingSystem.IsBrowser())
        {
            // A page starts no programs: the browser opens a site beside it, and hands a letter to the mail program.
            OpenFromPage(uri.AbsoluteUri, uri.Scheme == Uri.UriSchemeMailto ? "_self" : "_blank", "noopener");
            return true;
        }

        if (OperatingSystem.IsIOS())
        {
            return UIApplication.Open(uri.AbsoluteUri);
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Whether <paramref name="uri"/> is an address <see cref="Open"/> hands to the system: a web or mail one.</summary>
    public static bool CanOpen(Uri uri) =>
        uri is { IsAbsoluteUri: true } && uri.Scheme is "http" or "https" or "mailto";

    [SupportedOSPlatform("browser")]
    [JSImport("globalThis.open")]
    [return: JSMarshalAs<JSType.Discard>]
    private static partial void OpenFromPage(string address, string target, string features);

    internal override void SetInBlock(bool inBlock)
    {
        base.SetInBlock(inBlock);
        HearBlock(inBlock ? Block() : null);
    }

    protected override void OnDiscarded()
    {
        base.OnDiscarded();
        HearBlock(null);
    }

    private static void OnCommandChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        var link = (Hyperlink)component;
        link._commandListener ??= link.NewListener();
        link._commandListener.Listen(e.NewValue as ICommand);
        link.UpdateCanExecute();
    }

    private static void OnCommandParameterChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e) =>
        ((Hyperlink)component).UpdateCanExecute();

    private CommandSourceListener<Hyperlink> NewListener()
    {
        var listener = new CommandSourceListener<Hyperlink>(this, static link => link.UpdateCanExecute());
        if (_heardBlock is { IsAttachedToVisualTree: true })
        {
            listener.Attached();
        }

        return listener;
    }

    private void UpdateCanExecute() =>
        IsEnabled = CommandManager.QueryFrom(Command, CommandParameter, Block(), null).CanExecute;

    private void HearBlock(TextBlock block)
    {
        // The link is in no visual tree itself: its routed command is listened to while the block it starts from is in one.
        if (ReferenceEquals(block, _heardBlock))
        {
            return;
        }

        if (_heardBlock != null)
        {
            _heardBlock.AttachedToVisualTreeEvent -= OnBlockAttached;
            _heardBlock.DetachedFromVisualTreeEvent -= OnBlockDetached;
            _commandListener?.Detached();
        }

        _heardBlock = block;
        if (block == null)
        {
            return;
        }

        block.AttachedToVisualTreeEvent += OnBlockAttached;
        block.DetachedFromVisualTreeEvent += OnBlockDetached;
        if (block.IsAttachedToVisualTree)
        {
            _commandListener?.Attached();
        }
    }

    private void OnBlockAttached(object sender, VisualTreeAttachmentEventArgs e) => _commandListener?.Attached();

    private void OnBlockDetached(object sender, VisualTreeAttachmentEventArgs e) => _commandListener?.Detached();

    private TextBlock Block()
    {
        for (var node = LogicalParent; node != null; node = node.LogicalParent)
        {
            if (node is TextBlock block)
            {
                return block;
            }
        }

        return null;
    }
}
