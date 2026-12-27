using System.Reflection;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class CSharpProjectExporterTests
{
    [TestMethod]
    public void EmptyRecordingCannotBeExported()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            CSharpProjectExporter.GenerateMethod(Array.Empty<RecordedUiTask>()));
    }

    [TestMethod]
    public void RepeatedTaskProducesOneMethodWithMinimumWaitInsteadOfRecordedDelays()
    {
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", true, false, true)
        {
            RecordedGapMs = 3064
        };

        string method = CSharpProjectExporter.GenerateMethod(new[] { task, task });

        Assert.AreEqual(1, method.Split("internal static void RunGeneratedAutomation").Length - 1);
        Assert.AreEqual(2, method.Split("automation.SendKeyboardInput(\"AQID\", true, true, false);").Length - 1);
        Assert.AreEqual(1, method.Split("sleep(250);").Length - 1);
        Assert.IsFalse(method.Contains("3064", StringComparison.Ordinal));
        StringAssert.Contains(method, "sleep ??= Thread.Sleep;");
        Assert.IsFalse(method.Contains("WaitForRecordedTime", StringComparison.Ordinal));
        Assert.IsFalse(method.Contains("Stopwatch", StringComparison.Ordinal));
        Assert.IsFalse(method.Contains("LocateWithRetry", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(EnumUiTaskName.KeyboardInput)]
    [DataRow(EnumUiTaskName.MouseWheel)]
    [DataRow(EnumUiTaskName.LeftClick)]
    [DataRow(EnumUiTaskName.RightClick)]
    [DataRow(EnumUiTaskName.LeftDblClick)]
    [DataRow(EnumUiTaskName.Drag)]
    [DataRow(EnumUiTaskName.MouseHover)]
    [DataRow(EnumUiTaskName.DefaultInvoke)]
    public void EveryTaskHasAWaitBetweenCompleteTaskBlocksOnly(EnumUiTaskName action)
    {
        var node = new UiTreeNode(null) { Tag = "Button", Name = "Save" };
        var task = action == EnumUiTaskName.KeyboardInput
            ? new RecordedUiTask(action, "AQID", false, false, false)
            : new RecordedUiTask(new List<UiTreeNode> { node }, action);

        string single = CSharpProjectExporter.GenerateMethod(new[] { task });
        string repeated = CSharpProjectExporter.GenerateMethod(new[] { task, task, task });

        Assert.IsFalse(single.Contains("sleep(250);", StringComparison.Ordinal));
        Assert.AreEqual(2, repeated.Split("sleep(250);").Length - 1);
        int lastLocatedOrder = -1;
        for (int order = 0; order < 3; order++)
        {
            string block = MainWindow.IndentCodeBlock(task.CreateCSCode(order, lastLocatedOrder), "\t");
            if (order > 0)
                StringAssert.Contains(repeated, "\tsleep(250);" + Environment.NewLine + block);
            if (order < 2)
                StringAssert.Contains(repeated, block + Environment.NewLine + "\tsleep(250);");
            if (action is not (EnumUiTaskName.KeyboardInput or EnumUiTaskName.MouseWheel))
                lastLocatedOrder = order;
        }
    }

    [TestMethod]
    public void MouseTasksShareOneSevenRetryHelper()
    {
        var node = new UiTreeNode(null) { Tag = "Button", Name = "Save" };
        var task = new RecordedUiTask(new List<UiTreeNode> { node }, EnumUiTaskName.LeftClick);

        string method = CSharpProjectExporter.GenerateMethod(new[] { task, task });

        Assert.AreEqual(1, method.Split("UiLocateResult LocateWithRetry(string nodePath)").Length - 1);
        Assert.AreEqual(1, method.Split("automation.Locate(").Length - 1);
        StringAssert.Contains(method, "LocateWithRetry(json0);");
        StringAssert.Contains(method, "LocateWithRetry(json1);");
        StringAssert.Contains(method, "UiRectangle? previousBounds = null;");
        StringAssert.Contains(method, "if (retries == 7 || (located.Found && located.Bounds == previousBounds))");
        StringAssert.Contains(method, "previousBounds = located.Found ? located.Bounds : null;");
        StringAssert.Contains(method, "catch (UiAutomationException exception) when (retries < 7)");
        StringAssert.Contains(method, "Console.WriteLine(exception.Message);");
        StringAssert.Contains(method, "Console.WriteLine($\"Retrying locate ({retries}/7)...\");");
        StringAssert.Contains(method, "sleep(previousBounds.HasValue ? 200 : 1000);");
        Assert.IsFalse(method.Contains("WaitForRecordedTime", StringComparison.Ordinal));
    }

    [TestMethod]
    public void MethodPassesSelectorOmissionsThroughWithoutChangingRecording()
    {
        var node = new UiTreeNode(null)
        {
            Tag = "Button",
            Name = "Save",
            ClassName = "ButtonClass",
            AutomationId = "saveButton"
        };
        var task = new RecordedUiTask(new List<UiTreeNode> { node }, EnumUiTaskName.LeftClick);
        string original = task.GetJson();

        string method = CSharpProjectExporter.GenerateMethod(new[] { task }, true, true, true);

        StringAssert.Contains(method, MainWindow.IndentCodeBlock(task.CreateCSCode(0, 0, true, true, true), "\t"));
        StringAssert.Contains(method, "saveButton");
        StringAssert.Contains(method, "ButtonClass");
        StringAssert.Contains(method, "\"omit\":7");
        Assert.AreEqual(original, task.GetJson());
    }

    [TestMethod]
    [DataRow(EnumUiTaskName.LeftClick)]
    [DataRow(EnumUiTaskName.RightClick)]
    [DataRow(EnumUiTaskName.LeftDblClick)]
    [DataRow(EnumUiTaskName.Drag)]
    [DataRow(EnumUiTaskName.MouseHover)]
    [DataRow(EnumUiTaskName.DefaultInvoke)]
    public void WheelsReuseLastTargetAcrossKeyboardAndConsecutiveWheels(EnumUiTaskName action)
    {
        var node = new UiTreeNode(null) { Tag = "Group", Name = "Overlay" };
        var click = new RecordedUiTask(new List<UiTreeNode> { node }, EnumUiTaskName.LeftClick);
        var target = new RecordedUiTask(new List<UiTreeNode> { node }, action);
        var keyboard = new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", false, false, false);
        var wheel = new RecordedUiTask(new List<UiTreeNode>(), EnumUiTaskName.MouseWheel);

        string method = CSharpProjectExporter.GenerateMethod(new[] { click, keyboard, wheel, wheel, target, wheel });

        Assert.AreEqual(2, method.Split("automation.PerformMouseAction(UiAction.MouseWheel, located0.Bounds,").Length - 1);
        StringAssert.Contains(method, "automation.PerformMouseAction(UiAction.MouseWheel, located4.Bounds,");
        Assert.AreEqual(2, method.Split("= LocateWithRetry(json").Length - 1);
        Assert.IsFalse(method.Contains("[]", StringComparison.Ordinal));
        Assert.IsFalse(method.Contains("located2", StringComparison.Ordinal));
        Assert.IsFalse(method.Contains("located3", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WheelOnlyRecordingNeedsNeitherLookupHelperNorTargetVariable()
    {
        var wheel = new RecordedUiTask(new List<UiTreeNode>(), EnumUiTaskName.MouseWheel);

        string method = CSharpProjectExporter.GenerateMethod(new[] { wheel, wheel });

        Assert.AreEqual(2, method.Split("automation.PerformMouseAction(UiAction.MouseWheel, default,").Length - 1);
        Assert.IsFalse(method.Contains("LocateWithRetry", StringComparison.Ordinal));
        Assert.IsFalse(method.Contains("located", StringComparison.Ordinal));
        Assert.AreEqual(1, method.Split("sleep(250);").Length - 1);
    }

    [TestMethod]
    public void LeadingWheelUsesDefaultBoundsThenFollowingWheelUsesLocatedTarget()
    {
        var wheel = new RecordedUiTask(new List<UiTreeNode>(), EnumUiTaskName.MouseWheel);
        var node = new UiTreeNode(null) { Tag = "Group", Name = "Overlay" };
        var click = new RecordedUiTask(new List<UiTreeNode> { node }, EnumUiTaskName.LeftClick);

        string method = CSharpProjectExporter.GenerateMethod(new[] { wheel, click, wheel });

        StringAssert.Contains(method, "automation.PerformMouseAction(UiAction.MouseWheel, default,");
        StringAssert.Contains(method, "automation.PerformMouseAction(UiAction.MouseWheel, located1.Bounds,");
        Assert.AreEqual(1, method.Split("= LocateWithRetry(json").Length - 1);
        Assert.IsFalse(method.Contains("located0", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ProgramIncludesEntryPointAdapterAndRecordedMethodWithoutPlaceholder()
    {
        string method = CSharpProjectExporter.GenerateMethod(new[]
        {
            new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", false, false, false)
        });

        string program = CSharpProjectExporter.GenerateProgram(method);

        StringAssert.Contains(program, "using UiAutomation.Windows;");
        StringAssert.Contains(program, "[STAThread]");
        StringAssert.Contains(program, "using var automation = new WinUiAutomation();");
        StringAssert.Contains(program, "RunGeneratedAutomation(new WinUiAutomationAdapter(automation));");
        StringAssert.Contains(program, "internal interface IGeneratedAutomation");
        StringAssert.Contains(program, "private sealed class WinUiAutomationAdapter : IGeneratedAutomation");
        StringAssert.Contains(program, MainWindow.IndentCodeBlock(method, "    "));
        Assert.AreEqual(1, program.Split("internal static void RunGeneratedAutomation").Length - 1);
        Assert.IsFalse(program.Contains("Record UI tasks in Studio", StringComparison.Ordinal));
        Assert.IsFalse(program.Contains("<generated-automation>", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ProjectReferencesMatchingPackageAndWindowsX64Runtime()
    {
        XDocument project = XDocument.Parse(CSharpProjectExporter.GenerateProject());
        XElement properties = project.Root!.Element("PropertyGroup")!;
        XElement package = project.Descendants("PackageReference").Single();
        string version = typeof(UiAutomation.Windows.WinUiAutomation).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

        Assert.AreEqual("Microsoft.NET.Sdk", project.Root.Attribute("Sdk")!.Value);
        Assert.AreEqual("Exe", properties.Element("OutputType")!.Value);
        Assert.AreEqual("net10.0-windows", properties.Element("TargetFramework")!.Value);
        Assert.AreEqual("enable", properties.Element("Nullable")!.Value);
        Assert.AreEqual("enable", properties.Element("ImplicitUsings")!.Value);
        Assert.AreEqual("x64", properties.Element("PlatformTarget")!.Value);
        Assert.AreEqual("win-x64", properties.Element("RuntimeIdentifier")!.Value);
        Assert.AreEqual("UiAutomation.Windows", package.Attribute("Include")!.Value);
        Assert.AreEqual(version, package.Attribute("Version")!.Value);
        Assert.IsFalse(project.ToString().Contains("__UIAUTOMATION_PACKAGE_VERSION__", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ExportCreatesProjectDirectoryAndCompleteSource()
    {
        string directory = Path.Combine(Path.GetTempPath(), "WinUiAutomation.ExportTests", Guid.NewGuid().ToString("N"));
        try
        {
            string projectPath = Path.Combine(directory, "Recording.csproj");
            string method = CSharpProjectExporter.GenerateMethod(new[]
            {
                new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", false, false, false)
            });

            CSharpProjectExporter.WriteProject(projectPath, method);

            Assert.AreEqual(CSharpProjectExporter.GenerateProject(), File.ReadAllText(projectPath));
            Assert.AreEqual(CSharpProjectExporter.GenerateProgram(method), File.ReadAllText(Path.Combine(directory, "Program.cs")));
            CollectionAssert.AreEquivalent(new[] { "Program.cs", "Recording.csproj" },
                Directory.GetFiles(directory).Select(Path.GetFileName).ToArray());
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("Program.cs")]
    [DataRow("Recording.csproj")]
    public void ExportWithoutConfirmationNeverOverwritesExistingSourceOrProject(string existingFile)
    {
        string directory = Path.Combine(Path.GetTempPath(), "WinUiAutomation.ExportTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string existingPath = Path.Combine(directory, existingFile);
            File.WriteAllText(existingPath, "original content");

            Assert.ThrowsExactly<IOException>(() => CSharpProjectExporter.WriteProject(
                Path.Combine(directory, "Recording.csproj"), "unused"));

            Assert.AreEqual("original content", File.ReadAllText(existingPath));
            Assert.AreEqual(1, Directory.GetFiles(directory).Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    [DataRow(true, true, true)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(true, true, false)]
    public void ExportRequiresOneConfirmationForExactlyTheExistingOutputs(bool hasProject, bool hasProgram, bool approve)
    {
        string directory = Directory.CreateTempSubdirectory("StudioExport-").FullName;
        try
        {
            string project = Path.Combine(directory, "Recording.csproj");
            string program = Path.Combine(directory, "Program.cs");
            string notes = Path.Combine(directory, "notes.txt");
            File.WriteAllText(notes, "keep");
            var existing = new List<string>();
            if (hasProject) existing.Add(project);
            if (hasProgram) existing.Add(program);
            foreach (string file in existing) File.WriteAllText(file, "original");
            int prompts = 0;

            bool saved = CSharpProjectExporter.WriteProject(project, "method", files =>
            {
                prompts++;
                CollectionAssert.AreEquivalent(existing, files.ToArray());
                return approve;
            });

            Assert.AreEqual(1, prompts);
            Assert.AreEqual(approve, saved);
            Assert.AreEqual("keep", File.ReadAllText(notes));
            if (approve)
            {
                Assert.AreEqual(CSharpProjectExporter.GenerateProject(), File.ReadAllText(project));
                Assert.AreEqual(CSharpProjectExporter.GenerateProgram("method"), File.ReadAllText(program));
            }
            else
            {
                Assert.AreEqual(existing.Count + 1, Directory.GetFiles(directory).Length);
                foreach (string file in existing) Assert.AreEqual("original", File.ReadAllText(file));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void ExportDoesNotOverwriteFilesCreatedDuringConfirmation()
    {
        string directory = Directory.CreateTempSubdirectory("StudioExport-").FullName;
        try
        {
            string project = Path.Combine(directory, "Recording.csproj");
            string program = Path.Combine(directory, "Program.cs");
            File.WriteAllText(project, "original");
            Assert.ThrowsExactly<IOException>(() => CSharpProjectExporter.WriteProject(project, "method", _ =>
            {
                File.WriteAllText(program, "new file");
                return true;
            }));
            Assert.AreEqual("original", File.ReadAllText(project));
            Assert.AreEqual("new file", File.ReadAllText(program));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
