using System;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.Navigation;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Printing;
using Adamantium.UI.Printing;
using Adamantium.UI.Sandbox.Localization;
using Adamantium.UI.Sandbox.Printing;

namespace Adamantium.UI.Sandbox.ViewModels;

/// <summary>Printing tab: one stand at a time, as the brushes tab has them - a sample document printed through the print
/// service (to the system's printers, to a PDF file, or to made-up printers that offer different things), a card printed
/// as it shows, and each paint live, beside what the PDF writer makes of it. The paints are the brushes tab's own: the
/// same brushes and the same settings, edited on either tab.</summary>
[ViewModel]
public partial class PrintingViewModel : TabPageViewModel
{
    private readonly IPrintService _printing;
    private readonly IRegionManager _regions;
    private readonly SamplePrintPlatform _samples = new();

    // The system's own printers, as the platform registered them; none where it has none.
    private readonly IPrintPlatform _system = SystemPrinting.Platform;

    public PrintingViewModel(IPrintService printing, IRegionManager regions, BrushesViewModel brushes) : base("Printing")
    {
        _printing = printing;
        _regions = regions;
        Brushes = brushes;
        // An edit of a paint, on this tab or the brushes tab, prints the sample shown again.
        brushes.PropertyChanged += OnSampleEdited;
        PropertyChanged += OnSampleEdited;
        ShowStand(_printStand);
    }

    /// <summary>The brushes tab's view-model: its live brushes and their settings are the paints sampled here.</summary>
    public BrushesViewModel Brushes { get; }

    /// <summary>Which stand this tab is showing.</summary>
    [Bindable] private PrintStand _printStand = PrintStand.Document;

    /// <summary>Changed at every edit of a sample, so what the PDF writer made of it is printed again.</summary>
    [Bindable] private int _sampleVersion;

    /// <summary>Whether the system's printers are offered - off leaves the PDF file alone.</summary>
    [Bindable] private bool _systemPrinters = true;

    /// <summary>Whether the made-up printers stand in for the system's.</summary>
    [Bindable] private bool _samplePrinters;

    /// <summary>How many pages the sample has - a number box's value.</summary>
    [Bindable] private double _pages = 6;

    /// <summary>How the last print ended.</summary>
    [Bindable] private string _outcome = string.Empty;

    /// <summary>The solid stand's color.</summary>
    [Bindable] private Color _solidColor = new(0x3B, 0x82, 0xF6, 0xFF);

    /// <summary>The stroke stand's two colors, its width, and whether its gradient runs along the line.</summary>
    [Bindable] private Color _strokeStart = new(0x3B, 0x82, 0xF6, 0xFF);

    [Bindable] private Color _strokeEnd = new(0xEC, 0x48, 0x99, 0xFF);

    [Bindable] private double _strokeThickness = 16;

    [Bindable] private bool _strokeAlong = true;

    /// <summary>How the stroke stand's gradient is laid onto its line.</summary>
    public PenBrushMapping StrokeMapping => StrokeAlong ? PenBrushMapping.Along : PenBrushMapping.Bounds;

    /// <summary>The stroke stand's gradient, from <see cref="StrokeStart"/> to <see cref="StrokeEnd"/>: one instance,
    /// its stops recolored in place, as the brushes tab keeps its live brushes.</summary>
    public LinearGradientBrush StrokeBrush { get; } = new()
    {
        StartPoint = new Vector2<double>(0, 0),
        EndPoint = new Vector2<double>(1, 0),
        GradientStops =
        {
            new GradientStop(new Color(0x3B, 0x82, 0xF6, 0xFF), 0),
            new GradientStop(new Color(0xEC, 0x48, 0x99, 0xFF), 1),
        },
    };

    partial void OnStrokeAlongChanged(bool value) => RaisePropertyChanged(nameof(StrokeMapping));

    partial void OnStrokeStartChanged(Color value) => StrokeBrush.GradientStops[0].Color = value;

    partial void OnStrokeEndChanged(Color value) => StrokeBrush.GradientStops[1].Color = value;

    /// <summary>What the visual stand's card says, and its color.</summary>
    [Bindable] private string _visualText = "Adamantium";

    [Bindable] private Color _visualColor = new(0x8B, 0x5C, 0xF6, 0xFF);

    // The buttons drive the property; the property drives the region.
    partial void OnPrintStandChanged(PrintStand value) => ShowStand(value);

    private void ShowStand(PrintStand stand)
        => _ = _regions.GetOrCreateRegion(RegionNames.PrintStand).NavigateToInstanceAsync(this, stand.ToString());

    private void OnSampleEdited(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(SampleVersion) or nameof(Outcome) or nameof(PrintStand)))
        {
            SampleVersion++;
        }
    }

    partial void OnSystemPrintersChanged(bool value) => Offer();

    partial void OnSamplePrintersChanged(bool value) => Offer();

    private void Offer() => SystemPrinting.Platform = SamplePrinters ? _samples : SystemPrinters ? _system : null;

    [Command]
    private async Task Print() => Tell(await _printing.PrintAsync(new SamplePrintDocument((int)Math.Max(1, Pages))));

    /// <summary>Prints the element the button names - the card, or a paint's sample - through the print dialog, as it
    /// shows: to a printer, or to a PDF file.</summary>
    [Command]
    private async Task PrintElement(object shown)
    {
        if (shown is IUIComponent element)
        {
            var title = PrintStand == PrintStand.Card ? PrintingStrings.CardTitle : PrintStand.ToString();
            // Its pictures - the shadow, a paint the GPU alone draws - are freed once it is printed.
            using var document = new ElementPrintDocument(element, title);
            Tell(await _printing.PrintAsync(document));
        }
    }

    private void Tell(PrintResult result)
    {
        Outcome = result switch
        {
            PrintResult.Printed when SamplePrinters => PrintingStrings.Printed + " " + _samples.LastJob,
            PrintResult.Printed => PrintingStrings.PrintedBySystem,
            PrintResult.Saved => PrintingStrings.Saved,
            PrintResult.Failed => PrintingStrings.Failed,
            _ => PrintingStrings.Canceled,
        };
    }
}
