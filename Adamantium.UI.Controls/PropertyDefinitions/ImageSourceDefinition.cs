using Adamantium.Core.Commands;
using Adamantium.MVVM;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Controls;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Media.Imaging;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

/// <summary>An <see cref="ImageSource"/>: shows the file path, accepts a typed one, and "..." opens the system file
/// picker.</summary>
public class ImageSourceDefinition : PropertyDefinition
{
    /// <summary>What the file dialog the "..." opens asks. The theme says it in the application's language.</summary>
    public static readonly AdamantiumProperty DialogTitleProperty = AdamantiumProperty.Register(nameof(DialogTitle),
        typeof(String), typeof(ImageSourceDefinition), new PropertyMetadata(null));

    /// <summary>What that dialog calls the pictures it offers.</summary>
    public static readonly AdamantiumProperty PicturesNameProperty = AdamantiumProperty.Register(nameof(PicturesName),
        typeof(String), typeof(ImageSourceDefinition), new PropertyMetadata(null));

    /// <summary>...and what it calls every other file.</summary>
    public static readonly AdamantiumProperty AllFilesNameProperty = AdamantiumProperty.Register(nameof(AllFilesName),
        typeof(String), typeof(ImageSourceDefinition), new PropertyMetadata(null));

    private DataTemplate _editor;

    public ImageSourceDefinition()
    {
        // The row's own button, at DEFAULT priority so an application that wants to ask for a file its own way can
        // still bind one over it. A path is something a person points at rather than types.
        SetValue(ShowActionButtonProperty, true, ValuePriority.Default);
        SetValue(ActionCommandProperty, new AdamantiumAsyncCommand(_ => AskForPictureAsync(), () => FileDialog.IsAvailable),
            ValuePriority.Default);

        // THE PATH IS ITS OWN TIP: a file two folders deep does not fit the cell, and which file this is is the one
        // question asked of this row.
        SetValue(ValueAsTipProperty, true, ValuePriority.Default);
    }

    public String DialogTitle
    {
        get => GetValue<String>(DialogTitleProperty);
        set => SetValue(DialogTitleProperty, value);
    }

    public String PicturesName
    {
        get => GetValue<String>(PicturesNameProperty);
        set => SetValue(PicturesNameProperty, value);
    }

    public String AllFilesName
    {
        get => GetValue<String>(AllFilesNameProperty);
        set => SetValue(AllFilesNameProperty, value);
    }

    protected internal override DataTemplate DefaultEditorTemplate =>
        _editor ??= new DataTemplate(() => new TemplateResult { RootComponent = PropertyEditors.Field() });

    protected internal override void PrepareEditor(IUIComponent editor, object value)
    {
        if (editor is TextBox box) box.Text = PathOf(value) ?? String.Empty;
    }

    protected internal override object ReadEditor(IUIComponent editor) => (editor as TextBox)?.Text;

    protected internal override String TextOf(object value) => PathOf(value);

    /// <summary>What the line SHOWS is the FILE, so that is what "the same" means here - two objects showing one file
    /// agree as far as this line is concerned, whatever two objects the pictures themselves are.</summary>
    protected internal override bool SameValue(object left, object right) =>
        PathOf(left) is { } first && PathOf(right) is { } second
            ? first == second
            : base.SameValue(left, right);

    // Nothing is written INTO a picture: a picture is the file it was loaded from, and pointing it at another file is
    // another picture. So the line goes the ordinary way - convert, then write through the binding.
    protected internal override bool TryConvert(object edited, Type target, out object value)
    {
        // EMPTIED ON PURPOSE is an answer: a cleared path means "no picture here", and refusing it would leave a line
        // that can be given a file and never take one away.
        if (edited is String { Length: 0 } or null)
        {
            value = null;
            return true;
        }

        if (Picture(edited as String) is { } source)
        {
            value = source;
            return true;
        }

        return base.TryConvert(edited, target, out value);
    }

    private static ImageSource Picture(String path)
    {
        if (String.IsNullOrWhiteSpace(path)) return null;

        if (System.IO.Path.IsPathRooted(path))
        {
            return new BitmapImage(new Uri(System.IO.Path.GetFullPath(path)));
        }

        return Uri.TryCreate(path, UriKind.RelativeOrAbsolute, out var uri) ? new BitmapImage(uri) : null;
    }

    private static String PathOf(object picture) =>
        picture is BitmapImage { UriSource: { } uri } ? uri.OriginalString : null;

    // The "..." this row is born with: ask, and write the answer the same way a typed path is written - through the
    // row, so the grid's own before/after report (which is what undo is made of) happens once and in one place.
    private async Task AskForPictureAsync()
    {
        var path = await FileDialog.OpenAsync(new OpenFileRequest
        {
            Title = DialogTitle,
            FileTypes =
            [
                new FileType(PicturesName, "png", "jpg", "jpeg", "bmp", "gif", "tga", "tiff", "ico", "dds"),
                new FileType(AllFilesName, "*")
            ],

            // Its size and last folder are remembered apart from the application's other dialogs, and the window it
            // belongs to decides the screen it appears on.
            Key = "inspector.picture",
            Owner = OwnerWindow()
        });

        if (path == null) return;   // canceled is an answer, and nothing is written

        Pick(path);
    }

    // The window this line is shown in: a definition is not an element itself, so the first one above it that is answers.
    // Nothing when it is in no tree - a dialog with no owner still opens, on the main screen.
    private IntPtr OwnerWindow()
    {
        for (IFundamentalUIComponent at = this; at != null; at = at.LogicalParent)
        {
            if (at is InputUIComponent element) return element.GetWindow()?.Handle ?? IntPtr.Zero;
        }

        return IntPtr.Zero;
    }

    /// <summary>A file was chosen for this line. The GRID listens, so the write goes through the same path a typed one
    /// does - one place that reports the change and one place that is undone.</summary>
    internal event Action<ImageSourceDefinition, String> Picked;

    /// <summary>Says a file was chosen for this line - by its own "...", or by an application asking for a picture its own
    /// way. The WRITING is the grid's: the same edit a typed path is, reported once and taken back the same way.</summary>
    public void Pick(String path) => Picked?.Invoke(this, path);
}
