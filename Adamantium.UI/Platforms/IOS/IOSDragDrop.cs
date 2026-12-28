using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Drags to and from other applications, through UIKit: it begins those out of a window itself, as a finger
/// holds what can be dragged or the button of a mouse moves with it. Main thread.</summary>
internal sealed class IOSDragDrop(IOSFileAccess access) : INativeDragDrop
{
    private readonly Dictionary<IWindow, INativeDropSink> _sinks = [];

    // What UIKit was offered last, for which session of its own, and the window it is out of.
    private NativeDragOffer _offer;
    private IntPtr _offeredTo;
    private IWindow _source;

    // Of the drag out that has begun; null while there is none.
    private Action<DragDropEffects> _completed;

    // The drag over a window of ours, and what it carries: one at a time, though the user has two hands.
    private IntPtr _over;
    private IWindow _overWindow;
    private IDataPackage _overData;

    public bool IsAvailable => true;

    public bool BeginsDrags => true;

    public void RegisterDropTarget(IWindow window, INativeDropSink sink) => _sinks[window] = sink;

    public void UnregisterDropTarget(IWindow window)
    {
        if (ReferenceEquals(_overWindow, window))
        {
            Leave();
        }

        if (ReferenceEquals(_source, window))
        {
            End(_offeredTo, UIDropOperation.Cancel);
        }

        _sinks.Remove(window);
    }

    public bool BeginDrag(IWindow source, IDataPackage data, DragDropEffects allowed, DragGhostImage ghost,
        Action<DragDropEffects> completed, bool external)
    {
        if (_completed != null || !ReferenceEquals(_offer?.Data, data))
        {
            return false;
        }

        _completed = completed;
        return true;
    }

    /// <summary>What is dragged from where <paramref name="window"/> is pressed, by <paramref name="session"/>
    /// (<see cref="UIDragDropSession"/>): an NSArray of <see cref="UIDragItem"/>s, empty for nothing.</summary>
    internal IntPtr CreateItems(IWindow window, IntPtr session)
    {
        try
        {
            if (_completed == null && window.UIContext.Drag.TryOfferToSystem(window, out var offer))
            {
                _offer = offer;
                _offeredTo = session;
                _source = window;
                return IOSDragItems.Create(offer.Data);
            }
        }
        catch (Exception e)
        {
            // The source's own code, which UIKit would end the application over.
            Serilog.Log.Logger.Error(e, "What was to be dragged out could not be taken up");
            End(session, UIDropOperation.Cancel);
        }

        return NSArray.Create([]);
    }

    /// <summary>How the element pressed looks on <paramref name="view"/> as it is lifted
    /// (<see cref="UITargetedDragPreview"/>); null once it is out of sight.</summary>
    internal IntPtr CreatePreview(IntPtr view)
    {
        if (_offer?.Source is not IUIComponent source)
        {
            return IntPtr.Zero;
        }

        var bounds = UIView.BoundsOf(view);
        var seen = source.TransformBoundsToVisual(_source)
            .Intersect(new Rect(0, 0, bounds.Size.Width, bounds.Size.Height));
        if (seen.Width <= 0 || seen.Height <= 0)
        {
            return IntPtr.Zero;
        }

        var picture = UIView.CreateSnapshot(view, new CGRect(seen.X, seen.Y, seen.Width, seen.Height));
        return picture == IntPtr.Zero
            ? IntPtr.Zero
            : UITargetedDragPreview.Create(picture, view,
                new CGPoint(seen.X + seen.Width / 2, seen.Y + seen.Height / 2));
    }

    /// <summary>The user let go of what was being lifted.</summary>
    internal void LetGo(IntPtr session)
    {
        if (_completed == null)
        {
            End(session, UIDropOperation.Cancel);
        }
    }

    /// <summary>The user carries what was lifted off.</summary>
    internal void Begin(IntPtr session)
    {
        if (_offer == null || _offeredTo != session)
        {
            return;
        }

        try
        {
            _source.UIContext.Drag.HandToSystem(_offer);
        }
        catch (Exception e)
        {
            // The source's own code, told that it is not carried.
            Serilog.Log.Logger.Error(e, "What was lifted could not be carried off");
        }
    }

    internal bool AllowsMove => _offer?.AllowedEffects.HasFlag(DragDropEffects.Move) == true;

    /// <summary>The drag out of a window of ours ended. After a drop on another one, which goes the same way.</summary>
    internal void End(IntPtr session, UIDropOperation operation)
    {
        if (_offer is not { } offer || _offeredTo != session)
        {
            return;
        }

        var context = _source.UIContext;
        var completed = _completed;
        _completed = null;
        _offer = null;
        _offeredTo = IntPtr.Zero;
        _source = null;
        if (completed == null)
        {
            context.Dispatcher.Post(() => context.Drag.TakeBack(offer));
            return;
        }

        context.Dispatcher.Post(() => completed(operation switch
        {
            UIDropOperation.Copy => DragDropEffects.Copy,
            UIDropOperation.Move => DragDropEffects.Move,
            _ => DragDropEffects.None
        }));
    }

    /// <summary>What the drag of <paramref name="session"/> (<see cref="UIDragDropSession"/>) would do where it is over
    /// <paramref name="window"/>.</summary>
    internal UIDropOperation Over(IWindow window, IntPtr session, PixelPoint point)
    {
        if (!_sinks.TryGetValue(window, out var sink) || _over != IntPtr.Zero && _over != session ||
            IsBesideOurs(session))
        {
            return UIDropOperation.Cancel;
        }

        if (!ReferenceEquals(_overWindow, window))
        {
            // UIKit may tell of the next window first.
            Leave();
            _over = session;
            _overWindow = window;
            _overData = IsOurs(session) ? _offer.Data : IOSDroppedContent.Describe(session);
        }

        // Each time with what it carries: a drop read meanwhile leaves the window with nothing over it.
        return Translate(sink.DragEnter(window, _overData, point, InputModifiers.None, FindAllowed(session)));
    }

    /// <summary>The drag left <paramref name="window"/>.</summary>
    internal void Leave(IWindow window, IntPtr session)
    {
        if (_over == session && ReferenceEquals(_overWindow, window))
        {
            Leave();
        }
    }

    /// <summary>What the drag carries was dropped on <paramref name="window"/>: another application gives it from now
    /// on, and it is taken once all is there.</summary>
    internal async Task DropAsync(IWindow window, IntPtr session, PixelPoint point)
    {
        if (_over != session || !ReferenceEquals(_overWindow, window))
        {
            return;
        }

        var allowed = FindAllowed(session);
        var data = _overData;
        if (IsOurs(session))
        {
            Forget();
        }
        else
        {
            // Reading may take long, or fail: until then nothing is over the window.
            Leave();
            try
            {
                data = await IOSDroppedContent.ReadAsync(session, access);
            }
            catch (Exception e)
            {
                Serilog.Log.Logger.Error(e, "What was dropped could not be read");
                return;
            }

            if (_completed != null)
            {
                Serilog.Log.Logger.Warning("What was dropped came as something else was dragged, and is not taken");
                return;
            }
        }

        if (data.GetFormats().Count > 0 && _sinks.TryGetValue(window, out var sink))
        {
            // One that came over a window meanwhile is told of anew.
            Forget();
            sink.Drop(window, data, point, InputModifiers.None, allowed);
        }
    }

    private void Leave()
    {
        if (_overWindow != null && _sinks.TryGetValue(_overWindow, out var sink))
        {
            sink.DragLeave(_overWindow);
        }

        Forget();
    }

    private void Forget()
    {
        _over = IntPtr.Zero;
        _overWindow = null;
        _overData = null;
    }

    private bool IsOurs(IntPtr session) => _completed != null && UIDragDropSession.LocalDragOf(session) != IntPtr.Zero;

    // Another application's, brought with the other hand while a drag of ours goes on.
    private bool IsBesideOurs(IntPtr session) => _completed != null && !IsOurs(session);

    // Another application never lets what it has be moved.
    private DragDropEffects FindAllowed(IntPtr session) =>
        IsOurs(session) ? _offer.AllowedEffects : DragDropEffects.Copy;

    // Of a link it is told as of a copy: iPadOS has none.
    private static UIDropOperation Translate(DragDropEffects effects) => effects switch
    {
        DragDropEffects.None => UIDropOperation.Cancel,
        DragDropEffects.Move => UIDropOperation.Move,
        _ => UIDropOperation.Copy
    };
}
