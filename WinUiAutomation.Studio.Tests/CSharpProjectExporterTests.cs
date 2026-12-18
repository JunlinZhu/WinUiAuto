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
    public void RepeatedTaskStillProducesOneMethodAndPreservesDelays()
    {
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", true, false, true)
        {
            RecordedGapMs = 250
        };

        string method = CSharpProjectExporter.GenerateMethod(new[] { task, task });

        Assert.AreEqual(1, method.Split("internal static void RunGeneratedAutomation").Length - 1);
        Assert.AreEqual(2, method.Split("automation.SendKeyboardInput(\"AQID\", true, true, false);").Length - 1);
        Assert.AreEqual(1, method.Split("sleep(250);").Length - 1);
        StringAssert.Contains(method, "sleep ??= Thread.Sleep;");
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
        Assert.IsFalse(method.Contains("saveButton", StringComparison.Ordinal));
        Assert.IsFalse(method.Contains("ButtonClass", StringComparison.Ordinal));
        Assert.AreEqual(original, task.GetJson());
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
    public void ExportNeverOverwritesExistingSourceOrProject(string existingFile)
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
}
