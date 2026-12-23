using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class RecordedUiTaskModelTests
{
    [TestMethod]
    public void GetJsonSerializesPathAttributesAndNumericGeometry()
    {
        RecordedUiTask task = CreateTask();

        using JsonDocument document = JsonDocument.Parse(task.GetJson());
        JsonElement nodes = document.RootElement;
        JsonElement leaf = nodes[1];

        Assert.AreEqual(2, nodes.GetArrayLength());
        Assert.AreEqual("Button", leaf.GetProperty("controlType").GetString());
        Assert.AreEqual(1, leaf.GetProperty("position").GetInt32());
        Assert.AreEqual("saveButton", leaf.GetProperty("automationId").GetString());
        Assert.AreEqual("ButtonClass", leaf.GetProperty("className").GetString());
        Assert.AreEqual("Save", leaf.GetProperty("name").GetString());
        Assert.AreEqual(10, leaf.GetProperty("x").GetInt32());
        Assert.AreEqual(20, leaf.GetProperty("y").GetInt32());
        Assert.AreEqual(100, leaf.GetProperty("w").GetInt32());
        Assert.AreEqual(30, leaf.GetProperty("h").GetInt32());
        Assert.AreEqual(4, leaf.GetProperty("lx").GetInt32());
        Assert.AreEqual(5, leaf.GetProperty("ly").GetInt32());
    }

    [TestMethod]
    public void GetJsonPreservesIdentityAttributesAndSendsOmitMask()
    {
        RecordedUiTask task = CreateTask();

        using JsonDocument document = JsonDocument.Parse(task.GetJson(
            removeName: true, removeClassName: true, removeAutoId: true));
        JsonElement leaf = document.RootElement[1];

        Assert.AreEqual("Save", leaf.GetProperty("name").GetString());
        Assert.AreEqual("ButtonClass", leaf.GetProperty("className").GetString());
        Assert.AreEqual("saveButton", leaf.GetProperty("automationId").GetString());
        Assert.AreEqual(7, leaf.GetProperty("omit").GetInt32());
        Assert.AreEqual(10, leaf.GetProperty("x").GetInt32());
    }

    [TestMethod]
    public void LoadedOmitMaskSurvivesSerializationPlaybackAndAdditionalSelections()
    {
        const string path = "[{\"controlType\":\"Pane\"},{\"controlType\":\"Button\",\"name\":\"Save\",\"omit\":1}]";
        RecordedUiTask task = CreateTask();
        task.UpdateJson(path);

        using JsonDocument playback = JsonDocument.Parse(task.ToAutomationTask(false).NodePath!);
        Assert.AreEqual(1, playback.RootElement[1].GetProperty("omit").GetInt32());
        using JsonDocument generated = JsonDocument.Parse(task.CreateCSCode(0, 0, false, true).Split("\"\"\"")[1].Trim());
        Assert.AreEqual(3, generated.RootElement[1].GetProperty("omit").GetInt32());
        Assert.AreEqual("Save", generated.RootElement[1].GetProperty("name").GetString());
        UiTreeNode node = RecordedUiTask.ParseNodeString("{\"controlType\":\"Button\",\"omit\":5}");
        using JsonDocument tree = JsonDocument.Parse(JsonSerializer.Serialize(node));
        Assert.AreEqual(5, tree.RootElement.GetProperty("omit").GetInt32());
    }

    [TestMethod]
    public void SkillRoundTripPreservesOmitMetadataAndRecordedIdentityValues()
    {
        var originalTasks = RecordedUiTask.s_listRecordedUi.ToArray();
        var originalNodes = UiTreeNode.s_uiTreeNodes.ToArray();
        string file = Path.Combine(Path.GetTempPath(), $"omit-{Guid.NewGuid():N}.winui-skill.json");
        try
        {
            RecordedUiTask.s_listRecordedUi.Clear();
            UiTreeNode.s_uiTreeNodes.Clear();
            RecordedUiTask.s_listRecordedUi.Add(CreateTask());
            File.WriteAllText(file, RecordedUiTask.GetSkillJson(removeName: true, removeAutoId: true));
            RecordedUiTask.ReadRecordedUiTask(file);

            RecordedUiTask loaded = RecordedUiTask.s_listRecordedUi.Single();
            using JsonDocument playback = JsonDocument.Parse(loaded.ToAutomationTask(false).NodePath!);
            JsonElement leaf = playback.RootElement[1];
            Assert.AreEqual(5, leaf.GetProperty("omit").GetInt32());
            Assert.AreEqual("Save", leaf.GetProperty("name").GetString());
            Assert.AreEqual("ButtonClass", leaf.GetProperty("className").GetString());
            Assert.AreEqual("saveButton", leaf.GetProperty("automationId").GetString());
        }
        finally
        {
            File.Delete(file);
            RecordedUiTask.s_listRecordedUi.Clear();
            RecordedUiTask.s_listRecordedUi.AddRange(originalTasks);
            UiTreeNode.s_uiTreeNodes.Clear();
            UiTreeNode.s_uiTreeNodes.AddRange(originalNodes);
        }
    }

    [TestMethod]
    public void UpdateJsonReplacesPathAndRefreshesTaskTargetFields()
    {
        RecordedUiTask task = CreateTask();
        const string updatedPath = "[{\"controlType\":\"Window\",\"position\":0},{\"controlType\":\"Text\",\"position\":2,\"name\":\"Updated\",\"x\":42,\"y\":7}]";

        string result = task.UpdateJson(updatedPath);

        Assert.AreEqual(updatedPath, result);
        Assert.AreEqual("Text", task.Tag);
        Assert.AreEqual("Updated", task.Name);
        Assert.AreEqual(42, task.Left);
        Assert.AreEqual(7, task.Top);

        using JsonDocument document = JsonDocument.Parse(task.GetJson());
        Assert.AreEqual("Text", document.RootElement[1].GetProperty("controlType").GetString());
        Assert.AreEqual("Updated", document.RootElement[1].GetProperty("name").GetString());
    }

    [TestMethod]
    public void KeyboardTaskWithoutPathSerializesAsAnEmptyNodeArray()
    {
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", false, false, false);

        Assert.AreEqual("[]", task.GetJson());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    public void SelectorOptionsPreserveEmptyPathsForPlayback(string path)
    {
        var task = new RecordedUiTask(EnumUiTaskName.LeftClick, string.Empty, false, false, false) { _strPath = path };

        Assert.AreEqual(path, task.GetJson(true, true, true));
        Assert.AreEqual(path, task.ToAutomationTask(true, true, true).NodePath);
    }

    private static RecordedUiTask CreateTask()
    {
        var root = new UiTreeNode(null)
        {
            Tag = "Pane",
            Name = "Root"
        };
        var leaf = new UiTreeNode(root)
        {
            Tag = "Button",
            Position = 1,
            Name = "Save",
            ClassName = "ButtonClass",
            AutomationId = "saveButton",
            Left = "10",
            Top = "20",
            Width = "100",
            Height = "30",
            Lx = "4",
            Ly = "5"
        };

        return new RecordedUiTask(new List<UiTreeNode> { root, leaf }, EnumUiTaskName.LeftClick);
    }
}