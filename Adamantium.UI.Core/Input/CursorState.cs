namespace Adamantium.UI.Core.Input;

/// <summary>The cursor an instance of the UI shows: the one the element under its pointer asks for, and an override that
/// wins while set - a drag's feedback. Shown by the root it was asked from: a window by the platform, the scene's overlay
/// by its universe's output - each instance its own, none fighting another for the one pointer.</summary>
public sealed class CursorState
{
    private Cursor _cursor = Cursor.Default;
    private Cursor _override;
    private IUIComponent _askedBy;

    /// <summary>The cursor state of <paramref name="element"/>'s instance: its tree's; for one in no tree yet, that of the
    /// instance whose thread this is.</summary>
    public static CursorState Of(IUIComponent element) => (element?.UIContext ?? IUIContext.OfThisThread)?.CursorState;

    /// <summary>The cursor the element under the pointer asks for.</summary>
    public Cursor Cursor => _cursor;

    /// <summary>The element whose cursor <see cref="Cursor"/> is.</summary>
    public IUIComponent AskedBy => _askedBy;

    /// <summary>A cursor that wins over the elements' while set - a drag's feedback; null gives theirs back.</summary>
    public Cursor Override
    {
        get => _override;
        set
        {
            _override = value;
            ShowOnRoot();
        }
    }

    /// <summary>What is shown: the override, else the element's.</summary>
    public Cursor Shown => _override ?? _cursor;

    /// <summary>Shows <paramref name="cursor"/>, asked for by <paramref name="element"/>: on its root, from now on.
    /// </summary>
    public void Show(IUIComponent element, Cursor cursor)
    {
        _cursor = cursor;
        if (element?.RootVisual != null)
        {
            _askedBy = element;
        }

        ShowOnRoot();
    }

    /// <summary>Shows again the cursor of the element under the pointer: what decides it changed while the pointer stood
    /// still - a source or a grip came or went.</summary>
    public void ShowAgain()
    {
        if (_askedBy is IInputComponent { IsPointerOver: true })
        {
            Show(_askedBy, _askedBy.ShownCursor);
        }
    }

    private void ShowOnRoot()
    {
        if (_askedBy?.RootVisual is { } root)
        {
            root.ShowCursor(Shown, _askedBy);
            return;
        }

        Cursor.Platform?.Apply(Shown);
    }
}
