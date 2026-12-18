using System;
using System.Collections.Generic;
using System.IO;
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
            code.AppendLine();

            int focusedOrder = 0;
            for (int order = 0; order < tasks.Count; order++)
            {
                RecordedUiTask task = tasks[order];
                if (task.UiTaskName == EnumUiTaskName.LeftClick)
                    focusedOrder = order;

                code.AppendLine(MainWindow.IndentCodeBlock(task.CreateCSCode(order, focusedOrder,
                    removeName, removeClassName, removeAutoId), "\t"));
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

        internal static void WriteProject(string projectPath, string method)
        {
            projectPath = Path.GetFullPath(projectPath);
            string directory = Path.GetDirectoryName(projectPath);
            string programPath = Path.Combine(directory, "Program.cs");
            if (File.Exists(projectPath) || File.Exists(programPath))
                throw new IOException("Choose a new folder: the selected project or Program.cs already exists. No files were overwritten.");

            string program = GenerateProgram(method);
            string project = GenerateProject();
            Directory.CreateDirectory(directory);
            WriteNewFile(programPath, program);
            WriteNewFile(projectPath, project);
        }

        private static string ReadTemplate(string name)
        {
            using Stream stream = typeof(CSharpProjectExporter).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Missing generated C# app template: {name}.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static void WriteNewFile(string path, string contents)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(contents);
        }
    }
}
