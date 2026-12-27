using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace WinUiAutomation.Studio
{
    internal static class WinAppCodeGenerator
    {
        internal static string Generate(IEnumerable<RecordedUiTask> recording, bool removeName = false,
            bool removeClassName = false, bool removeAutoId = false)
        {
            ArgumentNullException.ThrowIfNull(recording);
            var tasks = recording.ToList();
            if (tasks.Count == 0)
                throw new InvalidOperationException("Record or load UI tasks before exporting WinApp commands.");

            var script = new StringBuilder();
            script.AppendLine("#requires -Version 7.3");
            script.AppendLine("# Review before running: this script sends real desktop input.");
            script.AppendLine("# Requires winapp ui (tested with winapp 0.8.0) and an unlocked Windows desktop.");
            script.AppendLine("# Full node-path positions cannot be represented; ambiguous selectors fail in winapp.");
            script.AppendLine("# Right-clicks and Firefox native menu wrapper clicks retain offsets; other clicks and hover target element centers.");
            script.AppendLine("# Keyboard chords preserve key-down order and modifiers, not overlapping key hold/release timing.");
            script.AppendLine("param([string] $App, [switch] $AllowSystemKeys, [ValidateRange(0, 60000)] [int] $SubmitDelayMs = 1000, [ValidateRange(0, 2147483647)] [int] $MaxKeyboardDelayMs = 1000)");
            script.AppendLine("$ErrorActionPreference = 'Stop'");
            script.AppendLine("Set-StrictMode -Version Latest");
            script.AppendLine("$PSNativeCommandArgumentPassing = 'Standard'");
            script.AppendLine("Get-Command winapp -CommandType Application -ErrorAction Stop | Out-Null");
            if (tasks.Any(task => task != null && task.UiTaskName != EnumUiTaskName.KeyboardInput))
                script.AppendLine(WindowHelpers);
            if (tasks.Any(task => task?.UiTaskName == EnumUiTaskName.KeyboardInput))
            {
                script.AppendLine(LockKeyHelpers);
            }
            bool selectorHelpersWritten = false;

            for (int index = 0; index < tasks.Count; index++)
            {
                var task = tasks[index];
                if (task == null)
                    throw new InvalidOperationException($"Task {index + 1} is missing.");
                using var path = task.UiTaskName == EnumUiTaskName.KeyboardInput ? null : JsonDocument.Parse(task.GetJson());
                var nodes = path?.RootElement.EnumerateArray().ToArray();
                if (nodes != null && nodes.Length == 0)
                    throw new NotSupportedException($"Task {index + 1} has no recorded target path.");
                int appIndex = nodes != null && nodes.Length > 1 && IsDesktop(nodes[0]) ? 1 : 0;
                bool isShellDesktopItem = nodes != null && IsShellDesktopItem(nodes, appIndex);
                string keys = nodes == null ? DecodeKeys(task.Base64Text) : null;
                string description = nodes == null ? DescribeKeys(keys, task.CapsLock, task.NumLock) :
                    (isShellDesktopItem && !removeName ? ExactValue(nodes[^1], "name") : null) ??
                    Selector(nodes[^1], removeName, removeAutoId) ??
                    (!removeAutoId ? PatternValue(nodes[^1], "automationId") : null) ??
                    (!removeName ? PatternValue(nodes[^1], "name") : null) ??
                    (!removeClassName ? PatternValue(nodes[^1], "className") : null) ??
                    ExactValue(nodes[^1], "controlType");
                script.AppendLine();
                script.AppendLine($"# Task {index + 1}: {task.UiTaskName}" +
                    (description == null ? "" : " " + Quote(description).Replace("\r", "\\r").Replace("\n", "\\n")));
                if (index > 0 && task.RecordedGapMs > 0)
                    script.AppendLine(task.UiTaskName == EnumUiTaskName.KeyboardInput
                        ? $"Start-Sleep -Milliseconds ([Math]::Min({Number(task.RecordedGapMs)}, $MaxKeyboardDelayMs))"
                        : $"Start-Sleep -Milliseconds {Number(task.RecordedGapMs)}");
                if (task.RecordedGapMs < 0)
                    throw new InvalidOperationException($"Task {index + 1} has a negative recorded delay.");

                if (task.UiTaskName == EnumUiTaskName.KeyboardInput)
                {
                    if (index == 0)
                        script.AppendLine("if (-not $App) { throw 'A recording starting with keyboard input requires -App <process-name, window-title, or PID>.' }");
                    script.AppendLine("$keyboardTarget = if ($App) { @('-a', $App) } else { @('-w', [WinAppExport.LockKeys]::GetForegroundWindow().ToInt64().ToString()) }");
                    script.AppendLine($"Set-WinAppLockKeys {Boolean(task.CapsLock)} {Boolean(task.NumLock)} {Boolean(task.ScrollLock)}");
                    const string submitKey = "vk=0x0D";
                    const string submitSuffix = " " + submitKey;
                    // Tokens are space-joined only between multiple tokens, so a task
                    // consisting of a single bare Enter keystroke has no leading space
                    // and must be matched on its own, not just via the suffix check.
                    if (keys == submitKey || keys.EndsWith(submitSuffix, StringComparison.Ordinal))
                    {
                        string precedingKeys = keys == submitKey ? "" : keys[..^submitSuffix.Length];
                        if (precedingKeys.Length > 0)
                            WriteCommand(script, $"send-keys {Quote(precedingKeys)} @keyboardTarget --via send-input @systemKeyOptions", index);
                        script.AppendLine("# Allow asynchronous input/results processing before the recorded final Enter.");
                        script.AppendLine("Start-Sleep -Milliseconds $SubmitDelayMs");
                        WriteCommand(script, "send-keys 'enter' @keyboardTarget --via send-input @systemKeyOptions", index);
                    }
                    else
                    {
                        WriteCommand(script, $"send-keys {Quote(keys)} @keyboardTarget --via send-input @systemKeyOptions", index);
                    }
                    continue;
                }

                string windowClass = ExactValue(nodes[appIndex], "className");
                bool isTaskbar = windowClass is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
                if (isTaskbar)
                    WriteTaskbarTarget(script, windowClass, index);
                else
                {
                    WriteApp(script, AppValue(nodes[appIndex]), windowClass);
                    script.AppendLine($"$targetWindow = @(Resolve-WinAppWindow $targetApp {index + 1} {Quote(windowClass ?? "")} {Quote(ExactValue(nodes[appIndex], "name") ?? "")} (-not $App))");
                }
                string windowTarget = "@targetWindow";
                bool isFirefoxMenuWrapper = IsFirefoxMenuWrapper(nodes, appIndex);
                int leafIndex = nodes.Length - (isFirefoxMenuWrapper ? 2 : 1);
                var leaf = nodes[leafIndex];
                if (isFirefoxMenuWrapper)
                    script.AppendLine("# Firefox's native menu wrapper is not exposed by winapp; target the equivalent UIA menu.");
                bool isYouTubeAdSkipButton = task.UiTaskName == EnumUiTaskName.LeftClick &&
                    windowClass == "Chrome_WidgetWin_1" && ExactValue(leaf, "controlType") == "Button" &&
                    (ExactValue(leaf, "className") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Contains("ytp-skip-ad-button", StringComparer.Ordinal);
                string[] leafClassTokens = (ExactValue(leaf, "className") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                bool isYouTubeVideoTile = task.UiTaskName == EnumUiTaskName.LeftClick && !removeClassName &&
                    windowClass == "Chrome_WidgetWin_1" && ExactValue(leaf, "controlType") == "Group" &&
                    leafClassTokens.Contains("ytLockupViewModelHost", StringComparer.Ordinal) &&
                    leafClassTokens.Any(token => token.StartsWith("content-id-", StringComparison.Ordinal) && token.Length > 11);
                string selector = ((isShellDesktopItem || isYouTubeAdSkipButton) && !removeName ? ExactValue(leaf, "name") : null) ??
                    Selector(leaf, removeName, removeAutoId);
                string namePattern = removeName ? null : PatternValue(leaf, "name");
                string classPattern = removeClassName ? null : PatternValue(leaf, "className");
                string autoIdPattern = removeAutoId ? null : PatternValue(leaf, "automationId");
                if (isShellDesktopItem)
                    script.AppendLine("# Desktop item IDs can change with icon ordering; desktop root selectors are ambiguous in winapp.");
                if (isYouTubeAdSkipButton)
                    script.AppendLine("# YouTube ad Skip IDs can change; prefer the recorded name when enabled.");
                string filters = "";
                string type = ExactValue(leaf, "controlType");
                if (!string.IsNullOrEmpty(type))
                    filters += " --type " + Quote(type);
                string className = removeClassName ? null : ExactValue(leaf, "className");
                if (!string.IsNullOrEmpty(className))
                    filters += " --class-name " + Quote(className);
                string actionFilters = filters + " " + windowTarget;
                var ancestors = new List<Dictionary<string, string>>();
                for (int ancestor = leafIndex - 1; !isShellDesktopItem && !isTaskbar && ancestor > appIndex; ancestor--)
                {
                    var node = nodes[ancestor];
                    string ancestorName = removeName ? null : PatternValue(node, "name");
                    string ancestorId = removeAutoId ? null : PatternValue(node, "automationId");
                    if (ancestorName == null && ancestorId == null)
                        continue;
                    ancestors.Add(new Dictionary<string, string>
                    {
                        ["name"] = ancestorName ?? "",
                        ["automationId"] = ancestorId ?? "",
                        ["className"] = (removeClassName ? null : PatternValue(node, "className")) ?? "",
                        ["type"] = ExactValue(node, "controlType") ?? ""
                    });
                }
                if (selector == null && namePattern == null && autoIdPattern == null && classPattern == null &&
                    (type == null || ancestors.Count == 0))
                    throw new NotSupportedException($"Task {index + 1} needs an AutomationId, name, class name, or control type within an identifiable ancestor. Keep a selector field or edit the recording.");
                if (ancestors.Count > 0 || selector == null)
                {
                    if (!selectorHelpersWritten)
                    {
                        script.AppendLine(SelectorHelpers);
                        selectorHelpersWritten = true;
                    }
                }
                if (ancestors.Count > 0)
                {
                    script.AppendLine("# Resolve the recorded ancestor to a unique live root, not a potentially ambiguous label.");
                    script.AppendLine($"$rootAncestors = ConvertFrom-Json {Quote(JsonSerializer.Serialize(ancestors))}");
                    script.AppendLine($"$targetRoot = Resolve-WinAppRoot @($rootAncestors) $targetApp {index + 1} $targetWindow");
                    filters += " --root $targetRoot";
                }
                filters += " " + windowTarget;
                string target;
                if (selector == null)
                {
                    script.AppendLine("# Resolve recorded AutomationId/name/class/type filters within the recorded root to one current winapp selector.");
                    WriteCommand(script, $"search{filters} --max 2 --json", index, "$selectorJson = ");
                    script.AppendLine("if ((($selectorJson -join [Environment]::NewLine) | ConvertFrom-Json).hasMore) {");
                    WriteCommand(script, $"search{filters} --max 1000 --json", index, "    $selectorJson = ");
                    script.AppendLine("}");
                    script.AppendLine($"$targetSelector = Resolve-WinAppSelector ($selectorJson -join [Environment]::NewLine) {Quote(namePattern ?? "")} {Quote(classPattern ?? "")} {index + 1} {Quote(autoIdPattern ?? "")}{(isYouTubeVideoTile ? " -AllowOffscreen" : "")}");
                    if (ancestors.Count > 0)
                    {
                        script.AppendLine("# The live runtime slug identifies the scoped result; avoid resolving its root again in a single explicit window.");
                        script.AppendLine("$targetActionOptions = if ($targetWindow[0] -eq '-w' -and $targetSelector -cmatch '^[a-z]{2,3}-(?:[a-z0-9]+-)?[0-9a-f]{4}$') { @() } else { @('--root', $targetRoot) }");
                        target = "$targetSelector" + actionFilters + " @targetActionOptions";
                    }
                    else
                        target = "$targetSelector" + filters;
                }
                else
                {
                    target = Quote(selector) + filters;
                }

                if (isYouTubeAdSkipButton)
                {
                    script.AppendLine("# Wait for asynchronous ad availability; do not make a missing ad action optional.");
                    script.AppendLine($"winapp ui wait-for {target} --timeout 7000");
                    script.AppendLine($"if ($LASTEXITCODE -ne 0) {{ throw \"winapp ad Skip wait failed at task {index + 1} (exit $LASTEXITCODE). An ad may be absent or not yet skippable; inspect the current player before retrying.\" }}");
                }

                switch (task.UiTaskName)
                {
                    case EnumUiTaskName.DefaultInvoke:
                        WriteCommand(script, $"invoke {target} --action invoke", index);
                        break;
                    case EnumUiTaskName.MouseWheel:
                        if (task.DeltaY == 0 || task.DeltaY % 120 != 0)
                            throw new NotSupportedException($"Task {index + 1}: winapp scroll requires a nonzero whole number of 120-unit wheel notches.");
                        script.AppendLine("# winapp scroll moves the pointer to the element center, not the recorded offset.");
                        WriteCommand(script, $"scroll {target} --wheel {Number(task.DeltaY / 120)}", index);
                        break;
                    case EnumUiTaskName.LeftClick:
                    case EnumUiTaskName.RightClick:
                    case EnumUiTaskName.LeftDblClick:
                        if (isYouTubeVideoTile || (task.UiTaskName == EnumUiTaskName.LeftClick && type == "MenuItem" &&
                            ExactValue(leaf, "className") == "MenuItemView"))
                        {
                            script.AppendLine(isYouTubeVideoTile
                                ? "# Invoke the exact recorded YouTube video tile; horizontal rows can expose it offscreen."
                                : "# Invoke Chromium's native menu command without foregrounding its popup for simulated input.");
                            WriteCommand(script, $"invoke {target} --action invoke", index);
                            break;
                        }
                        string option = task.UiTaskName switch
                        {
                            EnumUiTaskName.RightClick => " --right",
                            EnumUiTaskName.LeftDblClick => " --double",
                            _ => ""
                        };
                        if (isFirefoxMenuWrapper || task.UiTaskName == EnumUiTaskName.RightClick)
                        {
                            script.AppendLine(isFirefoxMenuWrapper
                                ? "# Preserve the menu-item location instead of clicking the menu container center."
                                : "# Preserve the context-menu location instead of right-clicking the element center.");
                            WriteTargetPoint(script, target, task, index);
                            script.AppendLine($"if ({Number(task.LeftLocal)} -lt 0 -or {Number(task.TopLocal)} -lt 0 -or {Number(task.LeftLocal)} -ge $element.width -or {Number(task.TopLocal)} -ge $element.height) {{ throw 'Recorded click offset is outside the live target.' }}");
                            WriteCommand(script, $"click --at $point {windowTarget}{option}", index);
                        }
                        else
                            WriteCommand(script, $"click {target}{option}", index);
                        break;
                    case EnumUiTaskName.MouseHover:
                        WriteCommand(script, $"hover {target} --dwell-time 500", index);
                        break;
                    case EnumUiTaskName.Drag:
                        int dragX = task.DeltaX;
                        int dragY = task.DeltaY;
                        int holdMs = 300;
                        int dwellMs = 300;
                        if (task.DragGesture != null)
                        {
                            task.DragGesture.Validate();
                            var points = task.DragGesture.Points;
                            var end = points[^1];
                            dragX = end.DeltaX;
                            dragY = end.DeltaY;
                            holdMs = points[0].ElapsedMilliseconds;
                            dwellMs = task.DragGesture.DurationMilliseconds;
                            script.AppendLine($"Write-Warning 'Task {index + 1}: WinApp approximates the timed drag by holding at the endpoint for the full recorded duration; intermediate movement and timing are not preserved. Use C# export or Skill playback for exact replay.'");
                        }
                        script.AppendLine("# Drag records a displacement, not a destination selector; resolve the recorded offset to live coordinates.");
                        WriteTargetPoint(script, target, task, index);
                        script.AppendLine($"$endPoint = '{{0}},{{1}}' -f ($x + {Number(dragX)}), ($y + {Number(dragY)})");
                        WriteCommand(script, $"drag $point $endPoint {windowTarget} --hold-ms {Number(holdMs)} --dwell-ms {Number(dwellMs)}", index);
                        break;
                    default:
                        throw new NotSupportedException($"Task {index + 1}: unsupported WinApp action {task.UiTaskName}.");
                }
            }
            return script.ToString();
        }

        private static void WriteTargetPoint(StringBuilder script, string target, RecordedUiTask task, int index)
        {
            WriteCommand(script, $"get-property {target} --property BoundingRectangle --json", index, "$targetJson = ");
            script.AppendLine("$element = (($targetJson -join [Environment]::NewLine) | ConvertFrom-Json).element");
            script.AppendLine("if ($null -eq $element -or $element.width -le 0 -or $element.height -le 0) { throw 'Target has no usable bounding rectangle.' }");
            script.AppendLine($"$x = [int]$element.x + {Number(task.LeftLocal)}");
            script.AppendLine($"$y = [int]$element.y + {Number(task.TopLocal)}");
            script.AppendLine("$point = '{0},{1}' -f $x, $y");
        }

        private static bool IsFirefoxMenuWrapper(JsonElement[] nodes, int appIndex)
        {
            if (nodes.Length <= appIndex + 2 || ExactValue(nodes[appIndex], "className") != "MozillaWindowClass" ||
                ExactValue(nodes[^1], "className") != "MozillaDropShadowWindowClass" ||
                ExactValue(nodes[^1], "controlType") != "Menu" || ExactValue(nodes[^2], "controlType") != "Menu")
                return false;
            string id = ExactValue(nodes[^1], "automationId");
            return !string.IsNullOrEmpty(id) && id == ExactValue(nodes[^2], "automationId") &&
                new[] { "x", "y", "w", "h" }.All(field =>
                    nodes[^1].TryGetProperty(field, out var leafValue) && leafValue.TryGetInt32(out int leafNumber) &&
                    nodes[^2].TryGetProperty(field, out var parentValue) && parentValue.TryGetInt32(out int parentNumber) &&
                    leafNumber == parentNumber);
        }

        private static void WriteApp(StringBuilder script, string recordedApp, string recordedWindowClass)
        {
            script.AppendLine($"$targetApp = if ($App) {{ $App }} else {{ {Quote(recordedApp ?? "")} }}");
            if (string.IsNullOrWhiteSpace(recordedWindowClass))
                script.AppendLine("if ([string]::IsNullOrWhiteSpace($targetApp)) { throw 'No recorded window title or class. Run this script with -App <process-name, window-title, or PID>.' }");
        }

        private static void WriteTaskbarTarget(StringBuilder script, string windowClass, int index)
        {
            script.AppendLine("# Taskbar UIA names are not window titles; resolve the current shell window handle.");
            script.AppendLine("# Search within that window without version-dependent taskbar ancestor selectors.");
            script.AppendLine("if ($App) {");
            script.AppendLine("    $targetWindow = @('-a', $App)");
            script.AppendLine("} else {");
            WriteCommand(script, "list-windows -a explorer --json", index, "    $taskbarJson = ");
            script.AppendLine($"    $taskbarWindows = @((($taskbarJson -join [Environment]::NewLine) | ConvertFrom-Json) | Where-Object {{ $_.className -eq {Quote(windowClass)} }})");
            script.AppendLine($"    if ($taskbarWindows.Count -ne 1) {{ throw \"Expected exactly one {windowClass} window; found $($taskbarWindows.Count). Inspect with winapp ui list-windows --json and select an explicit -w handle.\" }}");
            script.AppendLine("    if ([long]$taskbarWindows[0].hwnd -le 0) { throw 'Taskbar window has no usable handle.' }");
            script.AppendLine("    $targetWindow = @('-w', [string]$taskbarWindows[0].hwnd)");
            script.AppendLine("}");
        }

        private static void WriteCommand(StringBuilder script, string arguments, int index, string prefix = "")
        {
            script.AppendLine(prefix + "winapp ui " + arguments);
            script.AppendLine($"if ($LASTEXITCODE -ne 0) {{ throw \"winapp failed at task {index + 1} (exit $LASTEXITCODE).\" }}");
        }

        private static bool IsDesktop(JsonElement node) =>
            ExactValue(node, "className") == "#32769" ||
            ExactValue(node, "name") == "Desktop";

        private static bool IsShellDesktopItem(JsonElement[] nodes, int appIndex) =>
            nodes.Length >= 2 &&
            ExactValue(nodes[appIndex], "className") is "Progman" or "WorkerW" &&
            ExactValue(nodes[^2], "className") == "SysListView32" &&
            ExactValue(nodes[^1], "controlType") == "ListItem";

        private static string ExactValue(JsonElement node, string field)
        {
            string value = node.TryGetProperty(field, out var property) ? property.GetString() : null;
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("contains:", StringComparison.Ordinal) ||
                value.StartsWith("starts-with:", StringComparison.Ordinal))
                return null;
            return value;
        }

        private static string Selector(JsonElement node, bool removeName, bool removeAutoId) =>
            (!removeAutoId ? ExactValue(node, "automationId") : null) ??
            (!removeName ? ExactValue(node, "name") : null);

        private static string PatternValue(JsonElement node, string field)
        {
            string value = node.TryGetProperty(field, out var property) ? property.GetString() : null;
            if (string.IsNullOrWhiteSpace(value) || value is "contains:" or "starts-with:")
                return null;
            return value;
        }

        private static string AppValue(JsonElement node)
        {
            string value = PatternValue(node, "name");
            // winapp's app argument supports window-title substrings, not prefix matching.
            // A "starts-with" match is also a valid substring match, so both recorded
            // pattern kinds reduce to the same stripped literal here.
            if (value?.StartsWith("contains:", StringComparison.Ordinal) == true)
                return value[9..];
            if (value?.StartsWith("starts-with:", StringComparison.Ordinal) == true)
                return value[12..];
            return ExactValue(node, "name");
        }

        private const string WindowHelpers = """
            function Resolve-WinAppWindow([string] $App, [int] $TaskNumber, [string] $ClassName, [string] $RecordedTitle, [bool] $AllowRecordedFallback = $false) {
                if ($App -and [string]::IsNullOrWhiteSpace($App)) { throw "Task $TaskNumber has a whitespace-only app override." }
                $hasApp = -not [string]::IsNullOrWhiteSpace($App)
                if (-not $hasApp -and [string]::IsNullOrWhiteSpace($ClassName)) { throw "Task $TaskNumber needs a recorded window title or class, or an -App override." }
                [string[]] $options = if ($hasApp) { @('-a', $App, '--json') } else { @('--json') }
                $windowJson = winapp ui list-windows @options
                if ($LASTEXITCODE -ne 0) { throw "winapp window discovery failed at task $TaskNumber (exit $LASTEXITCODE). $($windowJson -join [Environment]::NewLine)" }
                $windows = @(($windowJson -join [Environment]::NewLine) | ConvertFrom-Json)
                if ($windows.Count -eq 0 -and $hasApp -and $AllowRecordedFallback -and
                    -not [string]::IsNullOrWhiteSpace($RecordedTitle) -and -not [string]::IsNullOrWhiteSpace($ClassName)) {
                    $windowJson = winapp ui list-windows --json
                    if ($LASTEXITCODE -ne 0) { throw "winapp recorded window discovery failed at task $TaskNumber (exit $LASTEXITCODE). $($windowJson -join [Environment]::NewLine)" }
                    $windows = @(($windowJson -join [Environment]::NewLine) | ConvertFrom-Json | Where-Object {
                        $titleField = $_.PSObject.Properties['title']
                        $classField = $_.PSObject.Properties['className']
                        $null -ne $titleField -and $null -ne $classField -and
                            [string]::Equals([string]$titleField.Value, $RecordedTitle, [StringComparison]::Ordinal) -and
                            [string]::Equals([string]$classField.Value, $ClassName, [StringComparison]::Ordinal)
                    })
                    if ($windows.Count -ne 1) { throw "Task $TaskNumber requires exactly one recorded window with title '$RecordedTitle' and class '$ClassName'; found $($windows.Count). Inspect with winapp ui list-windows --json or supply -App." }
                    Write-Warning "Task ${TaskNumber}: app '$App' had no windows; using the unique recorded title/class match."
                }
                if (-not $hasApp) {
                    $windows = @($windows | Where-Object {
                        $classField = $_.PSObject.Properties['className']
                        $null -ne $classField -and [string]::Equals([string]$classField.Value, $ClassName, [StringComparison]::Ordinal)
                    })
                    if ($windows.Count -ne 1) { throw "Task $TaskNumber requires exactly one window with class '$ClassName'; found $($windows.Count). Inspect with winapp ui list-windows --json and refine the recording or supply -App." }
                }
                if ($windows.Count -eq 0) { throw "Task $TaskNumber has no matching window for app '$App'." }
                if ($windows.Count -eq 1) {
                    $handleField = $windows[0].PSObject.Properties['hwnd']
                    $handle = 0L
                    if ($null -eq $handleField -or -not [long]::TryParse([string]$handleField.Value, [ref]$handle) -or $handle -le 0) {
                        throw "Task $TaskNumber matched a window without a usable handle."
                    }
                    return @('-w', [string]$handle)
                }
                # Preserve app-wide ambiguity checks instead of choosing an arbitrary window.
                return @('-a', $App)
            }
            """;

        private const string SelectorHelpers = """
            function Test-WinAppField([string] $Value, [string] $Pattern) {
                if ($Pattern.StartsWith('contains:', [StringComparison]::Ordinal)) {
                    return $Value.Contains($Pattern.Substring(9), [StringComparison]::Ordinal)
                }
                if ($Pattern.StartsWith('starts-with:', [StringComparison]::Ordinal)) {
                    return $Value.StartsWith($Pattern.Substring(12), [StringComparison]::Ordinal)
                }
                return $Value.Equals($Pattern, [StringComparison]::Ordinal)
            }
            function Get-WinAppMatches($Result, [string] $Name, [string] $ClassName, [string] $AutomationId, [switch] $AllowOffscreen) {
                $matches = @($Result.matches | Where-Object {
                    $nameField = $_.PSObject.Properties['name']
                    $classField = $_.PSObject.Properties['className']
                    $autoIdField = $_.PSObject.Properties['automationId']
                    $offscreenField = $_.PSObject.Properties['isOffscreen']
                    $hasVisibility = $null -ne $offscreenField -and $offscreenField.Value -is [bool]
                    $nameMatches = -not $Name -or ($null -ne $nameField -and (Test-WinAppField ([string]$nameField.Value) $Name))
                    $classMatches = -not $ClassName -or ($null -ne $classField -and (Test-WinAppField ([string]$classField.Value) $ClassName))
                    $autoIdMatches = -not $AutomationId -or ($null -ne $autoIdField -and (Test-WinAppField ([string]$autoIdField.Value) $AutomationId))
                    $hasVisibility -and $nameMatches -and $classMatches -and $autoIdMatches
                })
                $visibleMatches = @($matches | Where-Object { -not $_.isOffscreen })
                # Structural popup roots can be offscreen while their actionable descendants are visible.
                if ($AllowOffscreen -and $visibleMatches.Count -eq 0) { $matches } else { $visibleMatches }
            }
            function Resolve-WinAppSelector([string] $Json, [string] $Name, [string] $ClassName, [int] $TaskNumber, [string] $AutomationId, [switch] $AllowOffscreen) {
                $result = $Json | ConvertFrom-Json
                if ($result.hasMore) { throw "Task $TaskNumber selector search was truncated. Narrow the recorded target or its root." }
                $candidates = @(Get-WinAppMatches $result $Name $ClassName $AutomationId -AllowOffscreen:$AllowOffscreen)
                $requirement = if ($AllowOffscreen) { 'matching ancestor' } else { 'visible matching element' }
                if ($candidates.Count -ne 1) { throw "Task $TaskNumber requires one $requirement; found $($candidates.Count). Inspect the current UI and refine the recording." }
                $selectorField = $candidates[0].PSObject.Properties['selector']
                if ($null -eq $selectorField -or [string]::IsNullOrWhiteSpace([string]$selectorField.Value)) {
                    throw "Task $TaskNumber matched an element without a usable winapp selector."
                }
                return [string]$selectorField.Value
            }
            function Read-WinAppRootSearch([string] $Json, [int] $ExitCode, [string] $Failure) {
                if ($ExitCode -eq 0) { return ($Json | ConvertFrom-Json) }
                if ($ExitCode -eq 1 -and $Json.TrimStart().StartsWith('{', [StringComparison]::Ordinal)) {
                    $result = $Json | ConvertFrom-Json
                    $countField = $result.PSObject.Properties['matchCount']
                    $moreField = $result.PSObject.Properties['hasMore']
                    $matchesField = $result.PSObject.Properties['matches']
                    if ($null -ne $countField -and ($countField.Value -is [long] -or $countField.Value -is [int]) -and $countField.Value -eq 0 -and
                        $null -ne $moreField -and $moreField.Value -is [bool] -and -not $moreField.Value -and
                        $null -ne $matchesField -and $matchesField.Value -is [array] -and $matchesField.Value.Count -eq 0) {
                        return $result
                    }
                }
                throw "$Failure (exit $ExitCode). $Json"
            }
            function Resolve-WinAppRoot([object[]] $Ancestors, [string] $App, [int] $TaskNumber, [string[]] $WindowTarget) {
                $ancestor = $Ancestors[0]
                $options = if ($null -ne $WindowTarget -and $WindowTarget.Count -gt 0) { @($WindowTarget) + '--json' } else { @('-a', $App, '--json') }
                foreach ($identity in @($ancestor.automationId, $ancestor.name)) {
                    if ($identity -and -not $identity.StartsWith('contains:', [StringComparison]::Ordinal) -and -not $identity.StartsWith('starts-with:', [StringComparison]::Ordinal)) {
                        $options += $identity
                        break
                    }
                }
                if ($ancestor.type) { $options += @('--type', $ancestor.type) }
                if ($ancestor.className -and -not $ancestor.className.StartsWith('contains:', [StringComparison]::Ordinal) -and -not $ancestor.className.StartsWith('starts-with:', [StringComparison]::Ordinal)) {
                    $options += @('--class-name', $ancestor.className)
                }
                $rootJson = winapp ui search @options --max 2
                $json = $rootJson -join [Environment]::NewLine
                $result = Read-WinAppRootSearch $json $LASTEXITCODE "winapp root search failed at task $TaskNumber, app '$App', ancestor '$($ancestor.automationId) $($ancestor.name)'"
                if (-not $result.hasMore -and @($result.matches).Count -eq 0 -and $Ancestors.Count -gt 1) {
                    Write-Warning "Task ${TaskNumber}: recorded ancestor '$($ancestor.automationId) $($ancestor.name)' was not found by WinApp; using a farther recorded ancestor. The action target must still be unique."
                    return Resolve-WinAppRoot $Ancestors[1..($Ancestors.Count - 1)] $App $TaskNumber $WindowTarget
                }
                $candidates = @(Get-WinAppMatches $result $ancestor.name $ancestor.className $ancestor.automationId -AllowOffscreen)
                if (($result.hasMore -or $candidates.Count -gt 1) -and $Ancestors.Count -gt 1) {
                    $parentRoot = Resolve-WinAppRoot $Ancestors[1..($Ancestors.Count - 1)] $App $TaskNumber $WindowTarget
                    $options += @('--root', $parentRoot)
                    $rootJson = winapp ui search @options --max 2
                    $json = $rootJson -join [Environment]::NewLine
                    $result = Read-WinAppRootSearch $json $LASTEXITCODE "winapp scoped root search failed at task $TaskNumber, app '$App', ancestor '$($ancestor.automationId) $($ancestor.name)', root '$parentRoot'"
                }
                if ($result.hasMore) {
                    $rootJson = winapp ui search @options --max 1000
                    $json = $rootJson -join [Environment]::NewLine
                    $result = Read-WinAppRootSearch $json $LASTEXITCODE "winapp expanded root search failed at task $TaskNumber, app '$App', ancestor '$($ancestor.automationId) $($ancestor.name)'"
                }
                return Resolve-WinAppSelector $json $ancestor.name $ancestor.className $TaskNumber $ancestor.automationId -AllowOffscreen
            }
            """;

        internal static string Quote(string value)
        {
            if (value.IndexOf('\0') >= 0)
                throw new NotSupportedException("WinApp arguments cannot contain NUL characters.");
            if (!value.Any(IsPowerShellSmartQuote))
                return "'" + value.Replace("'", "''") + "'";

            var expression = new StringBuilder("(");
            var segment = new StringBuilder();
            foreach (char character in value)
            {
                if (!IsPowerShellSmartQuote(character))
                {
                    segment.Append(character);
                    continue;
                }

                AppendLiteralSegment(expression, segment);
                if (expression.Length > 1)
                    expression.Append(" + ");
                expression.Append("[char]0x").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
            }
            AppendLiteralSegment(expression, segment);
            return expression.Append(')').ToString();
        }

        private static bool IsPowerShellSmartQuote(char character) =>
            character is '\u2018' or '\u2019' or '\u201C' or '\u201D';

        private static void AppendLiteralSegment(StringBuilder expression, StringBuilder segment)
        {
            if (segment.Length == 0)
                return;
            if (expression.Length > 1)
                expression.Append(" + ");
            expression.Append('\'').Append(segment.ToString().Replace("'", "''")).Append('\'');
            segment.Clear();
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        private static string Boolean(bool value) => value ? "$true" : "$false";

        internal static string DecodeKeys(string base64)
        {
            if (string.IsNullOrWhiteSpace(base64))
                throw new InvalidOperationException("Keyboard task has no recorded input.");
            byte[] bytes = Convert.FromBase64String(base64);
            if (bytes.Length % 2 != 0)
                throw new NotSupportedException("Keyboard input must contain complete down/up and virtual-key pairs.");
            var held = new HashSet<byte>();
            var usedModifiers = new HashSet<byte>();
            var tokens = new List<string>();
            for (int i = 0; i < bytes.Length; i += 2)
            {
                byte state = bytes[i];
                byte key = bytes[i + 1];
                if (state > 1 || key == 0)
                    throw new NotSupportedException("Keyboard input contains an invalid key event.");
                string modifier = Modifier(key);
                if (state == 0)
                {
                    if (!held.Add(key))
                        throw new NotSupportedException("Repeated held keys cannot be represented by winapp send-keys.");
                    if (modifier == null)
                    {
                        // Typing can overlap releases; each chord uses the modifiers held at key-down.
                        usedModifiers.UnionWith(held.Where(value => Modifier(value) != null));
                        var modifiers = held.Select(Modifier).Where(value => value != null).Distinct().OrderBy(value => value, StringComparer.Ordinal).ToList();
                        modifiers.Add("vk=0x" + key.ToString("X2", CultureInfo.InvariantCulture));
                        tokens.Add(string.Join("+", modifiers));
                    }
                }
                else
                {
                    if (!held.Remove(key))
                        throw new NotSupportedException("Unbalanced key releases cannot be represented by winapp send-keys.");
                    if (modifier != null && !usedModifiers.Remove(key))
                        throw new NotSupportedException("Modifier-only key presses cannot be represented by winapp send-keys.");
                }
            }
            if (held.Count != 0 || tokens.Count == 0)
                throw new NotSupportedException("Keyboard input must contain balanced keystrokes, not modifier-only presses or keys held across tasks.");
            return string.Join(" ", tokens);
        }

        internal static string DescribeKeys(string keys, bool capsLock, bool numLock)
        {
            var description = new StringBuilder();
            foreach (string token in keys.Split(' '))
            {
                string[] parts = token.Split('+');
                byte key = byte.Parse(parts[^1][5..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                bool shift = parts.Contains("shift");
                bool shortcut = parts.Any(part => part is "ctrl" or "alt" or "win");
                char character = key switch
                {
                    >= 0x41 and <= 0x5A => (char)(key + (!shortcut && (capsLock ^ shift) ? 0 : 32)),
                    >= 0x30 and <= 0x39 => shift && !shortcut ? ")!@#$%^&*("[key - 0x30] : (char)key,
                    0x20 => ' ',
                    >= 0x60 and <= 0x69 when numLock && !shift => (char)('0' + key - 0x60),
                    _ => '\0'
                };
                if (character != '\0' && !shortcut)
                {
                    description.Append(character);
                    continue;
                }

                string keyName = character != '\0' && character != ' ' ? character.ToString() : key switch
                {
                    0x08 => "Backspace",
                    0x09 => "Tab",
                    0x0D => "Enter",
                    0x1B => "Escape",
                    0x20 => "Space",
                    _ => ((VirtualKeys)key).ToString().Replace("VK_", "", StringComparison.Ordinal)
                };
                description.Append('[');
                if (parts.Length > 1)
                    description.Append(string.Join("+", parts[..^1])).Append('+');
                description.Append(keyName).Append(']');
                if (key == 0x14)
                    capsLock = !capsLock;
                if (key == 0x90)
                    numLock = !numLock;
            }
            return description.ToString();
        }

        private static string Modifier(byte key) => key switch
        {
            0x10 or 0xA0 or 0xA1 => "shift",
            0x11 or 0xA2 or 0xA3 => "ctrl",
            0x12 or 0xA4 or 0xA5 => "alt",
            0x5B or 0x5C => "win",
            _ => null
        };

        private const string LockKeyHelpers = """
            $systemKeyOptions = if ($AllowSystemKeys) { @('--allow-system-keys') } else { @() }
            if (-not ('WinAppExport.LockKeys' -as [type])) {
                Add-Type -TypeDefinition @'
            using System.Runtime.InteropServices;
            namespace WinAppExport {
                public static class LockKeys {
                    [DllImport("user32.dll")]
                    public static extern short GetKeyState(int key);
                    [DllImport("user32.dll")]
                    public static extern System.IntPtr GetForegroundWindow();
                }
            }
            '@
            }
            function Set-WinAppLockKeys([bool] $CapsLock, [bool] $NumLock, [bool] $ScrollLock) {
                foreach ($entry in @(@(0x14, 'capslock', $CapsLock), @(0x90, 'numlock', $NumLock), @(0x91, 'scrolllock', $ScrollLock))) {
                    if ((([WinAppExport.LockKeys]::GetKeyState($entry[0]) -band 1) -ne 0) -ne $entry[2]) {
                        winapp ui send-keys $entry[1] @keyboardTarget --via send-input
                        if ($LASTEXITCODE -ne 0) { throw "Unable to set $($entry[1]) (exit $LASTEXITCODE)." }
                    }
                }
            }
            """;
    }
}