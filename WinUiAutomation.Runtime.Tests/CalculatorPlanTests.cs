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
    public async Task OllamaReceivesNamesEnumsAndExpressionAndReturnsOrderedPlan()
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
        string content = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
        StringAssert.Contains(content, "Expression: 7\n");
        StringAssert.Contains(content, "Leaf node names: [\"num7Button\"]\n");
        Assert.IsFalse(content.Contains("UiTaskNames:", StringComparison.Ordinal));
        Assert.IsFalse(content.Contains("Recorded controls:", StringComparison.Ordinal));
        Assert.IsFalse(content.Contains("Reusable tasks without a node:", StringComparison.Ordinal));
        StringAssert.Contains(request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!,
            "or reuse the launch keyboard task");
        Assert.AreEqual(0, request.RootElement.GetProperty("options").GetProperty("temperature").GetInt32());
        Assert.AreEqual(1, plan.Tasks.Count);
        Assert.AreEqual("LeftClick", plan.Tasks[0].UiTaskName);
        Assert.AreEqual("num7Button", plan.Tasks[0].NodeName);
    }

    [TestMethod]
    public async Task CompoundExpressionPromptIncludesControlLabelsAndArithmeticPrerequisites()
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
        string user = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
        StringAssert.Contains(user, $"Expression: {expression}\n");
        using JsonDocument mapping = JsonDocument.Parse(user.Split("Button-name mapping (semantic key to supplied node name): ")[1].Split('\n')[0]);
        Assert.AreEqual("Left parenthesis", mapping.RootElement.GetProperty("openParenthesisButton").GetString());
        Assert.AreEqual("Natural log", mapping.RootElement.GetProperty("logBaseEButton").GetString());
        Assert.AreEqual("Decimal separator", mapping.RootElement.GetProperty("decimalSeparatorButton").GetString());
        StringAssert.Contains(user, "Available UI tasks: KeyboardInput, LeftClick, RightClick, LeftDblClick, Drag, MouseWheel, MouseHover, DefaultInvoke\n");
        Assert.IsFalse(user.Contains("UnknownUiTask", StringComparison.Ordinal));
        StringAssert.Contains(user, "Return {\"tokens\":[...],\"tasks\":[...]}");
        StringAssert.Contains(user, "Required plan prefix (must appear first, in this order):");
        Assert.IsFalse(user.Contains("Recorded controls:", StringComparison.Ordinal));
        Assert.IsFalse(user.Contains("Reusable tasks without a node:", StringComparison.Ordinal));
        StringAssert.Contains(system, "it already includes Clear, so do not clear again");
        StringAssert.Contains(system, "4.7 -> num4Button, decimalSeparatorButton, num7Button, equalButton");
        StringAssert.Contains(system, "sqrt(2 * 3 + ln(8.5)) -> openParenthesisButton, num2Button, multiplyButton, num3Button, plusButton, num8Button, decimalSeparatorButton, num5Button, logBaseEButton, closeParenthesisButton, equalButton, squareRootButton, equalButton");
        StringAssert.Contains(system, "pi is piButton, never digits");
        StringAssert.Contains(system, "A simple argument such as ln(56.7) needs no parentheses");
        StringAssert.Contains(system, "Whitespace does not determine grouping");
        StringAssert.Contains(system, "Never press equalButton inside an unfinished surrounding expression");
        StringAssert.Contains(system, "Each task object must contain exactly uiTaskName and nodeName -- never add text");
        StringAssert.Contains(system, "return {\"tokens\": [...], \"tasks\": []}");
    }

    [TestMethod]
    public async Task EmptyPlansAreRejectedWithoutRetry()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        using var handler = new OllamaHandler("{\"tasks\":[]}");
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        InvalidDataException error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() =>
            Program.RequestPlanAsync(client, "test-model", library, "ln(7)"));

        StringAssert.Contains(error.Message, "between 1 and 512 non-null UI tasks");
        Assert.AreEqual(1, handler.RequestBodies.Count);
    }

    [TestMethod]
    public async Task MissingNestedFunctionButtonIsRejectedAfterRetries()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        using var handler = new OllamaHandler(ResponseForNodes(new[] { "Seven", "Equals" }));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        InvalidDataException error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() =>
            Program.RequestPlanAsync(client, "test-model", library, "ln(7)"));

        StringAssert.Contains(error.Message, "require 'logBaseEButton'");
        Assert.AreEqual(3, handler.RequestBodies.Count);
    }

    [TestMethod]
    public async Task ReportedCompoundPlanIsRegeneratedWithoutGuessingParenthesisPlacement()
    {
        const string expression = "square root of (34 * 4.7 * pi + ln(56.7))";
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        string[] faultyNodes = { "Open Navigation", "Scientific Calculator", "Clear", "Three", "Four",
            "Multiply by", "Four", "Seven", "Multiply by", "Pi", "Plus", "Five", "Six", "Seven",
            "Natural log", "Right parenthesis", "Equals", "Square root", "Equals" };
        string[] expectedNodes = { "Open Navigation", "Scientific Calculator", "Clear", "Left parenthesis",
            "Three", "Four", "Multiply by", "Four", "Decimal separator", "Seven", "Multiply by", "Pi",
            "Plus", "Five", "Six", "Decimal separator", "Seven", "Natural log", "Right parenthesis",
            "Equals", "Square root", "Equals" };
        using var handler = new OllamaHandler(ResponseForNodes(expectedNodes));
        handler.Responses.Enqueue(ResponseForNodes(faultyNodes));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        Program.OllamaTaskPlan plan = await Program.RequestPlanAsync(client, "test-model", library, expression);

        CollectionAssert.AreEqual(expectedNodes, plan.Tasks.Select(task => task.NodeName).ToArray());
        Assert.AreEqual(2, handler.RequestBodies.Count);
        using JsonDocument retry = JsonDocument.Parse(handler.RequestBodies[1]);
        JsonElement messages = retry.RootElement.GetProperty("messages");
        Assert.AreEqual(4, messages.GetArrayLength());
        Assert.AreEqual("assistant", messages[2].GetProperty("role").GetString());
        Assert.AreEqual(ResponseForNodes(faultyNodes), messages[2].GetProperty("content").GetString());
        StringAssert.Contains(messages[3].GetProperty("content").GetString()!, "parentheses must balance");
        StringAssert.Contains(messages[1].GetProperty("content").GetString()!, expression);
        AutomationSkill skill = Program.ComposeSkill(plan, expression, library);
        Assert.AreEqual(library.StartupTasks.Count + expectedNodes.Length, skill.Tasks.Count);
        Assert.AreEqual("openParenthesisButton", skill.Tasks[library.StartupTasks.Count + 3]
            .Target!.Value.EnumerateArray().Last().GetProperty("automationId").GetString());
    }

    [DataTestMethod]
    [DataRow("Left parenthesis", "Seven")]
    [DataRow("Right parenthesis", "Left parenthesis")]
    public async Task InvalidParenthesesRemainRejectedAfterThreeAttempts(string first, string second)
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        string[] nodes = first == "Left parenthesis" ? new[] { first, second } : new[] { first, second, "Seven" };
        using var handler = new OllamaHandler(ResponseForNodes(nodes));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        InvalidDataException error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() =>
            Program.RequestPlanAsync(client, "test-model", library, "(7)"));

        StringAssert.Contains(error.Message, first == "Left parenthesis" ? "parentheses must balance" : "before its matching");
        Assert.AreEqual(3, handler.RequestBodies.Count);
        using JsonDocument final = JsonDocument.Parse(handler.RequestBodies[2]);
        Assert.AreEqual(6, final.RootElement.GetProperty("messages").GetArrayLength());
    }

    [TestMethod]
    public async Task MissingDecimalSeparatorsAreStillRepairedWithoutRegeneration()
    {
        Program.RecordedTaskLibrary library = await Program.LoadRecordedTasksAsync(
            Path.Combine(AppContext.BaseDirectory, "RecordedUiTasks"));
        using var handler = new OllamaHandler(ResponseForNodes(new[] { "Four", "Seven", "Plus", "Five", "Six", "Seven", "Equals" }));
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };

        Program.OllamaTaskPlan plan = await Program.RequestPlanAsync(client, "test-model", library, "4.7 + 56.7");

        CollectionAssert.AreEqual(new[] { "Four", "Decimal separator", "Seven", "Plus", "Five", "Six", "Decimal separator", "Seven", "Equals" },
            plan.Tasks.Select(task => task.NodeName).ToArray());
        Assert.AreEqual(1, handler.RequestBodies.Count);
    }

    private static string ResponseForNodes(string[] nodes) => JsonSerializer.Serialize(new
    {
        tasks = nodes.Select(node => new { uiTaskName = "LeftClick", nodeName = node })
    });

    [DataTestMethod]
    [DataRow("{}")]
    [DataRow("{\"tasks\":[{\"uiTaskName\":\"LeftClick\"}]}")]
    [DataRow("{\"tasks\":[],\"unexpected\":true}")]
    [DataRow("```json\n{}\n```")]
    public async Task InvalidOllamaResponseShapesAreRejected(string content)
    {
        using var handler = new OllamaHandler(content);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };
        await Assert.ThrowsExceptionAsync<JsonException>(() =>
            Program.RequestPlanAsync(client, "test-model", Library(Button("num7Button")), "7"));
    }

    [TestMethod]
    public async Task OllamaHttpFailuresAreReported()
    {
        using var handler = new OllamaHandler("model missing", HttpStatusCode.NotFound);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:11434/") };
        HttpRequestException error = await Assert.ThrowsExceptionAsync<HttpRequestException>(() =>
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

            await File.WriteAllTextAsync(Path.Combine(directory, "nested", "buttons.winui-skill.json"),
                AutomationSkillJson.Serialize(skill with { Tasks = skill.Tasks.Take(1).ToArray() }));
            InvalidDataException error = await Assert.ThrowsExceptionAsync<InvalidDataException>(() => Program.LoadRecordedTasksAsync(directory));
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
        Assert.AreEqual(0, roundTrip.CompletionAssertions.Count);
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

    [DataTestMethod]
    [DataRow("UnknownUiTask", "num7Button")]
    [DataRow("3002", "num7Button")]
    [DataRow("leftClick", "num7Button")]
    [DataRow("LeftClick", "missingButton")]
    [DataRow("LeftClick", null)]
    [DataRow("Drag", "num7Button")]
    [DataRow("KeyboardInput", "num7Button")]
    public void InvalidPlansAreRejected(string action, string? node)
    {
        Assert.ThrowsException<InvalidDataException>(() =>
            Program.ComposeSkill(Plan((action, node)), "7", Library(Button("num7Button"))));
    }

    [TestMethod]
    public void EmptyOversizedAndAmbiguousPlansAreRejected()
    {
        var library = Library(Button("num7Button"));
        Assert.ThrowsException<InvalidDataException>(() => Program.ComposeSkill(Plan(), "7", library));
        Assert.ThrowsException<InvalidDataException>(() => Program.ComposeSkill(
            Plan(Enumerable.Repeat(("LeftClick", (string?)"num7Button"), 513).ToArray()), "7", library));
        Assert.AreEqual(512, Program.ComposeSkill(
            Plan(Enumerable.Repeat(("LeftClick", (string?)"num7Button"), 512).ToArray()), "7", library).Tasks.Count);
        Assert.ThrowsException<InvalidDataException>(() => Program.ComposeSkill(
            Plan(("LeftClick", "num7Button")), "7", Library(Button("num7Button"), Button("num7Button", "Other"))));
    }

    [TestMethod]
    public void NodeLessKeyboardInputRequiresOneRecordedMatch()
    {
        var keyboard = new AutomationSkillTask { Action = AutomationTaskAction.KeyboardInput, KeyboardInputBase64 = "AA==" };
        var library = Library(Button("num7Button"));
        var plan = Plan(("KeyboardInput", null), ("LeftClick", "num7Button"));
        Assert.ThrowsException<InvalidDataException>(() => Program.ComposeSkill(plan, "7", library));
        library.NodeLessTasks.Add(keyboard);

        AutomationSkill skill = Program.ComposeSkill(plan, "7", library);
        Assert.AreEqual(keyboard, skill.Tasks[0]);
        Assert.AreEqual("AA==", AutomationSkillJson.Deserialize(AutomationSkillJson.Serialize(skill)).Tasks[0].KeyboardInputBase64);

        library.NodeLessTasks.Add(keyboard);
        Assert.ThrowsException<InvalidDataException>(() => Program.ComposeSkill(plan, "7", library));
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
            Array.Empty<AutomationSkillTask>());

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
        new List<AutomationSkillTask>(), new[] { "num7Button" }, Array.Empty<AutomationSkillTask>());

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

    private sealed class OllamaHandler(string content, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }
        public List<string> RequestBodies { get; } = new();
        public Queue<string> Responses { get; } = new();
        public Uri? RequestUri { get; private set; }
        public HttpMethod? Method { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            RequestBodies.Add(RequestBody);
            RequestUri = request.RequestUri;
            Method = request.Method;
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { message = new { role = "assistant", content = Responses.Count > 0 ? Responses.Dequeue() : content } }))
            };
        }
    }
}