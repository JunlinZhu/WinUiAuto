namespace WinUiAutomation.Studio
{
    using System;
    using System.ComponentModel;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text.Json;
    using WinUiAutomation.Runtime;

    class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            NativeMethods.SetProcessDPIAware();
            if (HasSkillFileArgument(args))
            {
                InitializeConsole();
                if (args.Length != 1)
                {
                    Console.Error.WriteLine("Usage: WinUiAutomation.Studio.exe <path-to-skill.json>");
                    return 2;
                }

                try
                {
                    RecordedUiTask.ReadRecordedUiTask(args[0]);
                    PlaybackResult result = VerifyNodePath.StartVerifyThread(
                        taskCompleted: task => Console.WriteLine(FormatTaskResult(task)),
                        initializeAutomation: true).GetAwaiter().GetResult();
                    Console.WriteLine($"Playback finished: {result.SucceededCount}/{result.Tasks.Count} tasks succeeded; canceled: {result.WasCanceled}.");
                    return !result.WasCanceled && result.SucceededCount == result.Tasks.Count ? 0 : 1;
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine($"Unable to run skill: {exception.Message}");
                    return 1;
                }
            }

            var app = new App();
            app.InitializeComponent();
            app.Run();
            return 0;
        }

        internal static bool HasSkillFileArgument(string[] args)
        {
            return Array.Exists(args, arg => arg.EndsWith("skill.json", StringComparison.OrdinalIgnoreCase));
        }

        internal static string FormatTaskResult(PlaybackTaskResult result)
        {
            string description = result.Task.Action.ToString();
            if (!string.IsNullOrWhiteSpace(result.Task.NodePath))
            {
                using JsonDocument document = JsonDocument.Parse(result.Task.NodePath);
                if (document.RootElement.GetArrayLength() > 0)
                {
                    JsonElement target = document.RootElement[document.RootElement.GetArrayLength() - 1];
                    if (target.TryGetProperty("controlType", out JsonElement type) && !string.IsNullOrWhiteSpace(type.GetString()))
                    {
                        description += $" on {EscapeConsoleText(type.GetString())}";
                    }
                    if (target.TryGetProperty("name", out JsonElement name) && !string.IsNullOrWhiteSpace(name.GetString()))
                    {
                        description += $" \"{EscapeConsoleText(name.GetString())}\"";
                    }
                }
            }
            return $"Task {result.Index + 1}: {description}: {result.Status}";
        }

        private static string EscapeConsoleText(string text)
        {
            return text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        private static void InitializeConsole()
        {
            // Preserve pipes supplied by a chat client when attaching the WinExe to a parent console.
            Stream output = Console.OpenStandardOutput();
            Stream error = Console.OpenStandardError();
            if (!NativeMethods.AttachConsole(unchecked((uint)-1)))
            {
                int consoleError = Marshal.GetLastWin32Error();
                if (consoleError != 5 && consoleError != 6) // Already attached, or no parent console (stdio may be redirected).
                {
                    throw new Win32Exception(consoleError);
                }
            }
            Console.SetOut(new StreamWriter(output == Stream.Null ? Console.OpenStandardOutput() : output) { AutoFlush = true });
            Console.SetError(new StreamWriter(error == Stream.Null ? Console.OpenStandardError() : error) { AutoFlush = true });
        }
    }
}