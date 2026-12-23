using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MainWindowTests
{
    [TestMethod]
    public void ExactMatchOptionsDefaultToOmitOne()
    {
        Assert.IsFalse(MainWindow.MatchName);
        Assert.IsTrue(MainWindow.MatchClassName);
        Assert.IsTrue(MainWindow.MatchAutoId);
        Assert.IsTrue(MainWindow.OmitName);
        Assert.IsFalse(MainWindow.OmitClassName);
        Assert.IsFalse(MainWindow.OmitAutoId);

        var node = new UiTreeNode(null)
        {
            Tag = "Button", Name = "Save", ClassName = "ButtonClass", AutomationId = "saveButton"
        };
        var task = new RecordedUiTask(new List<UiTreeNode> { node }, EnumUiTaskName.LeftClick);
        using JsonDocument document = JsonDocument.Parse(task.GetJson(
            MainWindow.OmitName, MainWindow.OmitClassName, MainWindow.OmitAutoId));
        Assert.AreEqual(1, document.RootElement[0].GetProperty("omit").GetInt32());
    }

    [TestMethod]
    [DataRow(false, false, false, 7)]
    [DataRow(true, false, false, 6)]
    [DataRow(false, true, false, 5)]
    [DataRow(false, false, true, 3)]
    [DataRow(true, true, false, 4)]
    [DataRow(true, false, true, 2)]
    [DataRow(false, true, true, 1)]
    [DataRow(true, true, true, 0)]
    public void ExactMatchOptionsControlPlaybackGeneratedCodeAndSavedSkills(
        bool matchName, bool matchClassName, bool matchAutoId, int expectedOmit)
    {
        bool originalMatchName = MainWindow.MatchName;
        bool originalMatchClassName = MainWindow.MatchClassName;
        bool originalMatchAutoId = MainWindow.MatchAutoId;
        var originalTasks = RecordedUiTask.s_listRecordedUi.ToArray();
        var originalNodes = UiTreeNode.s_uiTreeNodes.ToArray();
        string file = Path.Combine(Path.GetTempPath(), $"exact-match-{Guid.NewGuid():N}.winui-skill.json");
        try
        {
            MainWindow.MatchName = matchName;
            MainWindow.MatchClassName = matchClassName;
            MainWindow.MatchAutoId = matchAutoId;
            var node = new UiTreeNode(null)
            {
                Tag = "Button", Name = "Save", ClassName = "ButtonClass", AutomationId = "saveButton"
            };
            var task = new RecordedUiTask(new List<UiTreeNode> { node }, EnumUiTaskName.LeftClick);
            string originalJson = task.GetJson();
            string path = task.GetJson(MainWindow.OmitName, MainWindow.OmitClassName, MainWindow.OmitAutoId);
            using JsonDocument document = JsonDocument.Parse(path);
            JsonElement leaf = document.RootElement[0];
            Assert.AreEqual(expectedOmit, leaf.TryGetProperty("omit", out JsonElement omit) ? omit.GetInt32() : 0);
            Assert.AreEqual("Save", leaf.GetProperty("name").GetString());
            Assert.AreEqual("ButtonClass", leaf.GetProperty("className").GetString());
            Assert.AreEqual("saveButton", leaf.GetProperty("automationId").GetString());
            Assert.AreEqual(path, task.ToAutomationTask(MainWindow.OmitName, MainWindow.OmitClassName, MainWindow.OmitAutoId).NodePath);
            string method = CSharpProjectExporter.GenerateMethod(new[] { task },
                MainWindow.OmitName, MainWindow.OmitClassName, MainWindow.OmitAutoId);
            using JsonDocument generated = JsonDocument.Parse(method.Split("\"\"\"")[1].Trim());
            Assert.AreEqual(document.RootElement.GetRawText(), generated.RootElement.GetRawText());

            RecordedUiTask.s_listRecordedUi.Clear();
            RecordedUiTask.s_listRecordedUi.Add(task);
            string winAppScript = MainWindow.GenerateWinAppScript();
            StringAssert.Contains(winAppScript, "winapp ui click 'saveButton' --type 'Button' --class-name 'ButtonClass'");
            Assert.AreEqual(WinAppCodeGenerator.Generate(new[] { task }), winAppScript);
            RecordedUiTask.SaveRecordedUiTask(file, MainWindow.OmitName, MainWindow.OmitClassName, MainWindow.OmitAutoId);
            Assert.AreEqual(RecordedUiTask.GetSkillJson(removeName: MainWindow.OmitName,
                removeClassName: MainWindow.OmitClassName, removeAutoId: MainWindow.OmitAutoId), File.ReadAllText(file));
            RecordedUiTask.ReadRecordedUiTask(file);
            using JsonDocument saved = JsonDocument.Parse(RecordedUiTask.s_listRecordedUi.Single().GetJson());
            Assert.AreEqual(document.RootElement.GetRawText(), saved.RootElement.GetRawText());
            Assert.AreEqual(winAppScript, MainWindow.GenerateWinAppScript());
            Assert.AreEqual(originalJson, task.GetJson());
        }
        finally
        {
            File.Delete(file);
            MainWindow.MatchName = originalMatchName;
            MainWindow.MatchClassName = originalMatchClassName;
            MainWindow.MatchAutoId = originalMatchAutoId;
            RecordedUiTask.s_listRecordedUi.Clear();
            RecordedUiTask.s_listRecordedUi.AddRange(originalTasks);
            UiTreeNode.s_uiTreeNodes.Clear();
            UiTreeNode.s_uiTreeNodes.AddRange(originalNodes);
        }
    }

    [TestMethod]
    public void BuildNodePathSerializesTheNodeAndItsAncestorsInRootToLeafOrder()
    {
        var root = new UiTreeNode(null)
        {
            Tag = "Window",
            Name = "Desktop"
        };
        var child = new UiTreeNode(root)
        {
            Tag = "Button",
            Position = 2,
            Name = "Save"
        };

        string path = MainWindow.BuildNodePath(child);

        using JsonDocument document = JsonDocument.Parse(path);
        Assert.AreEqual(2, document.RootElement.GetArrayLength());
        Assert.AreEqual("Window", document.RootElement[0].GetProperty("controlType").GetString());
        Assert.AreEqual("Button", document.RootElement[1].GetProperty("controlType").GetString());
        Assert.AreEqual(2, document.RootElement[1].GetProperty("position").GetInt32());
        Assert.AreEqual("Save", document.RootElement[1].GetProperty("name").GetString());
    }

    [TestMethod]
    public void IndentCodeBlockIndentsNonemptyLinesAndNormalizesLineEndings()
    {
        string result = MainWindow.IndentCodeBlock("if (true)\r\n\r\nreturn;", "    ");

        Assert.AreEqual(string.Join(Environment.NewLine, "    if (true)", "", "    return;"), result);
        Assert.AreEqual(string.Empty, MainWindow.IndentCodeBlock(string.Empty, "    "));
    }
}
