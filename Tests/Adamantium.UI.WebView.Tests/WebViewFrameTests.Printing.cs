using System;
using System.Text;
using System.Threading.Tasks;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Printing;
using NUnit.Framework;

namespace Adamantium.UI.WebView.Tests;

public partial class WebViewFrameTests
{
    // The page printed by the browser is a PDF of its print style, on the sheet asked for: A4 standing up makes a page
    // of A4 in points; the same page on its side makes it the other way.
    [Test]
    public void APagePrinted_IsAPdf_OnTheSheetAskedFor()
    {
        const string page = "data:text/html,<style>@media print{p{color:red}}</style><p>printed</p>";
        byte[] upright = null;
        byte[] onItsSide = null;
        loop.Run(() => ShowPage(WebViewFramePath.PixelBuffer, page, (browser, _) =>
        {
            upright = Await(browser.PrintToPdfAsync(new PrintPage(PaperSize.A4)), TimeSpan.FromSeconds(20));
            onItsSide = Await(browser.PrintToPdfAsync(new PrintPage(PaperSize.A4, PageOrientation.Landscape)
            {
                Margins = new Thickness(48),
            }), TimeSpan.FromSeconds(20));
        }));

        Assert.Multiple(() =>
        {
            Assert.That(upright, Is.Not.Null.And.Not.Empty);
            Assert.That(Encoding.ASCII.GetString(upright, 0, 5), Is.EqualTo("%PDF-"));
            Assert.That(MediaBoxOf(upright), Does.StartWith("0 0 595"), "A4 standing up");
            Assert.That(MediaBoxOf(onItsSide), Does.StartWith("0 0 841"), "A4 on its side");
        });
    }

    // window.print() asks the view for its print page - no system dialog - each time it is called.
    [Test]
    public void WindowPrint_AsksTheView()
    {
        var asked = 0;
        loop.Run(() => ShowPage(WebViewFramePath.PixelBuffer, "data:text/html,<title>Print</title>", (browser, view) =>
        {
            Await(browser.EvaluateAsync("window.print(); window.print(); 'done'"));
            Pump(() => view.PrintsAsked >= 2, TimeSpan.FromSeconds(5), view);
            asked = view.PrintsAsked;
        }));

        Assert.That(asked, Is.EqualTo(2));
    }

    // A frame inside the page does not ask for the whole page to be printed; the page itself does.
    [Test]
    public void WindowPrintInAFrame_DoesNotAskTheView()
    {
        const string page = "data:text/html,<title>Framed</title><iframe id=f srcdoc='<p>inner</p>'></iframe>";
        var fromFrame = -1;
        var fromPage = -1;
        loop.Run(() => ShowPage(WebViewFramePath.PixelBuffer, page, (browser, view) =>
        {
            Await(browser.EvaluateAsync("document.getElementById('f').contentWindow.print(); 'done'"));
            Pump(() => false, TimeSpan.FromMilliseconds(500), view);
            fromFrame = view.PrintsAsked;
            Await(browser.EvaluateAsync("window.print(); 'done'"));
            Pump(() => view.PrintsAsked > fromFrame, TimeSpan.FromSeconds(5), view);
            fromPage = view.PrintsAsked;
        }));

        Assert.Multiple(() =>
        {
            Assert.That(fromFrame, Is.Zero, "the frame asks nothing");
            Assert.That(fromPage, Is.EqualTo(1), "the page does");
        });
    }

    // A button the user clicks calling window.print() asks the view too - from the page's own script, the user's
    // gesture behind it.
    [Test]
    public void AButtonCallingWindowPrint_AsksTheView()
    {
        const string page = "data:text/html,<body style='margin:0'><button onclick='window.print()' " +
                            "style='width:100%;height:48px'>Print</button></body>";
        var asked = 0;
        loop.Run(() => ShowPage(WebViewFramePath.PixelBuffer, page, (browser, view) =>
        {
            ClickTheMiddle(browser);
            Pump(() => view.PrintsAsked >= 1, TimeSpan.FromSeconds(5), view);
            asked = view.PrintsAsked;
        }));

        Assert.That(asked, Is.EqualTo(1));
    }

    // The page to print is laid out by the browser on each sheet: a tall page makes two sheets of A4 standing up, and
    // more on its side; a job's copy is the page as last laid out, its pages drawn again without the browser.
    [Test]
    public void AWebPageToPrint_IsLaidOutOnEachSheet_AndCopiedForAJob()
    {
        const string page = "data:text/html,<title>Tall</title><p style='height:1500px;margin:0'>tall</p>";
        var upright = 0;
        var sideways = 0;
        var copied = 0;
        loop.Run(() => ShowPage(WebViewFramePath.PixelBuffer, page, (browser, _) =>
        {
            var document = new WebPrintDocument(browser, "Tall");
            var a4 = new PrintPage(PaperSize.A4);
            Wait(document.LayOutAsync(a4, default), TimeSpan.FromSeconds(20));
            upright = document.Paginate(a4);
            var onItsSide = new PrintPage(PaperSize.A4, PageOrientation.Landscape);
            var copy = document.Copy();
            Wait(document.LayOutAsync(onItsSide, default), TimeSpan.FromSeconds(20));
            sideways = document.Paginate(onItsSide);
            Wait(copy.LayOutAsync(a4, default), TimeSpan.FromSeconds(20));
            copied = copy.Paginate(a4);
        }));

        Assert.Multiple(() =>
        {
            Assert.That(upright, Is.EqualTo(2));
            Assert.That(sideways, Is.GreaterThan(upright), "on its side the sheet is shorter");
            Assert.That(copied, Is.EqualTo(upright), "the copy keeps the page as laid out");
        });
    }

    private static void Wait(Task task, TimeSpan timeout)
    {
        Pump(() => task.IsCompleted, timeout);
        if (!task.IsCompletedSuccessfully)
        {
            Assert.Fail($"Not laid out: {task.Exception?.InnerException?.Message ?? "still waiting"}.");
        }
    }

    private static T Await<T>(Task<T> answer, TimeSpan timeout)
    {
        Pump(() => answer.IsCompleted, timeout);
        return answer.IsCompletedSuccessfully ? answer.Result : default;
    }

    // The first page's /MediaBox, as Chromium writes it: "[0 0 width height]".
    private static string MediaBoxOf(byte[] pdf)
    {
        if (pdf == null)
        {
            return string.Empty;
        }

        var text = Encoding.Latin1.GetString(pdf);
        var at = text.IndexOf("/MediaBox", StringComparison.Ordinal);
        if (at < 0)
        {
            return string.Empty;
        }

        var open = text.IndexOf('[', at);
        var close = text.IndexOf(']', open);
        return text[(open + 1)..close].Trim();
    }
}
