using System;
using System.Collections.Generic;
using System.Text;
using Adamantium.Imaging;
using Adamantium.UI.Core.Input;
using Adamantium.UI.Input;

namespace Adamantium.UI.Platforms.Apple;

/// <summary>The formats of a data package as the pasteboards of Apple's systems name and hold them.</summary>
internal static class PasteboardFormats
{
    internal const string FileUrl = "public.file-url";

    private const string Text = "public.utf8-plain-text";
    private const string Html = "public.html";
    private const string Rtf = "public.rtf";
    private const string OwnPrefix = "com.adamantium.format.";
    private const string Png = "public.png";
    private const string Jpeg = "public.jpeg";
    private const string Tiff = "public.tiff";
    private const string Gif = "com.compuserve.gif";
    private const string Bmp = "com.microsoft.bmp";
    private const string WebP = "org.webmproject.webp";

    private static readonly string[] Pictures = [Png, Jpeg, Gif, WebP, Tiff, Bmp];

    /// <summary>The types of a drag that may be dropped.</summary>
    internal static string[] DroppedTypes { get; } = [FileUrl, Text, Html, Rtf, .. Pictures];

    /// <summary>The types a pasteboard may have a format as, the one to look for first being the first.</summary>
    internal static string[] TypesOf(string format) => format switch
    {
        DataFormats.Text => [Text],
        DataFormats.Html => [Html],
        DataFormats.Rtf => [Rtf],
        DataFormats.Files => [FileUrl],
        DataFormats.Image => Pictures,
        _ => [OwnType(format)]
    };

    /// <summary>A value of a format as a pasteboard has it, and its type; null when there is none.</summary>
    internal static (string Type, byte[] Bytes)? Encode(string format, object value) => (format, value) switch
    {
        (DataFormats.Text, string text) => (Text, Encoding.UTF8.GetBytes(text)),
        (DataFormats.Html, string html) => (Html, Encoding.UTF8.GetBytes(html)),
        (DataFormats.Rtf, string rtf) => (Rtf, Encoding.UTF8.GetBytes(rtf)),
        (DataFormats.Image, byte[] picture) => PictureType(picture) is { } type
            ? (type, picture)
            : DragPicture.Convert(picture, ImageFileType.Png) is { } png ? (Png, png) : null,
        (DataFormats.Text or DataFormats.Html or DataFormats.Rtf or DataFormats.Image, _) => null,
        (_, byte[] own) => (OwnType(format), own),
        _ => null
    };

    /// <summary>The text of a package of a bare string, or of several, a line each, and no text by name; null for none.
    /// </summary>
    internal static (string Type, byte[] Bytes)? EncodeBareText(IDataPackage package)
    {
        if (package.Contains(DataFormats.Text))
            return null;

        var text = package.Get(typeof(string).FullName) as string;
        if (text == null && !package.Contains(DataFormats.Files) && package.Get<IEnumerable<string>>() is { } lines)
            text = string.Join('\n', lines);

        return Encode(DataFormats.Text, text);
    }

    /// <summary>A value of a format as a pasteboard has it of <paramref name="type"/>; null for none.</summary>
    internal static byte[] EncodeAs(string type, string format, object value) => type switch
    {
        Png when value is byte[] picture =>
            DragPicture.IsPng(picture) ? picture : DragPicture.Convert(picture, ImageFileType.Png),
        _ => Encode(format, value)?.Bytes
    };

    internal static object Decode(string format, byte[] bytes) => bytes == null ? null : format switch
    {
        DataFormats.Text or DataFormats.Html or DataFormats.Rtf => Encoding.UTF8.GetString(bytes),
        _ => bytes
    };

    // A type is named in letters, digits, dots and hyphens only; what is not one of them is written by its code.
    private static string OwnType(string format)
    {
        var type = new StringBuilder(OwnPrefix);
        foreach (var character in format)
        {
            if (char.IsAsciiLetterOrDigit(character) || character == '.')
                type.Append(character);
            else
                type.Append('-').Append(((int)character).ToString("x4"));
        }

        return type.ToString();
    }

    private static string PictureType(ReadOnlySpan<byte> picture)
    {
        if (picture.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]))
            return Png;
        if (picture.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
            return Jpeg;
        if (picture.StartsWith("GIF8"u8))
            return Gif;
        if (picture.StartsWith("II*\0"u8) || picture.StartsWith("MM\0*"u8))
            return Tiff;
        if (picture.StartsWith("BM"u8))
            return Bmp;

        return picture.Length >= 12 && picture.StartsWith("RIFF"u8) && picture[8..].StartsWith("WEBP"u8) ? WebP : null;
    }
}
