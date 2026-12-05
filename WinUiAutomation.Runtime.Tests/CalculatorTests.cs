using System.Text.Json;
using Calculator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Runtime;

namespace WinUiAutomation.Runtime.Tests;

[TestClass]
public sealed class CalculatorTests
{
    [TestMethod]
    public void SuppliedRecordingComposesOnlyRequestedButtonsAndPreservesPaths()
    {
        AutomationSkill library = AutomationSkillJson.Deserialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Calculator.library.json")));
        string original = AutomationSkillJson.Serialize(library);
        AutomationSkillTask recordedClear = library.Tasks.Single(task => Id(task) == "clearButton");

        ComposedExpression result = SkillComposer.Compose(" 12 + 21 ", library);

        Assert.AreEqual("12+21", result.Expression);
        Assert.AreEqual(33m, result.ExpectedResult);
        Assert.AreEqual(11, result.Skill.Tasks.Count);
        for (int i = 0; i < 4; i++) Assert.AreSame(library.Tasks[i], result.Skill.Tasks[i]);
        CollectionAssert.AreEqual(
            new[] { "clearButton", "num1Button", "num2Button", "plusButton", "num2Button", "num1Button", "equalButton" },
            result.Skill.Tasks.Skip(4).Select(Id).ToArray());
        Assert.AreEqual(AutomationTaskAction.MouseHover, recordedClear.Action);
        Assert.AreEqual(AutomationTaskAction.LeftClick, result.Skill.Tasks[4].Action);
        Assert.AreEqual(recordedClear.Target!.Value.GetRawText(), result.Skill.Tasks[4].Target!.Value.GetRawText());
        Assert.AreEqual(recordedClear.OffsetX, result.Skill.Tasks[4].OffsetX);
        Assert.AreEqual(250, result.Skill.Tasks[4].DelayBeforeMilliseconds);
        Assert.AreEqual(original, AutomationSkillJson.Serialize(library));
        AutomationSkill roundTrip = AutomationSkillJson.Deserialize(AutomationSkillJson.Serialize(result.Skill));
        Assert.AreEqual(result.Skill.Tasks.Count, roundTrip.Tasks.Count);
        Assert.AreEqual(0, roundTrip.CompletionAssertions.Count);
    }

    [TestMethod]
    public void MissingButtonsAreRejectedWithoutInventingPaths()
    {
        AutomationSkill library = FullLibrary();
        AutomationSkill withoutMultiply = library with
        {
            Tasks = library.Tasks.Where(task => Id(task) != "multiplyButton").ToArray()
        };
        InvalidDataException error = ExceptionAssert.Throws<InvalidDataException>(() => SkillComposer.Compose("7*8", withoutMultiply));

        StringAssert.Contains(error.Message, "multiplyButton");
        Assert.IsFalse(error.Message.Contains("num7Button", StringComparison.Ordinal));
        Assert.IsFalse(error.Message.Contains("num8Button", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SuppliedHoverOnlyMultiplyPathComposesAsClick()
    {
        AutomationSkill library = AutomationSkillJson.Deserialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Calculator.library.json")));
        AutomationSkillTask recordedMultiply = library.Tasks.Single(task => Id(task) == "multiplyButton");

        ComposedExpression result = SkillComposer.Compose("23*45", library);

        AutomationSkillTask composedMultiply = result.Skill.Tasks.Single(task => Id(task) == "multiplyButton");
        Assert.AreEqual(1035m, result.ExpectedResult);
        Assert.AreEqual(AutomationTaskAction.MouseHover, recordedMultiply.Action);
        Assert.AreEqual(AutomationTaskAction.LeftClick, composedMultiply.Action);
        Assert.AreEqual(recordedMultiply.Target!.Value.GetRawText(), composedMultiply.Target!.Value.GetRawText());
        Assert.AreEqual(recordedMultiply.OffsetX, composedMultiply.OffsetX);
        Assert.AreEqual(recordedMultiply.OffsetY, composedMultiply.OffsetY);
    }

    [TestMethod]
    public void SuppliedRecordingComposesBaseTenLogWithRecordedButton()
    {
        AutomationSkill library = AutomationSkillJson.Deserialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Calculator.library.json")));
        AutomationSkillTask recordedLog = library.Tasks.First(task =>
            Id(task) == "logBase10Button" && task.Action == AutomationTaskAction.LeftClick);

        ComposedExpression result = SkillComposer.Compose("log (10)", library);

        Assert.AreEqual("log(10)", result.Expression);
        Assert.AreEqual(1m, result.ExpectedResult);
        CollectionAssert.AreEqual(
            new[] { "clearButton", "logBase10Button", "num1Button", "num0Button", "equalButton" },
            result.Skill.Tasks.Skip(4).Select(Id).ToArray());
        AutomationSkillTask composedLog = result.Skill.Tasks.Single(task => Id(task) == "logBase10Button");
        Assert.AreEqual(AutomationTaskAction.LeftClick, composedLog.Action);
        Assert.AreEqual(recordedLog.Target!.Value.GetRawText(), composedLog.Target!.Value.GetRawText());
    }

    [TestMethod]
    public void BaseTenLogSupportsNestedArithmeticAndRejectsNonpositiveArguments()
    {
        ComposedExpression result = SkillComposer.Compose("log(1+2)", FullLibrary());

        Assert.AreEqual((decimal)Math.Log10(3), result.ExpectedResult);
        CollectionAssert.AreEqual(
            new[] { "clearButton", "logBase10Button", "num1Button", "plusButton", "num2Button", "equalButton" },
            result.Skill.Tasks.Select(Id).ToArray());
        ExceptionAssert.Throws<ArgumentOutOfRangeException>(() => SkillComposer.Compose("log(0)", FullLibrary()));
        ExceptionAssert.Throws<ArgumentOutOfRangeException>(() => SkillComposer.Compose("log(1-2)", FullLibrary()));
    }

    [TestMethod]
    public void SuppliedRecordingComposesSquareRootWithHoverOnlyButton()
    {
        AutomationSkill library = AutomationSkillJson.Deserialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Calculator.library.json")));
        AutomationSkillTask recordedSquareRoot = library.Tasks.Single(task => Id(task) == "squareRootButton");

        ComposedExpression result = SkillComposer.Compose("sqrt (567)", library);

        Assert.AreEqual("sqrt(567)", result.Expression);
        Assert.AreEqual((decimal)Math.Sqrt(567), result.ExpectedResult);
        CollectionAssert.AreEqual(
            new[] { "clearButton", "squareRootButton", "num5Button", "num6Button", "num7Button", "equalButton" },
            result.Skill.Tasks.Skip(4).Select(Id).ToArray());
        AutomationSkillTask composedSquareRoot = result.Skill.Tasks.Single(task => Id(task) == "squareRootButton");
        Assert.AreEqual(AutomationTaskAction.MouseHover, recordedSquareRoot.Action);
        Assert.AreEqual(AutomationTaskAction.LeftClick, composedSquareRoot.Action);
        Assert.AreEqual(recordedSquareRoot.Target!.Value.GetRawText(), composedSquareRoot.Target!.Value.GetRawText());
    }

    [TestMethod]
    public void SquareRootSupportsArithmeticAndRejectsNegativeArguments()
    {
        ComposedExpression result = SkillComposer.Compose("sqrt(1+3)", FullLibrary());

        Assert.AreEqual(2m, result.ExpectedResult);
        ExceptionAssert.Throws<ArgumentOutOfRangeException>(() => SkillComposer.Compose("sqrt(0-1)", FullLibrary()));
    }

    [DataTestMethod]
    [DataRow("1+2*3", "7")]
    [DataRow("(1+2)*3", "9")]
    [DataRow("12/2-1", "5")]
    [DataRow("1.5+2.25", "3.75")]
    [DataRow("0-2", "-2")]
    public void GrammarPreservesPrecedenceAndDecimalReference(string expression, string expected)
    {
        ComposedExpression result = SkillComposer.Compose(expression, FullLibrary());

        Assert.AreEqual(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), result.ExpectedResult);
        Assert.AreEqual(expression, result.Expression);
        Assert.AreEqual("clearButton", Id(result.Skill.Tasks[0]));
        Assert.AreEqual("equalButton", Id(result.Skill.Tasks[^1]));
        Assert.AreEqual(expression.Length + 2, result.Skill.Tasks.Count);
    }

    [DataTestMethod]
    [DataRow("1;calc.exe")]
    [DataRow("-1+2")]
    [DataRow("1++2")]
    [DataRow("1 2")]
    [DataRow("(1+2")]
    [DataRow("1+2)")]
    [DataRow("1e2")]
    [DataRow("1.")]
    [DataRow("1=2")]
    [DataRow("sin(1)")]
    public void UnsupportedSyntaxIsRejected(string expression)
    {
        ExceptionAssert.Throws<FormatException>(() => SkillComposer.Compose(expression, FullLibrary()));
    }

    [TestMethod]
    public void UnsafeArithmeticAndOversizedRequestsAreRejected()
    {
        ExceptionAssert.Throws<DivideByZeroException>(() => SkillComposer.Compose("1/0", FullLibrary()));
        ExceptionAssert.Throws<OverflowException>(() => SkillComposer.Compose("999999999999999999999999999999999", FullLibrary()));
        ExceptionAssert.Throws<ArgumentException>(() => SkillComposer.Compose(new string('1', 257), FullLibrary()));
    }

    [TestMethod]
    public void SameButtonIdOutsideCalculatorCannotSatisfyLibraryLookup()
    {
        AutomationSkill library = FullLibrary();
        var tasks = library.Tasks.Where(task => Id(task) != "num7Button").ToList();
        tasks.Add(Button("num7Button", "Other application"));

        InvalidDataException error = ExceptionAssert.Throws<InvalidDataException>(() => SkillComposer.Compose("7+1", library with { Tasks = tasks }));

        StringAssert.Contains(error.Message, "num7Button");
    }

    private static string? Id(AutomationSkillTask task) => task.Target is JsonElement target &&
        target.ValueKind == JsonValueKind.Array && target.GetArrayLength() > 0 &&
        target.EnumerateArray().Last().TryGetProperty("automationId", out JsonElement id)
            ? id.GetString()
            : null;

    private static AutomationSkill FullLibrary() => new()
    {
        Tasks = new[]
        {
            "num0Button", "num1Button", "num2Button", "num3Button", "num4Button",
            "num5Button", "num6Button", "num7Button", "num8Button", "num9Button",
            "decimalSeparatorButton", "plusButton", "minusButton", "multiplyButton",
            "divideButton", "openParenthesisButton", "closeParenthesisButton", "logBase10Button",
            "squareRootButton", "equalButton", "clearButton"
        }.Select(id => Button(id)).ToArray()
    };

    private static AutomationSkillTask Button(string id, string windowName = "Calculator") => new()
    {
        Action = AutomationTaskAction.LeftClick,
        Target = JsonSerializer.SerializeToElement(new[]
        {
            new Dictionary<string, string> { ["controlType"] = "Window", ["name"] = windowName },
            new Dictionary<string, string> { ["controlType"] = "Button", ["automationId"] = id }
        })
    };
}