using System.Text.Json;
using System.Net;
using System.Globalization;
using Calculator;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Runtime;

namespace WinUiAutomation.Runtime.Tests;

[TestClass]
public sealed class CalculatorPlanTests
{
    [TestMethod]
    public void StudioLaunchRequestsFastPlaybackAndPreservesPathsWithSpaces()
    {
        const string runner = @"C:\Studio folder\WinUiAutomation.Studio.exe";
        const string skillPath = @"C:\skills folder\Calculator.winui-skill.json";

        var info = Program.CreateStudioStartInfo(runner, skillPath);

        Assert.AreEqual(runner, info.FileName);
        Assert.IsFalse(info.UseShellExecute);
        CollectionAssert.AreEqual(new[] { skillPath, "--fast-playback" }, info.ArgumentList.ToArray());
    }

    [TestMethod]
    public void LocalOptionSelectsOllamaEvenWhenRemoteSettingsAreProvided()
    {
        Program.ModelConnection connection = Program.ResolveModelConnection(
            "local-model", true, "remote-key", "https://llm.example/v1/chat/completions", "remote-model");

        Assert.IsTrue(connection.IsOllama);
        Assert.AreEqual("http://localhost:11434/api/chat", connection.Endpoint.AbsoluteUri);
        Assert.AreEqual("local-model", connection.Model);
        Assert.IsNull(connection.ApiKey);
    }

    [TestMethod]
    public void DefaultConnectionRequiresAndUsesRemoteSettings()
    {
        Program.ModelConnection connection = Program.ResolveModelConnection(
            "unused-local-model", false, "remote-key", "https://llm.example/v1/chat/completions", "remote-model");

        Assert.IsFalse(connection.IsOllama);
        Assert.AreEqual("https://llm.example/v1/chat/completions", connection.Endpoint.AbsoluteUri);
        Assert.AreEqual("remote-model", connection.Model);
        Assert.AreEqual("remote-key", connection.ApiKey);
    }

    [TestMethod]
    public void MissingRemoteSettingsAreRejectedUnlessLocalIsSelected()
    {
        ExceptionAssert.Throws<InvalidOperationException>(() =>
            Program.ResolveModelConnection("local-model", false, null, null, null));
    }

    [TestMethod]
    public void LocalOptionDoesNotConsumeAValue()
    {
        Program.Options options = Program.Options.Parse(["--local", "--expression", "1+2"]);

        Assert.IsTrue(options.Local);
        Assert.AreEqual("1+2", options.Expression);
    }

    [TestMethod]
    public async Task OllamaReceivesButtonPairsAndExpressionAndReturnsOrderedPlan()
    {
        using var handler = new OllamaHandler("{\"tasks\":[{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num7Button\"}]}");
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        Program.OllamaTaskPlan plan = await Program.RequestPlanAsync(client, "test-model", Library(Button("num7Button")), "7");

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody!);
        Assert.AreEqual("http://localhost:11434/api/chat", handler.RequestUri!.AbsoluteUri);
        Assert.AreEqual(HttpMethod.Post, handler.Method);
        Assert.AreEqual("test-model", request.RootElement.GetProperty("model").GetString());
        Assert.IsFalse(request.RootElement.GetProperty("stream").GetBoolean());
        Assert.AreEqual(JsonValueKind.Object, request.RootElement.GetProperty("format").ValueKind);
        Assert.IsFalse(request.RootElement.GetProperty("format").GetProperty("additionalProperties").GetBoolean());
        Assert.IsFalse(request.RootElement.GetProperty("format").GetProperty("properties").GetProperty("tasks").GetProperty("items").GetProperty("additionalProperties").GetBoolean());
        string content = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        StringAssert.Contains(content, "Expression: 7\n");
        StringAssert.Contains(content, "Buttons: [{\"name\":\"num7Button\",\"automationId\":\"num7Button\"}]\n");
        string system = request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
        StringAssert.Contains(system, "Calculator functions are postfix: enter the complete argument, then click the function.");
        StringAssert.Contains(system, "entry's non-empty automationId as nodeName; if automationId is missing or empty, use");
        StringAssert.Contains(system, "that entry's exact name instead.");
        StringAssert.Contains(system, "Copy the selected field exactly, character for character");
        Assert.AreEqual("LeftClick", request.RootElement.GetProperty("format").GetProperty("properties")
            .GetProperty("tasks").GetProperty("items").GetProperty("properties").GetProperty("uiTaskName").GetProperty("const").GetString());
        Assert.AreEqual(0, request.RootElement.GetProperty("options").GetProperty("temperature").GetInt32());
        Assert.AreEqual(1, plan.Tasks.Count);
        Assert.AreEqual("LeftClick", plan.Tasks[0].UiTaskName);
        Assert.AreEqual("num7Button", plan.Tasks[0].NodeName);
    }

    [TestMethod]
    public async Task ConfiguredLlmUsesOpenAiCompatibleChatCompletions()
    {
        using var handler = new OllamaHandler("{\"tasks\":[{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num7Button\"}]}", openAiResponse: true);
        using var client = new HttpClient(handler);
        var connection = new Program.ModelConnection(
            new Uri("https://llm.example/v1/chat/completions"), "test-api-key", "remote-model", "Configured LLM", false);

        Program.OllamaTaskPlan plan = await Program.RequestPlanAsync(client, connection, Library(Button("num7Button")), "7");

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody!);
        Assert.AreEqual("https://llm.example/v1/chat/completions", handler.RequestUri!.AbsoluteUri);
        StringAssert.StartsWith(handler.Authorization!, "Bearer ");
        Assert.AreEqual("remote-model", request.RootElement.GetProperty("model").GetString());
        Assert.IsFalse(request.RootElement.TryGetProperty("temperature", out _));
        Assert.AreEqual("json_object", request.RootElement.GetProperty("response_format").GetProperty("type").GetString());
        StringAssert.Contains(request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!, "Expression: 7");
        Assert.AreEqual("num7Button", plan.Tasks[0].NodeName);
    }

    [TestMethod]
    public void FormatsReturnedButtonSequenceBeforeComposition()
    {
        string sequence = Program.FormatButtonSequence(Plan(("LeftClick", "num3Button"), ("LeftClick", "plusButton"), ("LeftClick", null)));

        Assert.AreEqual("num3Button -> plusButton -> <none>", sequence);
    }

    [TestMethod]
    [DataRow("7")]
    [DataRow("(square root of pi) power 3.4")]
    public async Task EveryRecordedNameAutomationIdPairIsSentRegardlessOfExpression(string expression)
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        string[] nodes = expression == "7" ? new[] { "Seven", "Equals" } :
            new[] { "Pi", "Equals", "Square root", "Equals", "'X' to the exponent", "Three", "Decimal separator", "Four", "Equals" };
        using var handler = new OllamaHandler(ResponseForNodes(nodes));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        await Program.RequestPlanAsync(client, "test-model", library, expression);

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody!);
        string user = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        using JsonDocument buttonList = JsonDocument.Parse(user.Split("Buttons: ")[1].Split('\n')[0]);
        var buttons = buttonList.RootElement.EnumerateArray().Select(button => new Program.RecordedButton(
            button.GetProperty("name").GetString()!, button.GetProperty("automationId").GetString())).ToArray();
        CollectionAssert.AreEqual(library.Buttons.ToArray(), buttons);
        Assert.AreEqual(buttons.Length, buttons.Distinct().Count());
        CollectionAssert.Contains(buttons, new Program.RecordedButton("'X' to the exponent", "powerButton"));
        string[] names = buttons.Select(button => button.Name).ToArray();
        CollectionAssert.IsSubsetOf(new[] { "Open Navigation", "Scientific Calculator", "Clear", "Pi",
            "Square root", "'X' to the exponent", "Decimal separator", "Factorial", "Backspace" }, names);
    }

    [TestMethod]
    public async Task ComposeSkillMapsButtonNameMissingApostrophesToItsAutomationId()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));

        AutomationSkill skill = Program.ComposeSkill(
            Plan(("LeftClick", "X to the exponent")), "2^3", library);

        Assert.AreEqual("powerButton", skill.Tasks.Last().Target!.Value.EnumerateArray().Last()
            .GetProperty("automationId").GetString());
    }

    [TestMethod]
    public async Task ComposeSkillRejectsAmbiguousButtonNamesIgnoringApostrophes()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        AutomationSkillTask secondButton = Button("otherPowerButton");
        library.TasksByNodeName.Add("X\u2019 to the exponent", [secondButton]);
        library.TasksByNodeName.Add("otherPowerButton", [secondButton]);
        library = library with
        {
            Buttons = library.Buttons.Append(
                new Program.RecordedButton("X\u2019 to the exponent", "otherPowerButton")).ToArray()
        };

        InvalidDataException error = ExceptionAssert.Throws<InvalidDataException>(() =>
            Program.ComposeSkill(Plan(("LeftClick", "X to the exponent")), "2^3", library));

        StringAssert.Contains(error.Message, "unknown leaf node name 'X to the exponent'");
    }

    [TestMethod]
    public async Task CompoundExpressionPromptRequiresOperandsBeforeFunctions()
    {
        const string expression = "square root of (34 * 4.7 * pi + ln(56.7))";
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        using var handler = new OllamaHandler("{\"tasks\":[" +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"openParenthesisButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num3Button\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num4Button\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"multiplyButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num4Button\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"decimalSeparatorButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num7Button\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"multiplyButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"piButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"plusButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num5Button\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num6Button\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"decimalSeparatorButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"num7Button\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"logBaseEButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"closeParenthesisButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"equalButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"squareRootButton\"}," +
            "{\"uiTaskName\":\"LeftClick\",\"nodeName\":\"equalButton\"}]}" );
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        await Program.RequestPlanAsync(client, "test-model", library, expression);

        using JsonDocument request = JsonDocument.Parse(handler.RequestBody!);
        string system = request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
        string user = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        StringAssert.Contains(user, $"Expression: {expression}\n");
        StringAssert.Contains(user, "Required plan prefix (must appear first, in this order):");
        StringAssert.Contains(system, "Enter every digit separately; never use one button for a multi-digit number.");
        StringAssert.Contains(system, "sqrt(12 + 34.5)           -> OpenParen 1 2 + 3 4 decimal 5 CloseParen SquareRoot");
        StringAssert.Contains(system, "ln(sqrt(144) + 3)         -> OpenParen 1 4 4 SquareRoot + 3 CloseParen NaturalLog");
        StringAssert.Contains(system, "Emit balanced grouping parentheses.");
    }

    [TestMethod]
    public async Task EmptyPlansAreRejectedWithoutRetry()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        using var handler = new OllamaHandler("{\"tasks\":[]}");
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        InvalidDataException error = await ExceptionAssert.ThrowsAsync<InvalidDataException>(() =>
            Program.RequestPlanAsync(client, "test-model", library, "ln(7)"));

        StringAssert.Contains(error.Message, "between 1 and 512 non-null UI tasks");
        Assert.AreEqual(1, handler.RequestBodies.Count);
    }

    [TestMethod]
    public async Task CompoundModelSequenceComposesRecordedPathsWithoutReordering()
    {
        const string expression = "square root of (34 * 4.7 * pi + ln(56.7))";
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        string[] expectedNodes = { "Open Navigation", "Scientific Calculator", "Clear", "Left parenthesis",
            "Three", "Four", "Multiply by", "Four", "Decimal separator", "Seven", "Multiply by", "Pi",
            "Plus", "Five", "Six", "Decimal separator", "Seven", "Natural log", "Right parenthesis",
            "Equals", "Square root", "Equals" };
        using var handler = new OllamaHandler(ResponseForNodes(expectedNodes));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        Program.OllamaTaskPlan plan = await Program.RequestPlanAsync(client, "test-model", library, expression);

        CollectionAssert.AreEqual(expectedNodes, plan.Tasks.Select(task => task.NodeName).ToArray());
        Assert.AreEqual(1, handler.RequestBodies.Count);
        AutomationSkill skill = Program.ComposeSkill(plan, expression, library);
        Assert.AreEqual(library.StartupTasks.Count + expectedNodes.Length, skill.Tasks.Count);
        Assert.AreEqual("openParenthesisButton", skill.Tasks[library.StartupTasks.Count + 3]
            .Target!.Value.EnumerateArray().Last().GetProperty("automationId").GetString());
        CollectionAssert.AreEqual(expectedNodes, skill.Tasks.Skip(library.StartupTasks.Count)
            .Select(task => task.Target!.Value.EnumerateArray().Last().GetProperty("name").GetString()).ToArray());
    }

    [TestMethod]
    public async Task ComposedSkillQueriesCalculatorResultByAutomationIdWithoutDynamicName()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));

        AutomationSkill skill = Program.ComposeSkill(Plan(("LeftClick", "num7Button")), "7", library);
        AutomationCompletionAssertion assertion = skill.CompletionAssertions.Single();
        JsonElement leaf = assertion.Target[assertion.Target.GetArrayLength() - 1];

        Assert.AreEqual("num7Button", skill.Tasks[^1].Target!.Value.EnumerateArray().Last().GetProperty("automationId").GetString());
        Assert.AreEqual("Calculator result", assertion.Name);
        Assert.AreEqual(AutomationCompletionAssertionKind.ElementExists, assertion.Kind);
        Assert.AreEqual("CalculatorResults", leaf.GetProperty("automationId").GetString());
        Assert.IsFalse(leaf.TryGetProperty("name", out _));
        AutomationSkill roundTrip = AutomationSkillJson.Deserialize(AutomationSkillJson.Serialize(skill));
        Assert.AreEqual("CalculatorResults", roundTrip.CompletionAssertions.Single().Target
            [roundTrip.CompletionAssertions.Single().Target.GetArrayLength() - 1].GetProperty("automationId").GetString());
    }

    [TestMethod]
    public async Task ModelSequenceIsNotRepairedOrRetried()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        using var handler = new OllamaHandler(ResponseForNodes(new[] { "Four", "Seven", "Plus", "Five", "Six", "Seven", "Equals" }));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        Program.OllamaTaskPlan plan = await Program.RequestPlanAsync(client, "test-model", library, "4.7 + 56.7");

        CollectionAssert.AreEqual(new[] { "Four", "Seven", "Plus", "Five", "Six", "Seven", "Equals" },
            plan.Tasks.Select(task => task.NodeName).ToArray());
        Assert.AreEqual(1, handler.RequestBodies.Count);
    }

    [TestMethod]
    public void ComposeSkillTrimsWhitespaceAroundLeafNodeNames()
    {
        AutomationSkill skill = Program.ComposeSkill(
            Plan(("LeftClick", " num7Button ")), "7", Library(Button("num7Button")));

        Assert.AreEqual("num7Button", skill.Tasks[^1].Target!.Value.EnumerateArray().Last().GetProperty("automationId").GetString());
    }

    private static string ResponseForNodes(string[] nodes) => JsonSerializer.Serialize(new
    {
        tasks = nodes.Select(node => new { uiTaskName = "LeftClick", nodeName = node })
    });

    [TestMethod]
    [DataRow("{}")]
    [DataRow("{\"tasks\":[{\"uiTaskName\":\"LeftClick\"}]}")]
    [DataRow("{\"tasks\":[],\"unexpected\":true}")]
    [DataRow("```json\n{}\n```")]
    public async Task InvalidOllamaResponseShapesAreRejected(string content)
    {
        using var handler = new OllamaHandler(content);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };
        await ExceptionAssert.ThrowsAsync<JsonException>(() =>
            Program.RequestPlanAsync(client, "test-model", Library(Button("num7Button")), "7"));
    }

    [TestMethod]
    public async Task OllamaHttpFailuresAreReported()
    {
        using var handler = new OllamaHandler("model missing", HttpStatusCode.NotFound);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };
        HttpRequestException error = await ExceptionAssert.ThrowsAsync<HttpRequestException>(() =>
            Program.RequestPlanAsync(client, "missing-model", Library(Button("num7Button")), "7"));
        StringAssert.Contains(error.Message, "404");
        StringAssert.Contains(error.Message, "model missing");
    }

    [TestMethod]
    public async Task LoadsUniqueLeavesRecursivelyWithNameFallback()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"CalculatorPlan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "nested"));
        try
        {
            var skill = new AutomationSkill { Tasks = new[] { Button("num7Button", leafName: "Seven"), Button(null, "Other") } };
            string json = AutomationSkillJson.Serialize(skill);
            await File.WriteAllTextAsync(Path.Combine(directory, "winui-skill.json"), json);
            await File.WriteAllTextAsync(Path.Combine(directory, "nested", "buttons.winui-skill.json"), json);
            await File.WriteAllTextAsync(Path.Combine(directory, "ignored.json"), "not a skill");

            Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(directory);

            CollectionAssert.AreEqual(new[] { "Other", "Seven" }, library.NodeNames);
            Assert.AreEqual(2, library.TasksByNodeName["num7Button"].Count);
            Assert.AreEqual(2, library.TasksByNodeName["Seven"].Count);
            Assert.AreEqual(2, library.StartupTasks.Count);
            Assert.AreEqual(json, AutomationSkillJson.Serialize(new AutomationSkill { Tasks = library.StartupTasks }));

            using var handler = new OllamaHandler(ResponseForNodes(new[] { "Seven" }));
            using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };
            await Program.RequestPlanAsync(client, "test-model", library, "7");
            using JsonDocument request = JsonDocument.Parse(handler.RequestBody!);
            string content = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!
                .Replace("\r\n", "\n", StringComparison.Ordinal);
            StringAssert.Contains(content,
                "Buttons: [{\"name\":\"Other\",\"automationId\":null},{\"name\":\"Seven\",\"automationId\":\"num7Button\"}]\n");
            CollectionAssert.AreEqual(new[] { new Program.RecordedButton("Other", null), new Program.RecordedButton("Seven", "num7Button") },
                library.Buttons.ToArray());

            await File.WriteAllTextAsync(Path.Combine(directory, "nested", "buttons.winui-skill.json"),
                AutomationSkillJson.Serialize(skill with { Tasks = skill.Tasks.Take(1).ToArray() }));
            InvalidDataException error = await ExceptionAssert.ThrowsAsync<InvalidDataException>(() => Program.LoadRecordedTasksAsync(directory));
            StringAssert.Contains(error.Message, "must contain at least two UI tasks");
        }
        finally
        {
            foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories)) File.Delete(file);
            Directory.Delete(Path.Combine(directory, "nested"));
            Directory.Delete(directory);
        }
    }

    [TestMethod]
    public async Task PlanPrependsRecordedLaunchAndPreservesOrderParametersAndHoverPaths()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        AutomationSkillTask source = library.TasksByNodeName["squareRootButton"][0];
        var plan = Plan(("LeftClick", "squareRootButton"), ("LeftClick", "num7Button"),
            ("LeftClick", "num7Button"), ("LeftClick", "equalButton"));

        AutomationSkill skill = Program.ComposeSkill(plan, "sqrt(77)", library);
        AutomationSkill roundTrip = AutomationSkillJson.Deserialize(AutomationSkillJson.Serialize(skill));

        Assert.AreEqual(6, roundTrip.Tasks.Count);
        AutomationSkill recording = AutomationSkillJson.Deserialize(
            await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks", "Calculator.winui-skill.json")));
        Assert.AreEqual(AutomationTaskAction.LeftClick, roundTrip.Tasks[0].Action);
        Assert.AreEqual("SearchButton", roundTrip.Tasks[0].Target!.Value.EnumerateArray().Last().GetProperty("automationId").GetString());
        Assert.AreEqual(AutomationTaskAction.KeyboardInput, roundTrip.Tasks[1].Action);
        Assert.AreEqual(AutomationSkillJson.Serialize(recording with { Tasks = recording.Tasks.Take(2).ToArray() }),
            AutomationSkillJson.Serialize(recording with { Tasks = roundTrip.Tasks.Take(2).ToArray() }));
        Assert.AreSame(library.StartupTasks[0], skill.Tasks[0]);
        Assert.AreSame(library.StartupTasks[1], skill.Tasks[1]);
        CollectionAssert.AreEqual(new[] { "squareRootButton", "num7Button", "num7Button", "equalButton" },
            roundTrip.Tasks.Skip(2).Select(task => task.Target!.Value.EnumerateArray().Last().GetProperty("automationId").GetString()).ToArray());
        Assert.AreEqual(source with { Action = AutomationTaskAction.LeftClick }, skill.Tasks[2]);
        Assert.AreEqual(AutomationTaskAction.MouseHover, source.Action);
        Assert.AreEqual("Calculator: sqrt(77)", roundTrip.Name);
        Assert.AreEqual(1, roundTrip.CompletionAssertions.Count);
    }

    [TestMethod]
    public void RepeatedCoordinatesDoNotMakeTheSameSelectorAmbiguous()
    {
        AutomationSkillTask first = Button("num7Button", x: 10);
        AutomationSkillTask second = Button("num7Button", x: 20);
        AutomationSkill skill = Program.ComposeSkill(Plan(("LeftClick", "num7Button")), "7", Library(first, second));

        Assert.AreEqual(first, skill.Tasks.Single());
        Assert.AreEqual(first.Target!.Value.GetRawText(), skill.Tasks.Single().Target!.Value.GetRawText());
    }

    [TestMethod]
    [DataRow("UnknownUiTask", "num7Button")]
    [DataRow("3002", "num7Button")]
    [DataRow("leftClick", "num7Button")]
    [DataRow("LeftClick", "missingButton")]
    [DataRow("LeftClick", null)]
    [DataRow("Drag", "num7Button")]
    [DataRow("KeyboardInput", "num7Button")]
    public void InvalidPlansAreRejected(string action, string? node)
    {
        ExceptionAssert.Throws<InvalidDataException>(() =>
            Program.ComposeSkill(Plan((action, node)), "7", Library(Button("num7Button"))));
    }

    [TestMethod]
    public void NodeLessKeyboardInputRequiresOneRecordedMatch()
    {
        var keyboard = new AutomationSkillTask { Action = AutomationTaskAction.KeyboardInput, KeyboardInputBase64 = "AA==" };
        var library = Library(Button("num7Button"));
        var plan = Plan(("KeyboardInput", null), ("LeftClick", "num7Button"));
        ExceptionAssert.Throws<InvalidDataException>(() => Program.ComposeSkill(plan, "7", library));
        library.NodeLessTasks.Add(keyboard);

        AutomationSkill skill = Program.ComposeSkill(plan, "7", library);
        Assert.AreEqual(keyboard, skill.Tasks[0]);
        Assert.AreEqual("AA==", AutomationSkillJson.Deserialize(AutomationSkillJson.Serialize(skill)).Tasks[0].KeyboardInputBase64);

        library.NodeLessTasks.Add(keyboard);
        ExceptionAssert.Throws<InvalidDataException>(() => Program.ComposeSkill(plan, "7", library));
    }

    [TestMethod]
    public void TrigonometryFunctionsPrependTrigShiftClick()
    {
        AutomationSkillTask trigButton = Button("trigButton") with { Action = AutomationTaskAction.MouseHover };
        AutomationSkillTask sine = Button("sinButton") with { Action = AutomationTaskAction.MouseHover };
        var library = new Program.RecordedTaskLibrary(
            new Dictionary<string, List<AutomationSkillTask>>(StringComparer.Ordinal)
            {
                ["trigButton"] = new() { trigButton },
                ["sinButton"] = new() { sine }
            },
            new List<AutomationSkillTask>(),
            new[] { "sinButton", "trigButton" },
            Array.Empty<AutomationSkillTask>())
        {
            CalculatorResultTarget = CalculatorResultTarget()
        };

        AutomationSkill skill = Program.ComposeSkill(
            Plan(("LeftClick", "sinButton")), "sin(90)", library);

        CollectionAssert.AreEqual(
            new[] { "trigButton", "sinButton" },
            skill.Tasks.Select(task => task.Target!.Value.EnumerateArray().Last().GetProperty("automationId").GetString()).ToArray());
        Assert.AreEqual(AutomationTaskAction.LeftClick, skill.Tasks[0].Action);
    }

    [TestMethod]
    public async Task RecordedTrigonometryNameCollisionStillResolvesTrigShiftByAutomationId()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));

        AutomationSkill skill = Program.ComposeSkill(
            Plan(("LeftClick", "Sine")), "sin(90)", library);

        string[] targetPaths = skill.Tasks
            .Skip(library.StartupTasks.Count)
            .Select(task => task.Target!.Value.GetRawText())
            .ToArray();
        StringAssert.Contains(targetPaths[0], "\"automationId\": \"trigButton\"");
        StringAssert.Contains(targetPaths[1], "\"automationId\": \"sinButton\"");
    }

    [TestMethod]
    public void GeneratedSkillFileNameIncludesSanitizedModelAndExpression()
    {
        string fileName = Program.CreateGeneratedSkillFileName("gemma4:e4b", "square root of (34 * 4.7)");

        StringAssert.StartsWith(fileName, "gemma4_e4b__square_root_of_(34_4.7)_");
        StringAssert.EndsWith(fileName, ".winui-skill.json");
        string timestamp = fileName.Substring("gemma4_e4b__square_root_of_(34_4.7)_".Length, 19);
        Assert.IsTrue(DateTime.TryParseExact(timestamp, "yyyy_MM_dd_HH_mm_ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
        Assert.IsFalse(fileName.Contains(':'));
        Assert.IsFalse(fileName.Contains('*'));
    }

    private static Program.OllamaTaskPlan Plan(params (string Action, string? Node)[] tasks) => new()
    {
        Tasks = tasks.Select(task => new Program.OllamaUiTask { UiTaskName = task.Action, NodeName = task.Node }).ToList()
    };

    private static Program.RecordedTaskLibrary Library(params AutomationSkillTask[] tasks) => new(
        new Dictionary<string, List<AutomationSkillTask>>(StringComparer.Ordinal) { ["num7Button"] = tasks.ToList() },
        new List<AutomationSkillTask>(), new[] { "num7Button" }, Array.Empty<AutomationSkillTask>())
    {
        Buttons = new[] { new Program.RecordedButton("num7Button", "num7Button") },
        CalculatorResultTarget = CalculatorResultTarget()
    };

    private static JsonElement CalculatorResultTarget() => JsonSerializer.SerializeToElement(new object[]
    {
        new { controlType = "Window", name = "Calculator", position = 2 },
        new { controlType = "Text", automationId = "CalculatorResults", name = "Display is 3", position = 2 }
    });

    private static AutomationSkillTask Button(string? id, string name = "Calculator", int x = 0, string? leafName = null) => new()
    {
        Action = AutomationTaskAction.LeftClick,
        Target = JsonSerializer.SerializeToElement(new object[]
        {
            new { controlType = "Window", name },
            new { controlType = "Button", automationId = id, name = leafName ?? id ?? name, x }
        }),
        OffsetX = 12,
        OffsetY = 8,
        DelayBeforeMilliseconds = 250
    };

    private sealed class OllamaHandler(string content, HttpStatusCode status = HttpStatusCode.OK, bool openAiResponse = false) : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }
        public List<string> RequestBodies { get; } = new();
        public Uri? RequestUri { get; private set; }
        public HttpMethod? Method { get; private set; }
        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            RequestBodies.Add(RequestBody);
            RequestUri = request.RequestUri;
            Method = request.Method;
            Authorization = request.Headers.Authorization?.ToString();
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(openAiResponse
                    ? JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content } } } })
                    : JsonSerializer.Serialize(new { message = new { role = "assistant", content } }))
            };
        }
    }
}