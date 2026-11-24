using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Runtime;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class ProgramTests
{
    [TestMethod]
    public void NoArgumentsKeepStudioInGuiMode()
    {
        Assert.IsFalse(Program.HasSkillFileArgument(Array.Empty<string>()));
    }

    [DataTestMethod]
    [DataRow("skill.json", true)]
    [DataRow(@"C:\skills with spaces\SearchCopilot.winui-skill.json", true)]
    [DataRow(@"C:\skills\SKILL.JSON", true)]
    [DataRow("recording.json", false)]
    [DataRow("skill.json.backup", false)]
    [DataRow("", false)]
    public void SkillFileSuffixSelectsConsoleMode(string argument, bool expected)
    {
        Assert.AreEqual(expected, Program.HasSkillFileArgument(new[] { argument }));
    }

    [TestMethod]
    public void SkillFileIsDetectedAmongExtraArgumentsForUsageValidation()
    {
        Assert.IsTrue(Program.HasSkillFileArgument(new[] { "--unexpected", "skill.json" }));
    }

    [DataTestMethod]
    [DataRow("[{\"controlType\":\"Window\",\"name\":\"Calculator\"},{\"controlType\":\"Button\",\"name\":\"Seven\"}]", "LeftClick on Button \"Seven\"")]
    [DataRow("[{\"controlType\":\"Button\"}]", "LeftClick on Button")]
    [DataRow("[{\"name\":\"Seven\"}]", "LeftClick \"Seven\"")]
    [DataRow("[{\"controlType\":\"\",\"name\":\"\"}]", "LeftClick")]
    [DataRow("[]", "LeftClick")]
    [DataRow("[{\"controlType\":\"Text\",\"name\":\"Line 1\\n\\\"Line 2\\\"\"}]", "LeftClick on Text \"Line 1\\n\\\"Line 2\\\"\"")]
    public void TaskResultIncludesActionAndAvailableLeafTargetDetails(string path, string description)
    {
        var task = new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = path };
        var result = new PlaybackTaskResult(2, task, PlaybackTaskStatus.ElementNotFound, default, false, 3);

        Assert.AreEqual($"Task 3: {description}: ElementNotFound", Program.FormatTaskResult(result));
    }

    [DataTestMethod]
    [DataRow(AutomationTaskAction.KeyboardInput, "KeyboardInput")]
    [DataRow(AutomationTaskAction.MouseWheel, "MouseWheel")]
    public void TaskResultWithoutTargetIncludesActionAndStatus(AutomationTaskAction action, string description)
    {
        var task = new AutomationTask { Action = action, KeyboardInput = "c2VjcmV0" };
        var result = new PlaybackTaskResult(0, task, PlaybackTaskStatus.Succeeded, default, false, 0);

        Assert.AreEqual($"Task 1: {description}: Succeeded", Program.FormatTaskResult(result));
    }
}