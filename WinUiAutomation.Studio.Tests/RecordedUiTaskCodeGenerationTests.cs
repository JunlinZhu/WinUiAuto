using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class RecordedUiTaskCodeGenerationTests
{
    [TestMethod]
    public void MouseTaskEmitsLocateActionFailureAndRecordedDelay()
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.LeftClick);
        task.RecordedGapMs = 250;
        task.LeftLocal = 4;
        task.TopLocal = 5;
        task.DeltaX = 6;
        task.DeltaY = 7;

        string code = task.CreateCSCode(1, 0);

        StringAssert.Contains(code, "sleep(250);");
        StringAssert.Contains(code, "automation.Locate(json1, new UiLocateOptions { Flash = true });");
        StringAssert.Contains(code, "automation.PerformMouseAction(UiAction.LeftClick, located1.Bounds, 4, 5, 6, 7);");
        StringAssert.Contains(code, "Console.WriteLine($\"Failed to find element {json1}\");");
        StringAssert.Contains(code, "return;");
    }

    [TestMethod]
    public void KeyboardTaskEmitsInputWithoutLocateOrMouseAction()
    {
        var task = new RecordedUiTask(
            EnumUiTaskName.KeyboardInput,
            "AQID",
            bCapLock: true,
            scrollLock: false,
            numLock: true)
        {
            RecordedGapMs = 100
        };

        string code = task.CreateCSCode(1, 0);

        StringAssert.Contains(code, "sleep(100);");
        StringAssert.Contains(code, "automation.SendKeyboardInput(\"AQID\", true, true, false);");
        Assert.IsFalse(code.Contains("automation.Locate", StringComparison.Ordinal));
        Assert.IsFalse(code.Contains("PerformMouseAction", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FirstTaskDoesNotEmitARecordedDelay()
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.RightClick);
        task.RecordedGapMs = 500;

        string code = task.CreateCSCode(0, 0);

        Assert.IsFalse(code.Contains("sleep(500);", StringComparison.Ordinal));
        StringAssert.Contains(code, "automation.PerformMouseAction(UiAction.RightClick");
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
    public void GeneratedNodePathOmitsOnlySelectedFieldsWithoutChangingRecording(
        bool removeName, bool removeClassName, bool removeAutoId)
    {
        RecordedUiTask task = CreateMouseTask(EnumUiTaskName.LeftClick);
        string originalJson = task.GetJson();
        string originalCode = task.CreateCSCode(0, 0);

        string code = task.CreateCSCode(0, 0, removeName, removeClassName, removeAutoId);

        using JsonDocument original = JsonDocument.Parse(originalJson);
        using JsonDocument generated = JsonDocument.Parse(code.Split("\"\"\"")[1].Trim());
        Assert.AreEqual(2, generated.RootElement.GetArrayLength());
        for (int i = 0; i < original.RootElement.GetArrayLength(); i++)
        {
            JsonElement node = generated.RootElement[i];
            Assert.AreEqual(original.RootElement[i].EnumerateObject().Count(), node.EnumerateObject().Count());
            foreach (JsonProperty property in original.RootElement[i].EnumerateObject())
            {
                bool omit = property.Name switch
                {
                    "name" => removeName,
                    "className" => removeClassName,
                    "automationId" => removeAutoId,
                    _ => false
                };
                Assert.AreEqual(omit ? "\"\"" : property.Value.GetRawText(),
                    node.GetProperty(property.Name).GetRawText(), $"Node {i}, field {property.Name}");
            }
        }

        Assert.AreEqual(originalJson, task.GetJson());
        Assert.AreEqual(originalCode, task.CreateCSCode(0, 0));
    }

    [TestMethod]
    public void SelectorOmissionDoesNotChangeGeneratedKeyboardInput()
    {
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", true, false, true);

        Assert.AreEqual(task.CreateCSCode(0, 0), task.CreateCSCode(0, 0, true, true, true));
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
