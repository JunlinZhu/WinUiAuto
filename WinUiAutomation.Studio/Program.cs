#nullable enable annotations

namespace WinUiAutomation.Studio
{
    using System;
    using System.ComponentModel;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text.Json;
    using UiAutomation.Windows;
    using WinUiAutomation.Runtime;

    class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            NativeMethods.SetProcessDPIAware();
            if (HasSkillFileArgument(args) || Array.IndexOf(args, "--fast-playback") >= 0)
            {
                InitializeConsole();
                PlaybackOptions playbackOptions;
                try
                {
                    playbackOptions = ParsePlaybackOptions(args);
                }
                catch (ArgumentException exception)
                {
                    Console.Error.WriteLine(exception.Message);
                    Console.Error.WriteLine("Usage: WinUiAutomation.Studio.exe <path-to-skill.json> [--fast-playback]");
                    return 2;
                }

                try
                {
                    AutomationSkill skill = AutomationSkillJson.Deserialize(File.ReadAllText(args[0]));
                    using var automation = new WinUiAutomation();
                    SkillRunResult result = new AutomationSkillRunner(automation).Run(
                        skill,
                        playbackOptions,
                        taskCompleted: task => Console.WriteLine(FormatTaskResult(task)));
                    foreach (CompletionAssertionResult assertion in result.CompletionAssertions)
                    {
                        Console.WriteLine($"Assertion {assertion.Assertion.Name ?? assertion.Assertion.Kind.ToString()}: {assertion.Status}");
                        if (assertion.Assertion.Name == "Calculator result")
                        {
                            string? text = assertion.LastLocateResult.TargetState?.Name;
                            string? value = assertion.LastLocateResult.TargetState?.Value;
                            string? resultText = !string.IsNullOrWhiteSpace(text) ? text : value;
                            if (!result.PlaybackSucceeded || assertion.Status != CompletionAssertionStatus.Succeeded || string.IsNullOrWhiteSpace(resultText))
                            {
                                Console.Error.WriteLine("Unable to read the Calculator result text.");
                                return 1;
                            }

                            Console.WriteLine($"Calculator result: {EscapeConsoleText(resultText)}");
                        }
                    }

                    if (result.Error is SkillRunError error)
                        Console.Error.WriteLine($"Skill failed ({error.Type}): {error.Message}");
                    Console.WriteLine($"Playback finished: {result.Playback.SucceededCount}/{result.Playback.Tasks.Count} tasks succeeded; canceled: {result.WasCanceled}.");
                    return result.Succeeded ? 0 : 1;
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

        internal static PlaybackOptions ParsePlaybackOptions(string[] args)
        {
            if (args.Length is < 1 or > 2 || !args[0].EndsWith("skill.json", StringComparison.OrdinalIgnoreCase)
                || (args.Length == 2 && args[1] != "--fast-playback"))
                throw new ArgumentException("Expected a skill file followed by optional --fast-playback.");

            return args.Length == 2
                ? new PlaybackOptions { Stability = new StabilityPolicy { Delay = TimeSpan.FromMilliseconds(100) } }
                : new PlaybackOptions();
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