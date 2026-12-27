using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace WinUiAutomation.Studio
{
    internal static class CSharpProjectExporter
    {
        internal static string GenerateMethod(IReadOnlyList<RecordedUiTask> tasks,
            bool removeName = false, bool removeClassName = false, bool removeAutoId = false)
        {
            if (tasks.Count == 0)
                throw new InvalidOperationException("Record or load UI tasks before exporting a C# project.");

            var code = new StringBuilder();
            code.AppendLine("internal static void RunGeneratedAutomation(IGeneratedAutomation automation, Action<int>? sleep = null)");
            code.AppendLine("{");
            code.AppendLine("\tsleep ??= Thread.Sleep;");
            if (tasks.Any(task => task.UiTaskName is not (EnumUiTaskName.KeyboardInput or EnumUiTaskName.MouseWheel)))
            {
                code.AppendLine();
                code.AppendLine("\tUiLocateResult LocateWithRetry(string nodePath)");
                code.AppendLine("\t{");
                code.AppendLine("\t\tint retries = 0;");
                code.AppendLine("\t\tUiRectangle? previousBounds = null;");
                code.AppendLine("\t\twhile (true)");
                code.AppendLine("\t\t{");
                code.AppendLine("\t\t\ttry");
                code.AppendLine("\t\t\t{");
                code.AppendLine("\t\t\t\tUiLocateResult located = automation.Locate(nodePath, new UiLocateOptions { Flash = true });");
                code.AppendLine("\t\t\t\tif (retries == 7 || (located.Found && located.Bounds == previousBounds))");
                code.AppendLine("\t\t\t\t\treturn located;");
                code.AppendLine("\t\t\t\tpreviousBounds = located.Found ? located.Bounds : null;");
                code.AppendLine("\t\t\t}");
                code.AppendLine("\t\t\tcatch (UiAutomationException exception) when (retries < 7)");
                code.AppendLine("\t\t\t{");
                code.AppendLine("\t\t\t\tConsole.WriteLine(exception.Message);");
                code.AppendLine("\t\t\t\tpreviousBounds = null;");
                code.AppendLine("\t\t\t}");
                code.AppendLine();
                code.AppendLine("\t\t\tretries++;");
                code.AppendLine("\t\t\tConsole.WriteLine($\"Retrying locate ({retries}/7)...\");");
                code.AppendLine("\t\t\tsleep(previousBounds.HasValue ? 200 : 1000);");
                code.AppendLine("\t\t}");
                code.AppendLine("\t}");
            }
            code.AppendLine();

            int lastLocatedOrder = -1;
            for (int order = 0; order < tasks.Count; order++)
            {
                RecordedUiTask task = tasks[order];

                if (order > 0)
                    code.AppendLine("\tsleep(250);");
                code.AppendLine(MainWindow.IndentCodeBlock(task.CreateCSCode(order, lastLocatedOrder,
                    removeName, removeClassName, removeAutoId), "\t"));
                if (task.UiTaskName is not (EnumUiTaskName.KeyboardInput or EnumUiTaskName.MouseWheel))
                    lastLocatedOrder = order;
            }

            code.AppendLine("}");
            return code.ToString();
        }

        internal static string GenerateProgram(string method)
        {
            const string startMarker = "    // <generated-automation>";
            const string endMarker = "    // </generated-automation>";
            string template = ReadTemplate("GeneratedApp.Program.cs");
            int start = template.IndexOf(startMarker, StringComparison.Ordinal);
            int end = template.IndexOf(endMarker, StringComparison.Ordinal);
            if (start < 0 || end <= start)
                throw new InvalidOperationException("The generated C# app template is missing its method markers.");

            return template.Substring(0, start) + MainWindow.IndentCodeBlock(method, "    ") +
                template.Substring(end + endMarker.Length);
        }

        internal static string GenerateProject()
        {
            string version = typeof(UiAutomation.Windows.WinUiAutomation).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(version))
                throw new InvalidOperationException("Unable to determine the UiAutomation.Windows NuGet package version.");

            return ReadTemplate("GeneratedApp.csproj")
                .Replace("__UIAUTOMATION_PACKAGE_VERSION__", version.Split('+')[0]);
        }

        internal static bool WriteProject(string projectPath, string method, Func<IReadOnlyList<string>, bool> confirmOverwrite = null)
        {
            projectPath = Path.GetFullPath(projectPath);
            if (!string.Equals(Path.GetExtension(projectPath), ".csproj", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a C# project file with the .csproj extension.", nameof(projectPath));
            string directory = Path.GetDirectoryName(projectPath);
            string programPath = Path.Combine(directory, "Program.cs");
            string[] existing = new[] { projectPath, programPath }.Where(File.Exists).ToArray();
            if (existing.Length > 0)
            {
                if (confirmOverwrite == null)
                    throw new IOException("The selected project or Program.cs already exists. No files were overwritten.");
                if (!confirmOverwrite(existing))
                    return false;
            }

            string program = GenerateProgram(method);
            string project = GenerateProject();
            Directory.CreateDirectory(directory);
            // Open both destinations before truncating either. Never overwrite a newly appeared file.
            using var existingProject = OpenExisting(projectPath);
            using var existingProgram = OpenExisting(programPath);
            using var projectFile = existingProject ?? File.Open(projectPath, FileMode.CreateNew, FileAccess.Write);
            using var programFile = existingProgram ?? File.Open(programPath, FileMode.CreateNew, FileAccess.Write);
            WriteFile(programFile, program);
            WriteFile(projectFile, project);
            return true;

            FileStream OpenExisting(string path) => existing.Contains(path) ? File.Open(path, FileMode.Open, FileAccess.Write) : null;
        }

        private static string ReadTemplate(string name)
        {
            using Stream stream = typeof(CSharpProjectExporter).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Missing generated C# app template: {name}.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static void WriteFile(FileStream stream, string contents)
        {
            stream.SetLength(0);
            stream.Write(Encoding.UTF8.GetBytes(contents));
        }
    }
}
