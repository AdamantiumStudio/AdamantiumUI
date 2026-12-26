using System.ComponentModel.DataAnnotations;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Which topic the text tab is showing: one at a time, each with the room it needs.</summary>
public enum TextStand
{
    /// <summary>Size, trimming, and runs of one text with their own colors, backgrounds and lines.</summary>
    [Display(Name = "Basics")]
    Basics,

    /// <summary>Lines drawn with text: overlines, and lines with their own brush, thickness, dashes and offset.</summary>
    [Display(Name = "Decorations & Effects")]
    Decorations,

    /// <summary>Text boxes: one line, placeholder, read-only, several lines.</summary>
    [Display(Name = "Editing")]
    Editing,

    /// <summary>Weights, widths and slants of a family, synthesized faces, fonts substituted for missing characters.</summary>
    [Display(Name = "Faces")]
    Faces,

    /// <summary>Emoji sequences, color glyphs from images, SVG and paint graphs, palettes.</summary>
    [Display(Name = "Color and emoji")]
    Color,

    /// <summary>Typography by name, features by tag, the alternates of a glyph.</summary>
    [Display(Name = "OpenType")]
    OpenType,

    /// <summary>A variable font's axes, optical size, values on the axes, and axes in motion.</summary>
    [Display(Name = "Variable fonts")]
    Variable,

    /// <summary>Scripts of other directions and shapes: Hebrew, Arabic, Urdu in Nastaliq, Church Slavonic, Old
    /// Cyrillic, and the initials of the liturgical books.</summary>
    [Display(Name = "Scripts")]
    Scripts,

    /// <summary>Paragraphs broken into lines a line or a paragraph at a time, words hyphenated by the patterns of their
    /// language or at soft hyphens.</summary>
    [Display(Name = "Paragraph")]
    Paragraph,

    /// <summary>Japanese set vertically: lines running down and stacking from the right, kana upright, Latin turned.</summary>
    [Display(Name = "Vertical")]
    Vertical,

    /// <summary>The finishing touches: trimming in a fixed height, a hyphen limit, tabs in aligned lines, vertical lines
    /// placed across, numbers staying with ideographs, columns, a typed placeholder, overset that binds.</summary>
    [Display(Name = "Finishing touches")]
    Finishing,

    /// <summary>What typesetting gained last: CJK punctuation trimmed and hanging, words set again in their hyphenated
    /// halves, a tall line in frames, vertical fields and controls, one text through frames apart, 'SVG' glyphs styled by
    /// sheets and clipped in their box, and the color atlas letting go of images no longer shown.</summary>
    [Display(Name = "New in typesetting")]
    Typesetting,

    /// <summary>Text along a path (<see cref="Adamantium.UI.Controls.Text.TextOnPath"/>): round a circle, along a wave, a
    /// spiral, a curve and a street drawn right to left, one text and look on all of them, moved along and across live.
    /// </summary>
    [Display(Name = "Text on a path")]
    Path,

    /// <summary>Text set inside a shape (<see cref="Adamantium.UI.Controls.Text.TextBlock.Shape"/>) - a circle, a heart,
    /// a star, a ring - and flowing round one (<see cref="Adamantium.UI.Controls.Text.TextBlock.ExclusionShape"/>).
    /// </summary>
    [Display(Name = "Text in a shape")]
    Shape,
}
