using System.Text.Json;
using UiAutomation.Windows;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class RecordedUiTaskCodeGenerationTests
{
    [TestMethod]
    public void TimedDragEmitsSamplesAndReleaseDurationInCompleteProgram()
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.Drag);
        task.LeftLocal = 4;
        task.TopLocal = 5;
        task.DeltaX = 20;
        task.DeltaY = 460;
        task.DragGesture = new UiDragGesture
        {
            DurationMilliseconds = 2300,
            Points = new[] { new UiDragPoint(10, 80, 100), new UiDragPoint(20, 460, 300) }
        };

        string program = CSharpProjectExporter.GenerateProgram(CSharpProjectExporter.GenerateMethod(new[] { task }));

        StringAssert.Contains(program, "automation.PerformDrag(located0.Bounds, 4, 5, new UiDragGesture");
        StringAssert.Contains(program, "UiLocateResult located0 = LocateWithRetry(json0);");
        StringAssert.Contains(program, "DurationMilliseconds = 2300,");
        StringAssert.Contains(program, "new(10, 80, 100),");
        StringAssert.Contains(program, "new(20, 460, 300),");
        StringAssert.Contains(program, "void PerformDrag(UiRectangle bounds, int offsetX, int offsetY, UiDragGesture gesture);");
        StringAssert.Contains(program, "automation.PerformDrag(bounds, offsetX, offsetY, gesture);");
        Assert.IsFalse(program.Contains("PerformMouseAction(UiAction.Drag", StringComparison.Ordinal));
        StringAssert.Contains(task.Description, "end hold 2000 ms");
    }

    [TestMethod]
    [DataRow(2000, 100, 100)]
    [DataRow(235, 0, 78)]
    [DataRow(5234, 10, 5234)]
    [DataRow(0, 0, 0)]
    public void WinAppTimedDragUsesFullDurationForDwell(int duration, int firstTime, int lastTime)
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.Drag);
        task.LeftLocal = 25;
        task.TopLocal = 17;
        task.DeltaX = 999;
        task.DeltaY = 999;
        task.DragGesture = new UiDragGesture
        {
            DurationMilliseconds = duration,
            Points = new[] { new UiDragPoint(1, 2, firstTime), new UiDragPoint(452, -136, lastTime) }
        };

        string script = WinAppCodeGenerator.Generate(new[] { task });

        StringAssert.Contains(script, "Write-Warning 'Task 1: WinApp approximates the timed drag");
        StringAssert.Contains(script, "intermediate movement and timing are not preserved");
        StringAssert.Contains(script, "$x = [int]$element.x + 25");
        StringAssert.Contains(script, "$y = [int]$element.y + 17");
        StringAssert.Contains(script, "$endPoint = '{0},{1}' -f ($x + 452), ($y + -136)");
        StringAssert.Contains(script, $"winapp ui drag $point $endPoint @targetWindow --hold-ms {firstTime} --dwell-ms {duration}{Environment.NewLine}");
        Assert.AreEqual(1, script.Split("winapp ui drag").Length - 1);
        Assert.AreEqual(999, task.DeltaX);
        Assert.AreEqual(duration, task.DragGesture.DurationMilliseconds);
    }

    [TestMethod]
    public void WinAppLegacyDragKeepsDisplacementAndDefaultPausesWithoutWarning()
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.Drag);
        task.DeltaX = 20;
        task.DeltaY = -30;

        string script = WinAppCodeGenerator.Generate(new[] { task });

        StringAssert.Contains(script, "$endPoint = '{0},{1}' -f ($x + 20), ($y + -30)");
        StringAssert.Contains(script, "winapp ui drag $point $endPoint @targetWindow --hold-ms 300 --dwell-ms 300");
        Assert.IsFalse(script.Contains("approximates the timed drag", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(-1, 0, 0)]
    [DataRow(100, -1, 50)]
    [DataRow(100, 60, 50)]
    [DataRow(100, 0, 101)]
    public void WinAppInvalidTimedDragCannotExport(int duration, int firstTime, int lastTime)
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.Drag);
        task.DragGesture = new UiDragGesture
        {
            DurationMilliseconds = duration,
            Points = new[] { new UiDragPoint(1, 2, firstTime), new UiDragPoint(10, 20, lastTime) }
        };

        Assert.Throws<ArgumentException>(() => WinAppCodeGenerator.Generate(new[] { task }));
    }

    [TestMethod]
    public void WinAppEmptyTimedDragCannotExport()
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.Drag);
        task.DragGesture = new UiDragGesture { DurationMilliseconds = 100, Points = Array.Empty<UiDragPoint>() };

        Assert.ThrowsExactly<ArgumentException>(() => WinAppCodeGenerator.Generate(new[] { task }));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(250)]
    [DataRow(2000)]
    public void MouseTaskEmitsLocateActionAndFailureWithoutRecordedDelay(int gap)
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.LeftClick);
        task.RecordedGapMs = gap;
        task.LeftLocal = 4;
        task.TopLocal = 5;
        task.DeltaX = 6;
        task.DeltaY = 7;

        string code = task.CreateCSCode(1, 0);

        Assert.IsFalse(code.Contains("sleep(", StringComparison.Ordinal));
        StringAssert.Contains(code, "UiLocateResult located1 = LocateWithRetry(json1);");
        Assert.AreEqual(1, code.Split("LocateWithRetry(json1);").Length - 1);
        StringAssert.Contains(code, "automation.PerformMouseAction(UiAction.LeftClick, located1.Bounds, 4, 5, 6, 7);");
        StringAssert.Contains(code, "Console.WriteLine($\"Failed to find element {json1}\");");
        StringAssert.Contains(code, "return;");
        Assert.IsTrue(code.IndexOf("LocateWithRetry", StringComparison.Ordinal) <
            code.IndexOf("automation.PerformMouseAction", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("WaitForRecordedTime", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(100)]
    [DataRow(3064)]
    public void KeyboardTaskEmitsInputWithoutLocateMouseActionOrRecordedDelay(int gap)
    {
        var task = new RecordedUiTask(
            EnumUiTaskName.KeyboardInput,
            "AQID",
            bCapLock: true,
            scrollLock: false,
            numLock: true)
        {
            RecordedGapMs = gap
        };

        string code = task.CreateCSCode(1, 0);

        Assert.IsFalse(code.Contains("sleep(", StringComparison.Ordinal));
        StringAssert.Contains(code, "automation.SendKeyboardInput(\"AQID\", true, true, false);");
        Assert.IsFalse(code.Contains("automation.Locate", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("LocateWithRetry", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("PerformMouseAction", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("retry", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FirstTaskDoesNotEmitARecordedDelay()
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.RightClick);
        task.RecordedGapMs = 500;

        string code = task.CreateCSCode(0, 0);

        Assert.IsFalse(code.Contains("sleep(", StringComparison.Ordinal));
        StringAssert.Contains(code, "automation.PerformMouseAction(UiAction.RightClick");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void NonPositiveGapDoesNotEmitSleep(int gap)
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.LeftClick);
        task.RecordedGapMs = gap;

        string code = task.CreateCSCode(1, 0);

        Assert.IsFalse(code.Contains("sleep(", StringComparison.Ordinal));
        StringAssert.Contains(code, "LocateWithRetry(json1);");
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    [DataRow(true, true, true)]
    public void GeneratedNodePathPreservesFieldsAndSendsSelectedOmissionsWithoutChangingRecording(
        bool removeName, bool removeClassName, bool removeAutoId)
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.LeftClick);
        string originalJson = task.GetJson();
        string originalCode = task.CreateCSCode(0, 0);

        string code = task.CreateCSCode(0, 0, removeName, removeClassName, removeAutoId);

        using JsonDocument original = JsonDocument.Parse(originalJson);
        using JsonDocument generated = JsonDocument.Parse(code.Split("\"\"\"")[1].Trim());
        using JsonDocument playback = JsonDocument.Parse(task.ToAutomationTask(removeName, removeClassName, removeAutoId).NodePath!);
        int omit = (removeName ? 1 : 0) | (removeClassName ? 2 : 0) | (removeAutoId ? 4 : 0);
        Assert.AreEqual(generated.RootElement.GetRawText(), playback.RootElement.GetRawText());
        Assert.AreEqual(2, generated.RootElement.GetArrayLength());
        for (int i = 0; i < original.RootElement.GetArrayLength(); i++)
        {
            JsonElement node = generated.RootElement[i];
            Assert.AreEqual(original.RootElement[i].EnumerateObject().Count() + (omit == 0 ? 0 : 1), node.EnumerateObject().Count());
            if (omit == 0) Assert.IsFalse(node.TryGetProperty("omit", out _));
            else Assert.AreEqual(omit, node.GetProperty("omit").GetInt32());
            foreach (JsonProperty property in original.RootElement[i].EnumerateObject())
            {
                Assert.AreEqual(property.Value.GetRawText(),
                    node.GetProperty(property.Name).GetRawText(), $"Node {i}, field {property.Name}");
            }
        }

        Assert.AreEqual(originalJson, task.GetJson());
        Assert.AreEqual(originalCode, task.CreateCSCode(0, 0));
    }

    [TestMethod]
    public void PowerShellArgumentsEscapeSmartQuoteDelimiters()
    {
        string value = "(15) " + (char)0x2018 + "She" + (char)0x2019 + "s part of the problem" + (char)0x2019 + ": Michelle Obama";

        string expression = WinAppCodeGenerator.Quote(value);

        Assert.AreEqual("('(15) ' + [char]0x2018 + 'She' + [char]0x2019 + 's part of the problem' + [char]0x2019 + ': Michelle Obama')", expression);
        Assert.AreEqual("'Bob''s Save'", WinAppCodeGenerator.Quote("Bob's Save"));
        Assert.ThrowsExactly<NotSupportedException>(() => WinAppCodeGenerator.Quote("bad" + (char)0 + "argument"));
    }

    [TestMethod]
    public void SelectorOmissionDoesNotChangeGeneratedKeyboardInput()
    {
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", true, false, true);

        Assert.AreEqual(task.CreateCSCode(0, 0), task.CreateCSCode(0, 0, true, true, true));
    }

    [TestMethod]
    public void WheelTaskUsesPreviousBoundsWithoutLocatingEmptyPath()
    {
        var task = new RecordedUiTask(new List<UiTreeNode>(), EnumUiTaskName.MouseWheel)
        {
            LeftLocal = -2, TopLocal = 11, DeltaX = 5, DeltaY = -720, RecordedGapMs = 3064
        };

        string code = task.CreateCSCode(7, 6);

        StringAssert.Contains(code, "automation.PerformMouseAction(UiAction.MouseWheel, located6.Bounds, -2, 11, 5, -720);");
        Assert.IsFalse(code.Contains("LocateWithRetry", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("json", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("sleep(", StringComparison.Ordinal));
        Assert.AreEqual(code, task.CreateCSCode(7, 6, true, true, true));
    }

    [TestMethod]
    public void FirstWheelTaskUsesDefaultBoundsWithoutSelfReference()
    {
        var task = new RecordedUiTask(new List<UiTreeNode>(), EnumUiTaskName.MouseWheel);

        string code = task.CreateCSCode(0, 0);

        StringAssert.Contains(code, "automation.PerformMouseAction(UiAction.MouseWheel, default, 0, 0, 0, 0);");
        Assert.IsFalse(code.Contains("located", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("LocateWithRetry", StringComparison.Ordinal));
    }

    private static RecordedUiTask CreateMouseTask(EnumUiTaskName action)
    {
        var root = new UiTreeNode(null)
        {
            Tag = "Pane",
            Position = 0,
            Name = "Root",
            ClassName = "RootClass",
            AutomationId = "rootPane"
        };
        var leaf = new UiTreeNode(root)
        {
            Tag = "Button",
            Position = 1,
            Name = "Submit",
            ClassName = "ButtonClass",
            AutomationId = "submitButton",
            Left = "10",
            Top = "20",
            Width = "100",
            Height = "30"
        };

        return new RecordedUiTask(new List<UiTreeNode> { root, leaf }, action);
    }
}
