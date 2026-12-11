using System.Collections.Generic;
using System.Linq;
using Adamantium.UI.Generators.Scenarios;
using NUnit.Framework;

namespace Adamantium.XamlTests;

/// <summary>
/// A scenario file becomes an NUnit test on the automation library: each step a call of the typed API with the line it
/// was written on, and a file the schema refuses, a broken selector path or a step that cannot run a build error at its
/// line.
/// </summary>
[TestFixture]
public class ScenarioGeneratorTests
{
    private const string Header = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Scenario xmlns=\"http://adamantium/automation/scenario\"";

    private static ScenarioFile Read(string steps, string attributes = "", string file = "Save") =>
        ScenarioTranslator.Read(AumlCodegenHarness.PathOf($"Scenarios/{file}.ascenario"), $"{Header}{attributes}>\n{steps}\n</Scenario>");

    private static GeneratedProject Generate(IReadOnlyDictionary<string, string> files, string application = "App") =>
        AumlCodegenHarness.Project(files, application == null ? null : new Dictionary<string, string> { ["AdamantiumScenarioApplication"] = application });

    // The launch options a generated test starts its application with.
    private static string Launch(GeneratedProject project, string test) =>
        project.Source[project.Source.IndexOf($"Task {test}()", System.StringComparison.Ordinal)..]
            .Split("LaunchOptions", 2)[1].Split(';', 2)[0];

    [Test]
    public void AStep_CallsTheTypedApi_WithTheLineItWasWrittenOn()
    {
        var scenario = Read("  <Invoke Target=\"id=Save\" />\n  <Expect Target=\"id=Status\" Name=\"Saved.\" ScaleX=\"1\" />");

        Assert.Multiple(() =>
        {
            Assert.That(scenario.Problems, Is.Empty);
            Assert.That(scenario.Steps[0], Is.EqualTo(
                $"#line 3 \"{AumlCodegenHarness.PathOf("Scenarios/Save.ascenario")}\"\n" +
                "await session.Find(global::Adamantium.UI.Automation.By.Id(\"Save\")).InvokeAsync();"));
            Assert.That(scenario.Steps[1], Does.StartWith("#line 4 ")
                .And.Contain("Expectation(\"name\", \"Saved.\")")
                .And.Contain("Expectation(\"ScaleX\", \"1\")"));
        });
    }

    [Test]
    public void ASelectorPath_IsWrittenAsItsSteps_AtBuild()
    {
        var scenario = Read("  <Invoke Target='id=Shell>type=Button,name=\"Cut, out\"[-1]/next' />");

        Assert.That(scenario.Steps[0], Does.EndWith(
            "await session.Find(global::Adamantium.UI.Automation.By.Id(\"Shell\"))" +
            ".Child(global::Adamantium.UI.Automation.By.Type(global::Adamantium.UI.Core.Automation.AutomationControlType.Button)" +
            ".And(global::Adamantium.UI.Automation.By.Name(\"Cut, out\")).At(-1)).Next().InvokeAsync();"));
    }

    [Test]
    public void AStepThatMayLeaveErrors_AllowsThemForItselfAlone()
    {
        var scenario = Read("  <Invoke Target=\"id=Save\" AllowErrors=\"true\" />");

        Assert.That(scenario.Steps[0].Split('\n').Where(line => !line.StartsWith("#line")),
            Is.EqualTo(new[] { "session.AllowErrors = true;", "await session.Find(global::Adamantium.UI.Automation.By.Id(\"Save\")).InvokeAsync();", "session.AllowErrors = false;" }));
    }

    // Absent checks once; given a timeout, it waits until nothing matches - what goes only once work is done.
    [Test]
    public void Absent_ChecksOnce_OrWithATimeout_WaitsForItToGo()
    {
        var scenario = Read("  <Absent Target=\"id=Save\" />\n  <Absent Target=\"id=Save\" Timeout=\"5s\" />");

        Assert.Multiple(() =>
        {
            Assert.That(scenario.Problems, Is.Empty);
            Assert.That(scenario.Steps[0], Does.EndWith(".ExpectAbsentAsync();"));
            Assert.That(scenario.Steps[1], Does.Contain(".WaitForAbsentAsync(").And.Not.Contain("ExpectAbsentAsync"));
        });
    }

    // A hover over the middle, a point, or a character of the text - as a hand rests the pointer on a word.
    [Test]
    public void AHover_GoesOverTheMiddle_APoint_OrACharacter()
    {
        var scenario = Read("  <Hover Target=\"id=Code\" />\n  <Hover Target=\"id=Code\" At=\"4,6\" />\n" +
                            "  <Hover Target=\"id=Code\" Character=\"30:13\" />");

        Assert.Multiple(() =>
        {
            Assert.That(scenario.Problems, Is.Empty);
            Assert.That(scenario.Steps[0], Does.EndWith(".HoverAsync();"));
            Assert.That(scenario.Steps[1], Does.EndWith(".HoverAsync(4, 6);"));
            Assert.That(scenario.Steps[2], Does.EndWith(".HoverTextAsync(30, 13);"));
        });
    }

    // A click and a double click in the middle or at a point.
    [Test]
    public void AClickAndADoubleClick_GoToTheMiddle_OrAPoint()
    {
        var scenario = Read("  <Click Target=\"id=Video\" />\n  <Click Target=\"id=Video\" At=\"40,20\" />\n" +
                            "  <DoubleClick Target=\"id=Video\" />\n  <DoubleClick Target=\"id=Video\" At=\"250,120\" />");

        Assert.Multiple(() =>
        {
            Assert.That(scenario.Problems, Is.Empty);
            Assert.That(scenario.Steps[0], Does.EndWith(".ClickAsync();"));
            Assert.That(scenario.Steps[1], Does.EndWith(".ClickAsync(40, 20);"));
            Assert.That(scenario.Steps[2], Does.EndWith(".DoubleClickAsync();"));
            Assert.That(scenario.Steps[3], Does.EndWith(".DoubleClickAsync(250, 120);"));
        });
    }

    [Test]
    public void ADrag_IsTheLeftButtons_UnlessToldTheMiddleOne()
    {
        var scenario = Read("  <Drag Target=\"id=Video\" From=\"1,2\" To=\"3,4\" />\n" +
                            "  <Drag Target=\"id=Video\" From=\"1,2\" To=\"3,4\" Middle=\"true\" />");

        Assert.Multiple(() =>
        {
            Assert.That(scenario.Problems, Is.Empty);
            Assert.That(scenario.Steps[0], Does.EndWith(".DragAsync(1, 2, 3, 4);"));
            Assert.That(scenario.Steps[1], Does.EndWith(".DragAsync(1, 2, 3, 4, middle: true);"));
        });
    }

    [Test]
    public void APenDrawnHarderAlongTheStroke_PressesFromOneToTheOther()
    {
        var scenario = Read("  <Pen Target=\"id=Canvas\" Gesture=\"Drag\" From=\"400,150\" To=\"700,150\" Pressure=\"0.2..1\" />");

        Assert.That(scenario.Steps[0], Does.Contain(".PenDragAsync(400, 150, 700, 150, 0.2f, 1f, barrel: false, eraser: false, throughSystem: false)"));
    }

    [Test]
    public void AHoldThatSlidesTo_AnotherElement_HoldsThenSlides()
    {
        var scenario = Read("  <Touch Target=\"id=Language\" Gesture=\"Hold\" SlideTo=\"id=Languages/name=English\" />\n"
                            + "  <Pen Target=\"id=Language\" Gesture=\"Hold\" SlideTo=\"id=Languages/name=English\" Pressure=\"0.7\" />");

        Assert.Multiple(() =>
        {
            Assert.That(scenario.Problems, Is.Empty);
            Assert.That(scenario.Steps[0], Does.Contain(".HoldAndSlideToAsync("));
            Assert.That(scenario.Steps[1], Does.Contain(".PenHoldAndSlideToAsync(").And.Contain("0.7f"));
        });
    }

    [TestCase("  <Touch Target=\"id=Language\" Gesture=\"Tap\" SlideTo=\"id=English\" />", "AUS005")]
    [TestCase("  <Touch Target=\"id=Language\" Gesture=\"Hold\" ThroughSystem=\"true\" SlideTo=\"id=English\" />", "AUS005")]
    [TestCase("  <Pen Target=\"id=Language\" Gesture=\"Hold\" Barrel=\"true\" SlideTo=\"id=English\" />", "AUS006")]
    public void ASlide_IsForASimulatedHoldOnly_AndAHeldPenStillTakesNoButtons(string step, string problem) =>
        Assert.That(Read(step).Problems.Single().Id, Is.EqualTo(problem));

    [Test]
    public void TheName_IsTheFilesUnlessGiven_AndHasToBeAnIdentifier()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Read("  <WaitIdle />").Name, Is.EqualTo("Save"));
            Assert.That(Read("  <WaitIdle />", " Name=\"SaveAs\"").Name, Is.EqualTo("SaveAs"));
            Assert.That(Read("  <WaitIdle />", file: "Save as").Problems.Single().Id, Is.EqualTo("AUS003"));
            Assert.That(Read("  <WaitIdle />", file: "class").Problems.Single().Id, Is.EqualTo("AUS003"));
            Assert.That(Read("  <WaitIdle />", " Name=\"ToString\"").Problems.Single().Id, Is.EqualTo("AUS003"));
        });
    }

    [Test]
    public void AFileOutsideTheScenarioNamespace_IsRefused_NotSkipped()
    {
        var scenario = ScenarioTranslator.Read(AumlCodegenHarness.PathOf("Scenarios/Save.ascenario"), "<Scenario>\n  <Set Target=\"id=Notes\" />\n</Scenario>");

        Assert.That(scenario.Problems.Select(problem => (problem.Id, problem.Line)), Is.EqualTo(new[] { ("AUS002", 1) }));
    }

    [TestCase("  <Invoke Target=\"id=Save\" />\n  <Press Target=\"id=Save\" />", "AUS002", 4)]
    [TestCase("  <Move Target=\"id=Save\" By=\"1,a\" />", "AUS002", 3)]
    [TestCase("  <Invoke Target=\"id=Save\" />\n  <Invoke Target=\"id=Save/\" />", "AUS004", 4)]
    [TestCase("  <Touch Target=\"id=Canvas\" Gesture=\"Drag\" />", "AUS005", 3)]
    [TestCase("  <Touch Target=\"id=Canvas\" Gesture=\"Tap\" From=\"1,1\" />", "AUS005", 3)]
    [TestCase("  <Pen Target=\"id=Canvas\" Gesture=\"Hold\" Barrel=\"true\" />", "AUS006", 3)]
    [TestCase("  <Expect Target=\"id=Status\" />", "AUS007", 3)]
    [TestCase("  <Invoke Target=\"id=Save\">", "AUS001", 4)]
    [TestCase("  <Zoom Target=\"id=Canvas\" Percent=\"INF\" />", "AUS002", 3)]
    [TestCase("  <Caret Target=\"id=Notes\" At=\"99999999999\" />", "AUS002", 3)]
    [TestCase("  <Expect Target=\"id=Status\" Name=\"Saved.\" Timeout=\"5s\" />", "AUS005", 3)]
    [TestCase("  <Wait Target=\"id=Status\" Name=\"Saved.\" AllowErrors=\"true\" />", "AUS005", 3)]
    [TestCase("  <Touches Gesture=\"Tap\" By=\"0,80\"><Finger Target=\"id=A\" /></Touches>", "AUS005", 3)]
    public void WhatCannotRun_IsAProblemAtItsLine(string steps, string id, int line)
    {
        var problem = Read(steps).Problems.First();

        Assert.That((problem.Id, problem.Line), Is.EqualTo((id, line)), problem.Message);
    }

    [Test]
    public void AScenario_BecomesATestOfTheScenariosFixture_ThatCompiles()
    {
        var project = Generate(new Dictionary<string, string>
        {
            ["Scenarios/Save.ascenario"] = $"{Header} Description=\"Saving says so.\">\n  <Invoke Target=\"id=Save\" />\n</Scenario>",
            ["Scenarios/SaveBySystem.ascenario"] = $"{Header} Explicit=\"Real input.\">\n  <Invoke Target=\"id=Save\" />\n</Scenario>"
        });

        Assert.Multiple(() =>
        {
            Assert.That(project.Errors, Is.Empty, AumlCodegenHarness.Errors(project.Errors));
            Assert.That(project.Source, Does.Contain("[global::NUnit.Framework.Category(\"Scenario\")]")
                .And.Contain("[global::NUnit.Framework.Description(\"Saving says so.\")]")
                .And.Contain("public async global::System.Threading.Tasks.Task Save()")
                .And.Contain("AutomationSession.LaunchAsync(")
                .And.Contain("GetEnvironmentVariable(\"ADAM_SCENARIO_PIPE\")")
                .And.Contain("AutomationSession.AttachAsync(running)")
                .And.Contain("session.CloseWindowsOpenedFromNowAsync()")                .And.Contain("? \"App.exe\" : \"App\"")
                .And.Contain("FreshData = true")
                .And.Contain("[global::NUnit.Framework.Explicit(\"Real input.\")]"));
        });
    }

    // A step through the system's own pointer reaches only the desktop someone sees: a scenario run by name with one
    // starts the application there; every other one where nobody sees it - one with such a step in the ordinary run
    // too, so no ordinary run shows over someone's work.
    [Test]
    public void AScenarioByNameThroughTheSystemsPointer_StartsOnTheDesktop_AnyOtherWhereNobodySeesIt()
    {
        const string bySystem = "  <Invoke Target=\"id=Open\" />\n  <Touch Target=\"id=Save\" Gesture=\"Tap\" ThroughSystem=\"true\" />";
        var project = Generate(new Dictionary<string, string>
        {
            ["Scenarios/Plain.ascenario"] = $"{Header}>\n  <Touch Target=\"id=Save\" Gesture=\"Tap\" />\n</Scenario>",
            ["Scenarios/BySystem.ascenario"] = $"{Header} Explicit=\"Real input.\">\n{bySystem}\n</Scenario>",
            ["Scenarios/BySystemWithTheRest.ascenario"] = $"{Header}>\n{bySystem}\n</Scenario>"
        });

        Assert.Multiple(() =>
        {
            Assert.That(project.Errors, Is.Empty, AumlCodegenHarness.Errors(project.Errors));
            Assert.That(Launch(project, "Plain"), Does.Contain("VirtualDisplay = true"));
            Assert.That(Launch(project, "BySystem"), Does.Contain("VirtualDisplay = false"));
            Assert.That(Launch(project, "BySystemWithTheRest"), Does.Contain("VirtualDisplay = true"));
        });
    }

    // What the system gives only on the desktop someone sees - Windows' typing suggestions: a scenario asks for it, and
    // a test run by name starts there; in the ordinary run it starts where nobody sees it.
    [Test]
    public void AScenarioByNameAskingForTheVisibleDesktop_StartsThere_InTheOrdinaryRunWhereNobodySeesIt()
    {
        const string steps = "  <Invoke Target=\"id=Open\" />";
        var project = Generate(new Dictionary<string, string>
        {
            ["Scenarios/Shown.ascenario"] = $"{Header} Visible=\"true\" Explicit=\"Typing suggestions.\">\n{steps}\n</Scenario>",
            ["Scenarios/NotShown.ascenario"] = $"{Header} Visible=\"false\" Explicit=\"By name.\">\n{steps}\n</Scenario>",
            ["Scenarios/WithTheRest.ascenario"] = $"{Header} Visible=\"true\">\n{steps}\n</Scenario>",
            ["Scenarios/NotShownWithTheRest.ascenario"] = $"{Header} Visible=\"false\">\n{steps}\n</Scenario>",
            ["Scenarios/WithTheRestAndABadStep.ascenario"] = $"{Header} Visible=\"1\">\n  <Expect Target=\"id=Save\" />\n</Scenario>",
            ["Scenarios/Wrong.ascenario"] = $"{Header} Visible=\"maybe\" Explicit=\"By name.\">\n{steps}\n</Scenario>"
        });
        string FileOf(Microsoft.CodeAnalysis.Diagnostic error) => System.IO.Path.GetFileName(error.Location.GetMappedLineSpan().Path);

        Assert.Multiple(() =>
        {
            Assert.That(project.Errors.Select(error => $"{error.Id} {FileOf(error)}"),
                Is.EquivalentTo(new[]
                {
                    "AUS011 WithTheRest.ascenario", "AUS011 WithTheRestAndABadStep.ascenario",
                    "AUS007 WithTheRestAndABadStep.ascenario", "AUS002 Wrong.ascenario",
                }),
                "asked for in the ordinary run it would do nothing, said beside a step's error too; no yes or no is the schema's error");
            Assert.That(Launch(project, "Shown"), Does.Contain("VirtualDisplay = false"));
            Assert.That(Launch(project, "NotShown"), Does.Contain("VirtualDisplay = true"));
            Assert.That(Launch(project, "NotShownWithTheRest"), Does.Contain("VirtualDisplay = true"));
        });
    }

    // A ThroughSystem that is no yes or no is the scenario's error, in its file; the others still become tests.
    [Test]
    public void AThroughSystemThatIsNoYesOrNo_IsAnError_AndTheOtherScenariosStillBecomeTests()
    {
        var project = Generate(new Dictionary<string, string>
        {
            ["Scenarios/Plain.ascenario"] = $"{Header}>\n  <Invoke Target=\"id=Save\" />\n</Scenario>",
            ["Scenarios/Wrong.ascenario"] = $"{Header}>\n  <Touch Target=\"id=Save\" Gesture=\"Tap\" ThroughSystem=\"maybe\" />\n</Scenario>"
        });

        Assert.Multiple(() =>
        {
            Assert.That(project.Errors.Where(e => e.Id == "AUS002").Select(e => System.IO.Path.GetFileName(e.Location.GetMappedLineSpan().Path)),
                Is.EqualTo(new[] { "Wrong.ascenario" }));
            Assert.That(project.Source, Does.Contain("public async global::System.Threading.Tasks.Task Plain()"));
        });
    }

    [Test]
    public void AScenarioForSomeSystems_RunsOnlyOnThem_OnAVirtualMonitor()
    {
        var project = Generate(new Dictionary<string, string>
        {
            ["Scenarios/Folders.ascenario"] = $"{Header} Platforms=\"Linux MacOS\">\n  <Invoke Target=\"id=Save\" />\n</Scenario>",
            ["Scenarios/Wrong.ascenario"] = $"{Header} Platforms=\"Amiga\">\n  <Invoke Target=\"id=Save\" />\n</Scenario>"
        });

        Assert.Multiple(() =>
        {
            Assert.That(project.Source, Does.Contain("[global::NUnit.Framework.Platform(Include = \"Linux,MacOsX\")]")
                .And.Contain("VirtualDisplay = true"));
            Assert.That(project.Errors.Where(e => e.Id == "AUS002").Select(e => System.IO.Path.GetFileName(e.Location.GetMappedLineSpan().Path)),
                Is.EqualTo(new[] { "Wrong.ascenario" }), "a system it does not know is an error, in the file that names it");
        });
    }

    [Test]
    public void TheScenarioFont_IsGivenToTheApplicationItLaunches()
    {
        var project = AumlCodegenHarness.Project(
            new Dictionary<string, string> { ["Scenarios/Save.ascenario"] = $"{Header}>\n  <Invoke Target=\"id=Save\" />\n</Scenario>" },
            new Dictionary<string, string> { ["AdamantiumScenarioApplication"] = "App", ["AdamantiumScenarioFont"] = "Fonts/Ui.ttf" });

        Assert.That(project.Source, Does.Contain("Environment = { [\"ADAM_UI_FONT\"] = \"Fonts/Ui.ttf\" }"));
    }

    [Test]
    public void TheScenariosArguments_AreTheCommandLineOfTheApplicationItLaunches()
    {
        var project = Generate(new Dictionary<string, string>
        {
            ["Scenarios/Opened.ascenario"] = $"{Header} Arguments=\"Solutions/Game/Game.adamantium\">\n  <Invoke Target=\"id=Save\" />\n</Scenario>"
        });

        Assert.Multiple(() =>
        {
            Assert.That(project.Errors, Is.Empty);
            Assert.That(project.Source, Does.Contain("Arguments = \"Solutions/Game/Game.adamantium\""));
        });
    }

    [TestCase("--page  \"Two words\" a\\\"b c:\\dir\\ \"\" $HOME *")]
    [TestCase("\"a\"\"b\" \"say \"\"hi\"\" now\" \"x\\\\\"\"")]
    [TestCase("a\nb\r\vc \t d")]
    [TestCase("\\\\\\\"q\\\\\\\\\"r s\" t\\")]
    [Platform(Exclude = "Win", Reason = "A virtual monitor is Linux's; Windows hands the line over whole.")]
    public void ArgumentsForAVirtualMonitor_AreSplitAsAProcessSplitsThem(string line)
    {
        var parse = typeof(System.Diagnostics.Process).Assembly.GetType("System.Diagnostics.ProcessUtils", true)
            .GetMethod("ParseArgumentsIntoList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var expected = new List<string>();
        parse.Invoke(null, [line, expected]);

        Assert.That(Adamantium.UI.Automation.VirtualDisplay.Split(line), Is.EqualTo(expected));
    }

    [Test]
    public void AControlTypeThatIsNone_IsACompileError_AtTheScenariosLine()
    {
        var project = Generate(new Dictionary<string, string>
        {
            ["Scenarios/Save.ascenario"] = $"{Header}>\n  <WaitIdle />\n  <Invoke Target=\"type=Buton\" />\n</Scenario>"
        });

        var error = project.Errors.Single();
        var where = error.Location.GetMappedLineSpan();
        Assert.That((where.Path, where.StartLinePosition.Line + 1), Is.EqualTo((AumlCodegenHarness.PathOf("Scenarios/Save.ascenario"), 4)), error.ToString());
    }

    [Test]
    public void TwoScenariosOfOneName_AndNoApplication_AreBuildErrors()
    {
        var twice = new Dictionary<string, string>
        {
            ["Scenarios/Save.ascenario"] = $"{Header}>\n  <WaitIdle />\n</Scenario>",
            ["Scenarios/Other.ascenario"] = $"{Header} Name=\"Save\">\n  <WaitIdle />\n</Scenario>"
        };

        Assert.Multiple(() =>
        {
            Assert.That(Generate(twice).GeneratorDiagnostics.Select(d => d.Id), Is.EqualTo(new[] { "AUS008" }));
            Assert.That(Generate(twice, null).GeneratorDiagnostics.Select(d => d.Id), Is.EqualTo(new[] { "AUS009" }));
        });
    }
}
