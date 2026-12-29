using System.Globalization;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.BrowserTests.Page.ViewModels;
using Adamantium.WebGpu.Tests;
using NUnit.Framework;
using OnDesktop.Adamantium.UI.BrowserTests.Page;

namespace Adamantium.UI.BrowserTests;

/// <summary>What the user does in a window of the page: it comes to look as the desktop's with the same done.</summary>
[TestFixture]
public class InputTests
{
    private const int Width = 480;
    private const int Height = 300;
    private const int MostDifferent = 25;
    private const int Top = 20;
    private const double Middle = 120;
    private const double Entry = Top + 40;
    private const double AddStage = Top + 111;
    private const double Crew = Top + 182;
    private const double List = 360;
    private const double ListMiddle = Top + 150;
    private const double Fuel = 260;

    private PageServer _server;
    private PageDriver _page;

    [OneTimeSetUp]
    public async Task OpenTheBrowser()
    {
        if (SandboxPage.Desktop == null) Assert.Ignore("No Vulkan here to compare with.");

        var program = SandboxPage.FindBrowser();
        _server = new PageServer(SandboxPage.Folder);
        _page = await PageDriver.OpenAsync(program);
    }

    [OneTimeTearDown]
    public void CloseTheBrowser()
    {
        _page?.Dispose();
        _server?.Dispose();
    }

    [SetUp]
    public async Task OpenThePage()
    {
        await _page.GoAsync(_server.Address + "input.html");
        await ShowsAsync(_ => { }, "the page has not started");

        // A window takes the focus as it opens: with the last one open, it stays where a test puts it.
        await UntilAsync(async () => await _page.EvaluateAsync("""
            [...document.querySelectorAll('[data-adamantium-window]:not(.small)')].every(place =>
                [...place.children].some(child => child.style.visibility === 'visible'))
            """) == bool.TrueString, "not every window has opened");
    }

    [TearDown]
    public async Task ThePage_SaysNoErrors()
    {
        if (_page != null) Assert.That(await _page.EvaluateAsync("window.errors.join('\\n')"), Is.Empty);
    }

    [Test]
    public async Task AButton_IsClicked()
    {
        await _page.ClickAsync(60, AddStage);
        await _page.ClickAsync(60, AddStage);

        await ShowsAsync(flight => flight.Stages = 2);
    }

    [Test]
    public async Task ACheckBox_IsChecked()
    {
        await _page.ClickAsync(40, Crew);

        await ShowsAsync(flight => flight.HasCrew = true);
    }

    [Test]
    public async Task ALinkToASite_OpensItInATabOfItsOwn()
    {
        await _page.EvaluateAsync("""
                                  window.opened = [];
                                  window.open = (address, target) => { window.opened.push(`${address} ${target}`); return null; };
                                  """);
        await _page.ClickAsync(210, Crew);

        await UntilAsync(async () => await _page.EvaluateAsync("window.opened.join()") == "https://example.com/route _blank",
            "the page has opened nothing");
    }

    [Test]
    public async Task AButtonPressedOutsideTheWindow_PressesNothingInIt()
    {
        await _page.MoveMouseAsync(600, Crew);
        await _page.PressMouseAsync(600, Crew);
        for (var x = 460; x >= 40; x -= 60) await _page.MoveMouseAsync(x, Crew, 1);
        await _page.ReleaseMouseAsync(40, Crew);
        await _page.ClickAsync(60, AddStage);

        await ShowsAsync(flight => flight.Stages = 1);
    }

    [Test]
    public async Task AClick_LeavesTheTextPutTogether_WhereItWas()
    {
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("Long");
        await _page.ComposeAsync("ni");
        await _page.ClickAsync(60, AddStage);

        await ShowsAsync(flight =>
        {
            flight.Rocket = "Longni";
            flight.Stages = 1;
        });
    }

    [Test]
    public async Task Shift_LetGoWhileTextIsPutTogether_IsNotHeldAfterwards()
    {
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("abc");
        await _page.PushKeyAsync("ShiftLeft", "Shift", 16, held: PageKeys.Shift);
        await _page.ComposeAsync("z");
        await _page.LetKeyGoAsync("ShiftLeft", "Shift", 16);
        await _page.InsertTextAsync("Z");
        await _page.ClickAsync(36, Entry);
        await TypeAsync("x");

        await ShowsAsync(flight => flight.Rocket = "xabcZ");
    }

    [Test]
    public async Task Text_IsTyped_InTheLayoutTheUserHas()
    {
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("Vostok 1");
        await _page.PressKeyAsync("Backspace", "Backspace", 8);
        await _page.PressKeyAsync("KeyD", "в", 68, "в");

        await ShowsAsync(flight => flight.Rocket = "Vostok в");
    }

    [Test]
    public async Task Text_IsReplaced_OnceSelectedFromTheKeyboard()
    {
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("Vostok");
        await _page.PressKeyAsync("KeyA", "a", 65, held: PageKeys.Control);
        await TypeAsync("Soyuz");

        await ShowsAsync(flight => flight.Rocket = "Soyuz");
    }

    [Test]
    public async Task TextCopied_GoesToTheBrowsersClipboard()
    {
        await PutInClipboardAsync("Soyuz");
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("Vostok");
        await _page.PressKeyAsync("KeyA", "a", 65, held: PageKeys.Control);
        await _page.PressKeyAsync("KeyC", "c", 67, held: PageKeys.Control);

        Assert.That(await _page.EvaluateAsync("window.copied"), Is.EqualTo("Vostok"));
    }

    [Test]
    public async Task ThePasteKeys_PutInWhatTheBrowserHandsThePage()
    {
        await PutInClipboardAsync("refused");
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("Vostok ");
        await PressPasteKeysAsync("Soyuz");

        await ShowsAsync(flight => flight.Rocket = "Vostok Soyuz");
    }

    [Test]
    public async Task AWindowOpenedFromAnother_TakesThePlaceBesideIt()
    {
        await _page.ClickAsync(Middle, Entry);
        await _page.EvaluateAsync("window.openAnother()");

        Assert.That(await WaitForAnotherAsync("canvas.parentElement.id"), Is.EqualTo("beside"));
    }

    [Test]
    public async Task AFittedWindow_InANarrowPlace_IsAsLargeAsThePlace()
    {
        await _page.ClickAsync(Middle, Entry);
        await _page.EvaluateAsync("window.openAnother()");

        Assert.That(await WaitForAnotherAsync("Math.round(canvas.getBoundingClientRect().width)"), Is.EqualTo("8"));
    }

    [Test]
    public async Task AFittedWindow_OpenedInAClosedPart_IsFittedOnceThePartIsShown()
    {
        await _page.EvaluateAsync("""
            const place = document.getElementById('beside');
            place.style.cssText = 'display:none;width:400px;height:200px';
            """);
        await _page.ClickAsync(Middle, Entry);
        await _page.EvaluateAsync("window.openAnother()");
        await WaitForAnotherAsync("canvas.width");
        await _page.EvaluateAsync("document.getElementById('beside').style.display = 'block'");
        await Task.Delay(300);

        var width = await WaitForAnotherAsync("Math.round(canvas.getBoundingClientRect().width)");
        Assert.That(int.Parse(width, CultureInfo.InvariantCulture), Is.InRange(80, 250));
    }

    [Test]
    public async Task AFittedWindow_WithNoPlace_LiesOverTheWholePage()
    {
        await _page.EvaluateAsync("document.querySelectorAll('.small').forEach(place => place.remove())");
        await _page.EvaluateAsync("window.openAnother()");

        Assert.That(await WaitForAnotherAsync("canvas.getBoundingClientRect().height === innerHeight", "body"),
            Is.EqualTo("true"));
    }

    // Torn off, a pane is in a window of its own size, which goes with the mouse; let go of over the middle, it is back.
    [Test]
    public async Task APaneTornOff_FloatsOverThePage_AndIsDockedBack()
    {
        await _page.ClickAsync(Middle, Entry);
        await _page.EvaluateAsync("""
            document.getElementById('beside').style.cssText =
                'position:fixed;left:0;top:0;width:480px;height:300px;z-index:1';
            """);
        await _page.EvaluateAsync("window.openDock()");
        await WaitForAnotherAsync("canvas.width");
        await Task.Delay(300);

        await DragAsync(125, 18, 400, 200);
        var corner = await WaitForAnotherAsync("Math.round(canvas.getBoundingClientRect().left)", "body");
        await CarryAsync(400, 200, 460, 230);
        var isWhole = await WaitForAnotherAsync("canvas.getBoundingClientRect().width === innerWidth", "body");
        var carried = await WaitForAnotherAsync("Math.round(canvas.getBoundingClientRect().left)", "body");
        await CarryAsync(460, 230, 240, 160);
        await _page.ReleaseMouseAsync(240, 160);

        Assert.That(isWhole, Is.EqualTo("false"));
        Assert.That(int.Parse(carried) - int.Parse(corner), Is.EqualTo(60).Within(1));
        await UntilAsync(async () => await _page.EvaluateAsync(
            "[...document.querySelectorAll('body > canvas')].every(canvas => canvas.style.visibility === 'hidden')")
            == bool.TrueString, "the pane is not docked back");
    }

    [Test]
    public async Task APaneThatMayNotFloat_GoesBackWhereItStood_OrIsDockedWhereItMayBe()
    {
        var folder = TestContext.CurrentContext.WorkDirectory;
        var (stood, back, docked) = (Path.Combine(folder, "PaneStood.png"), Path.Combine(folder, "PaneBack.png"),
            Path.Combine(folder, "PaneDocked.png"));
        await _page.ClickAsync(Middle, Entry);
        await _page.EvaluateAsync("""
            document.getElementById('beside').style.cssText =
                'position:fixed;left:0;top:0;width:480px;height:300px;z-index:1';
            """);
        await _page.EvaluateAsync("window.openDock()");
        await WaitForAnotherAsync("canvas.width");
        await Task.Delay(300);
        await _page.ClickAsync(Fuel, 18);
        await TakeAsync(stood);

        await DragAsync(Fuel, 18, 640, 250);
        var carried = await WaitForAnotherAsync("canvas.width", "body");
        await _page.ReleaseMouseAsync(640, 250);
        Assert.That(carried, Is.Not.Null, "the pane is not carried");
        await UntilCarriedAwayAsync();
        await TakeAsync(back);
        Assert.That(SandboxPage.CountDifferent(stood, back, Width, Height), Is.LessThan(MostDifferent), $"{stood}, {back}");

        await DragAsync(Fuel, 18, 190, 160);
        await _page.ReleaseMouseAsync(190, 160);
        await UntilCarriedAwayAsync();
        await TakeAsync(docked);
        Assert.That(SandboxPage.CountDifferent(stood, docked, Width, Height), Is.GreaterThan(MostDifferent), $"{stood}, {docked}");
    }

    private Task UntilCarriedAwayAsync() => UntilAsync(async () => await _page.EvaluateAsync(
        "[...document.querySelectorAll('body > canvas')].every(canvas => canvas.style.visibility === 'hidden')")
        == bool.TrueString, "the pane is still over the page");

    private async Task TakeAsync(string file)
    {
        await _page.MoveMouseAsync(700, 600);
        await Task.Delay(500);
        await File.WriteAllBytesAsync(file, await _page.TakePictureAsync(0, 0, Width, Height));
    }

    // A canvas that gets another size is empty until it is drawn again: carried, a window of such flickers.
    [Test]
    public async Task APaneCarried_StaysAsLargeAsItIs()
    {
        await _page.ClickAsync(Middle, Entry);
        await _page.EvaluateAsync("""
            document.getElementById('beside').style.cssText =
                'position:fixed;left:0;top:0;width:480px;height:300px;z-index:1;zoom:1.07';
            """);
        await _page.EvaluateAsync("window.openDock()");
        await WaitForAnotherAsync("canvas.width");
        await Task.Delay(300);

        await DragAsync(130, 19, 400.3, 200.6);
        await WaitForAnotherAsync("canvas.width", "body");
        await _page.EvaluateAsync("""
            window.sized = 0;
            new MutationObserver(changes => window.sized += changes.length).observe(
                document.querySelector('body > canvas'), { attributeFilter: ['width', 'height'] });
            """);
        await CarryAsync(400.3, 200.6, 463.7, 233.9);
        await CarryAsync(463.7, 233.9, 420.5, 215.2);
        await Task.Delay(300);
        var sized = await _page.EvaluateAsync("String(window.sized)");
        await _page.ReleaseMouseAsync(420.5, 215.2);

        Assert.That(sized, Is.EqualTo("0"));
    }

    private async Task DragAsync(double x, double y, double toX, double toY)
    {
        await _page.MoveMouseAsync(x, y);
        await _page.PressMouseAsync(x, y);
        await CarryAsync(x, y, toX, toY);
        await Task.Delay(500);
    }

    private async Task CarryAsync(double x, double y, double toX, double toY)
    {
        for (var step = 1; step <= 10; step++)
        {
            await _page.MoveMouseAsync(x + (toX - x) * step / 10, y + (toY - y) * step / 10, 1);
            await Task.Delay(30);
        }
    }

    [Test]
    public async Task TheSplashWindow_IsShown_UntilTheWorkIsDone()
    {
        await _page.EvaluateAsync("document.getElementById('beside').dataset.adamantiumWindow = 'SplashWindow'");
        await _page.ClickAsync(Middle, Entry);
        await _page.EvaluateAsync("window.showSplash(500)");

        Assert.That(await WaitForAnotherAsync("canvas.parentElement.id"), Is.EqualTo("beside"));
        await UntilAsync(async () => await _page.EvaluateAsync("document.querySelector('#beside > canvas') === null")
            == bool.TrueString, "the splash window has not gone");
    }

    private async Task<string> WaitForAnotherAsync(string asked, string where = ".small")
    {
        for (var tries = 0; tries < 200; tries++)
        {
            await Task.Delay(50);
            var told = await _page.EvaluateAsync($$"""
                (canvas => canvas?.style.visibility === 'visible' ? String({{asked}}) : '')(
                    document.querySelector('{{where}} > canvas'))
                """);
            if (!string.IsNullOrEmpty(told)) return told;
        }

        return null;
    }

    // As the menu's Paste does: no press of the keys to hand the text with.
    [Test]
    public async Task Pasting_AsksTheBrowser_WhereItHandsNothing()
    {
        await PutInClipboardAsync("Soyuz");
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("Vostok ");
        await PressPasteKeysAsync(null);

        await ShowsAsync(flight => flight.Rocket = "Vostok Soyuz");
    }

    private async Task PutInClipboardAsync(string text)
    {
        await _page.EvaluateAsync($$"""
            window.copied = '{{text}}';
            Object.defineProperty(navigator, 'clipboard', { configurable: true, value: {
                writeText: async text => { window.copied = text; },
                readText: async () => window.copied
            } });
            """);
    }

    private Task PressPasteKeysAsync(string handed) => _page.EvaluateAsync($$"""
        {
            const field = document.activeElement;
            const key = { key: 'v', code: 'KeyV', ctrlKey: true, bubbles: true, cancelable: true };
            field.dispatchEvent(new KeyboardEvent('keydown', key));
            const handed = {{(handed == null ? "null" : $"'{handed}'")}};
            if (handed !== null) {
                const clipboardData = new DataTransfer();
                clipboardData.setData('text/plain', handed);
                field.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true }));
            }

            field.dispatchEvent(new KeyboardEvent('keyup', key));
        }
        """);

    [Test]
    public async Task Text_IsSelected_ByAMouseThatLeavesTheWindow()
    {
        await _page.ClickAsync(Middle, Entry);
        await TypeAsync("Vostok");
        await _page.PressMouseAsync(200, Entry);
        for (var x = 160; x >= 0; x -= 40) await _page.MoveMouseAsync(x, Entry, 1);
        await _page.MoveMouseAsync(600, 340, 1);
        await _page.MoveMouseAsync(0, 5, 1);
        await _page.ReleaseMouseAsync(0, 5);
        await TypeAsync("Soyuz");

        await ShowsAsync(flight => flight.Rocket = "Soyuz");
    }

    [Test]
    public async Task Text_IsPutTogether_ByAnInputMethod()
    {
        await _page.ClickAsync(Middle, Entry);
        await _page.ComposeAsync("n");
        await _page.ComposeAsync("né");
        await _page.InsertTextAsync("née");
        await TypeAsync(" 1");

        await ShowsAsync(flight => flight.Rocket = "née 1");
    }

    [Test]
    public async Task AWheel_ScrollsTheList_AndThePageAtItsEnd()
    {
        await _page.MoveMouseAsync(List, ListMiddle);
        for (var turn = 0; turn < 12; turn++)
        {
            await _page.TurnWheelAsync(List, ListMiddle, 100);
        }

        await _page.TurnWheelAsync(List, ListMiddle, -100);
        Assert.That(await ReadScrollAsync(), Is.Zero, "the list has where to go");
        await _page.TurnWheelAsync(List, ListMiddle, 1000);
        await ShowsAsync(_ => { }, "the list is at its end", ScrollToEnd);

        await _page.TurnWheelAsync(List, ListMiddle, 200);
        await UntilAsync(async () => await ReadScrollAsync() > 0, "the page did not scroll");
    }

    [Test]
    public async Task AFinger_ScrollsTheList_AndThePageBesideIt()
    {
        for (var time = 0; time < 5; time++)
        {
            await _page.SwipeAsync(List, Top + 250, List, Top + 50);
        }

        Assert.That(await ReadScrollAsync(), Is.Zero, "the finger was the list's");
        await ShowsAsync(_ => { }, "the list is at its end", ScrollToEnd);

        await _page.SwipeAsync(Middle, Top + 280, Middle, Top + 80);
        await UntilAsync(async () => await ReadScrollAsync() > 0, "the page did not scroll");
    }

    [Test]
    public async Task AFinger_ClicksAButton()
    {
        await _page.SwipeAsync(60, AddStage, 60, AddStage);

        await ShowsAsync(flight => flight.Stages = 1);
    }

    [Test]
    public async Task AFinger_PutsTheCaretInAnEntry()
    {
        await _page.SwipeAsync(Middle, Entry, Middle, Entry);
        await TypeAsync("Zenit");

        await ShowsAsync(flight => flight.Rocket = "Zenit");
    }

    [Test]
    public void OneStageMore_IsSeenAsAnotherPicture()
    {
        var (one, two) = (Draw("one", new FlightViewModel { Stages = 1 }), Draw("two", new FlightViewModel { Stages = 2 }));

        Assert.That(SandboxPage.CountDifferent(one, two, Width, Height), Is.GreaterThan(MostDifferent));
    }

    [Test]
    public async Task Tab_GoesThroughTheWindow_AndOnToThePage()
    {
        await _page.EvaluateAsync("document.getElementById('before').focus()");
        await TabAsync();
        await TypeAsync("Proton");
        await TabAsync();
        await _page.PressKeyAsync("Space", " ", 32, " ");
        await TabAsync();
        await _page.PressKeyAsync("Space", " ", 32, " ");
        await TabAsync();
        await _page.PressKeyAsync("ArrowDown", "ArrowDown", 40);
        await _page.PressKeyAsync("ArrowDown", "ArrowDown", 40);
        await TabAsync();
        Assert.That(await ReadFocusAsync(), Is.EqualTo("after"));

        await ShowsAsync(flight =>
        {
            flight.Rocket = "Proton";
            flight.Stages = 1;
            flight.HasCrew = true;
            flight.Destination = "Venus";
        });
    }

    // The window pressed there has the keyboard, and shows it at no element: Tab starts at the first one.
    [Test]
    public async Task TabAfterAClickWhereNothingIs_ComesToTheFirstElement()
    {
        await _page.ClickAsync(Middle, Top + 290);
        await TabAsync();
        await TypeAsync("Proton");

        await ShowsAsync(flight => flight.Rocket = "Proton");

        // Away and pressed there again: back where the keyboard was, as in a window come back to.
        await _page.EvaluateAsync("document.getElementById('after').focus()");
        await _page.ClickAsync(Middle, Top + 290);
        await TabAsync();
        await _page.PressKeyAsync("Space", " ", 32, " ");
        await _page.EvaluateAsync("document.getElementById('after').focus()");

        await ShowsAsync(flight =>
        {
            flight.Rocket = "Proton";
            flight.Stages = 1;
        });
    }

    // A tab away and back inside the window puts the ring on the same row.
    [Test]
    public async Task WhereTabComesInFromThePage_ThereIsARing_AsInsideTheWindow()
    {
        var folder = TestContext.CurrentContext.WorkDirectory;
        var (first, back) = (Path.Combine(folder, "RingFromThePage.png"), Path.Combine(folder, "RingInside.png"));
        await _page.MoveMouseAsync(700, 600);
        await _page.EvaluateAsync("document.getElementById('after').focus()");
        await TabAsync(PageKeys.Shift);
        await Task.Delay(500);
        await File.WriteAllBytesAsync(first, await _page.TakePictureAsync(0, Top, Width, Height));

        await TabAsync(PageKeys.Shift);
        await Task.Delay(500);
        await File.WriteAllBytesAsync(back, await _page.TakePictureAsync(0, Top, Width, Height));
        Assert.That(SandboxPage.CountDifferent(first, back, Width, Height), Is.GreaterThan(MostDifferent),
            $"it leaves the row: {first}, {back}");

        await TabAsync();
        await UntilAsync(async () =>
        {
            await File.WriteAllBytesAsync(back, await _page.TakePictureAsync(0, Top, Width, Height));
            return SandboxPage.CountDifferent(first, back, Width, Height) < MostDifferent;
        }, $"the ring is not the same: {first}, {back}");
    }

    [Test]
    public async Task ShiftTab_ComesIntoTheWindow_FromItsEnd()
    {
        await _page.EvaluateAsync("document.getElementById('after').focus()");
        await TabAsync(PageKeys.Shift);
        await _page.PressKeyAsync("Home", "Home", 36);
        await TabAsync(PageKeys.Shift);
        await _page.PressKeyAsync("Space", " ", 32, " ");
        await TabAsync(PageKeys.Shift);
        await TabAsync(PageKeys.Shift);
        await TypeAsync("Angara");
        await TabAsync(PageKeys.Shift);
        Assert.That(await ReadFocusAsync(), Is.EqualTo("before"));

        await ShowsAsync(flight =>
        {
            flight.Rocket = "Angara";
            flight.HasCrew = true;
            flight.Destination = "Mercury";
        });
    }

    [Test]
    public async Task AKeyNoElementTakes_IsLeftToThePage()
    {
        await _page.EvaluateAsync("""
                                  window.left = [];
                                  addEventListener('keydown', event => window.left.push(event.key));
                                  """);
        await _page.ClickAsync(60, AddStage);
        await _page.PressKeyAsync("F9", "F9", 120);
        await _page.PressKeyAsync("Space", " ", 32, " ");
        await _page.PressKeyAsync("F8", "F8", 119);

        Assert.That(await _page.EvaluateAsync("window.left.join()"), Is.EqualTo("F9,F8"));
        await ShowsAsync(flight => flight.Stages = 2);
    }

    [Test]
    public async Task TheCursor_IsTheElements()
    {
        await _page.MoveMouseAsync(60, AddStage);
        await UntilAsync(async () => await ReadCursorAsync() == "pointer", "no hand over the button");

        await _page.MoveMouseAsync(200, AddStage);
        await UntilAsync(async () => await ReadCursorAsync() == "default", "no arrow beside the button");
    }

    [Test]
    public async Task AWindowThePageZooms_IsClicked_WhereItShowsTheButton()
    {
        const double zoom = 1.5;
        await ZoomAsync(zoom);
        await _page.ClickAsync(60 * zoom, Top + (AddStage - Top) * zoom);
        await _page.ClickAsync(40 * zoom, Top + (Crew - Top) * zoom);
        await ZoomAsync(1);

        await ShowsAsync(flight =>
        {
            flight.Stages = 1;
            flight.HasCrew = true;
        });

        Task ZoomAsync(double zoomed) => _page.EvaluateAsync($$"""
            {
                const canvas = document.querySelector('canvas');
                canvas.parentElement.style.width = '{{Width * zoomed}}px';
                canvas.parentElement.style.height = '{{Height * zoomed}}px';
                canvas.style.zoom = {{zoomed.ToString(CultureInfo.InvariantCulture)}};
            }
            """);
    }

    [Test]
    public async Task TheThemesOwnPictures_AreDrawn_OnceTheThemeIsChangedAndBack()
    {
        const int themesTop = 2 * Top + 3 * Height;
        var folder = TestContext.CurrentContext.WorkDirectory;
        var (expected, seen) = (Path.Combine(folder, "Themes.vulkan.png"), Path.Combine(folder, "Themes.webgpu.png"));
        using (var picture = SandboxPage.Desktop.Draw<ThemesWindow>(Width, Height))
        {
            picture.Save(expected, ImageFileType.Png);
        }

        await _page.EvaluateAsync($"scrollTo(0, {themesTop})");
        await UntilAsync(async () => await CountDifferentAsync() < MostDifferent, "the window has not started");
        await _page.ClickAsync(60, 40);
        await UntilAsync(async () => await CountDifferentAsync() > MostDifferent, "the theme has not changed");
        await Task.Delay(500);
        await _page.ClickAsync(60, 40);
        await _page.MoveMouseAsync(700, 600);

        await UntilAsync(async () => await CountDifferentAsync() < MostDifferent,
            $"the window looks different: {expected}, {seen}");

        async Task<int> CountDifferentAsync()
        {
            await File.WriteAllBytesAsync(seen, await _page.TakePictureAsync(0, themesTop, Width, Height));
            return SandboxPage.CountDifferent(expected, seen, Width, Height);
        }
    }

    private static void ScrollToEnd(FlightWindow window) =>
        window.GetVisualDescendants().OfType<ListBox>().Single().GetVisualDescendants().OfType<ScrollViewer>().First()
            .SetScrollOffset(new Vector2<double>(0, 10_000));

    private Task TabAsync(PageKeys held = PageKeys.None) => _page.PressKeyAsync("Tab", "Tab", 9, held: held);

    private async Task TypeAsync(string text)
    {
        foreach (var letter in text)
        {
            var typed = letter.ToString();
            var code = char.IsDigit(letter) ? $"Digit{letter}" : letter == ' ' ? "Space" : $"Key{char.ToUpper(letter)}";
            await _page.PressKeyAsync(code, typed, char.ToUpper(letter), typed,
                char.IsUpper(letter) ? PageKeys.Shift : PageKeys.None);
        }
    }

    private async Task<double> ReadScrollAsync() => double.Parse(await _page.EvaluateAsync("Math.round(scrollY)"));

    private Task<string> ReadFocusAsync() => _page.EvaluateAsync("document.activeElement.id");

    private Task<string> ReadCursorAsync() => _page.EvaluateAsync("document.querySelector('canvas').style.cursor");

    private static string Draw(string name, FlightViewModel flight, Action<FlightWindow> arrange = null)
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{name}.vulkan.png");
        using var picture = SandboxPage.Desktop.Draw(Width, Height, window => window.DataContext = flight, arrange);
        picture.Save(path, ImageFileType.Png);
        return path;
    }

    private async Task ShowsAsync(Action<FlightViewModel> flown, string otherwise = "the window looks different",
        Action<FlightWindow> arrange = null)
    {
        var name = TestContext.CurrentContext.Test.Name;
        var seen = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{name}.webgpu.png");
        var flight = new FlightViewModel();
        flown(flight);
        var expected = Draw(name, flight, arrange);

        // The mouse and the focus out of the window: neither is in the desktop's.
        await _page.MoveMouseAsync(700, 600);
        await _page.PressKeyAsync("Escape", "Escape", 27);
        var different = 0;
        await UntilAsync(async () =>
        {
            SandboxPage.SkipWithoutWebGpu(await _page.EvaluateAsync("(window.errors ?? []).join('\\n')"));
            await File.WriteAllBytesAsync(seen, await _page.TakePictureAsync(0, Top, Width, Height));
            different = SandboxPage.CountDifferent(expected, seen, Width, Height);
            return different < MostDifferent;
        }, $"{otherwise}: {expected}, {seen}");
        TestContext.Progress.WriteLine($"{name}: {different} pixels differ");
    }

    private static async Task UntilAsync(Func<Task<bool>> isSo, string otherwise)
    {
        var deadline = Environment.TickCount64 + 20_000;
        while (!await isSo())
        {
            if (Environment.TickCount64 > deadline) Assert.Fail(otherwise);
            await Task.Delay(200);
        }
    }
}
