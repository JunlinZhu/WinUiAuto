#requires -Version 7.3
# Review before running: this script sends real desktop input.
# Requires winapp ui (tested with winapp 0.8.0) and an unlocked Windows desktop.
# Full node-path positions cannot be represented; ambiguous selectors fail in winapp.
# Clicks and hover target element centers; recorded pointer offsets are not used.
param([string] $App, [switch] $AllowSystemKeys, [ValidateRange(0, 60000)] [int] $SubmitDelayMs = 1000, [ValidateRange(0, 2147483647)] [int] $MaxKeyboardDelayMs = 1000)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$PSNativeCommandArgumentPassing = 'Standard'
Get-Command winapp -CommandType Application -ErrorAction Stop | Out-Null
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

# Task 1: LeftClick 'SearchButton'
# Taskbar UIA names are not window titles; resolve the current shell window handle.
# Search within that window without version-dependent taskbar ancestor selectors.
if ($App) {
    $targetWindow = @('-a', $App)
} else {
    $taskbarJson = winapp ui list-windows -a explorer --json
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 1 (exit $LASTEXITCODE)." }
    $taskbarWindows = @((($taskbarJson -join [Environment]::NewLine) | ConvertFrom-Json) | Where-Object { $_.className -eq 'Shell_TrayWnd' })
    if ($taskbarWindows.Count -ne 1) { throw "Expected exactly one Shell_TrayWnd window; found $($taskbarWindows.Count). Inspect with winapp ui list-windows --json and select an explicit -w handle." }
    if ([long]$taskbarWindows[0].hwnd -le 0) { throw 'Taskbar window has no usable handle.' }
    $targetWindow = @('-w', [string]$taskbarWindows[0].hwnd)
}
winapp ui click 'SearchButton' --type 'Button' --class-name 'ToggleButton' @targetWindow
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 1 (exit $LASTEXITCODE)." }

# Task 2: KeyboardInput 'calculator[Enter]'
Start-Sleep -Milliseconds ([Math]::Min(1721, $MaxKeyboardDelayMs))
$keyboardTarget = if ($App) { @('-a', $App) } else { @('-w', [WinAppExport.LockKeys]::GetForegroundWindow().ToInt64().ToString()) }
Set-WinAppLockKeys $false $false $false
winapp ui send-keys 'vk=0x43 vk=0x41 vk=0x4C vk=0x43 vk=0x55 vk=0x4C vk=0x41 vk=0x54 vk=0x4F vk=0x52' @keyboardTarget --via send-input @systemKeyOptions
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 2 (exit $LASTEXITCODE)." }
# Allow asynchronous input/results processing before the recorded final Enter.
Start-Sleep -Milliseconds $SubmitDelayMs
winapp ui send-keys 'enter' @keyboardTarget --via send-input @systemKeyOptions
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 2 (exit $LASTEXITCODE)." }

# Task 3: LeftClick 'num1Button'
Start-Sleep -Milliseconds 10577
$targetApp = if ($App) { $App } else { 'Calculator' }
if ([string]::IsNullOrWhiteSpace($targetApp)) { throw 'No recorded window title. Run this script with -App <process-name, window-title, or PID>.' }
winapp ui click 'num1Button' --type 'Button' --class-name 'Button' --root 'NumberPad' -a $targetApp
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 3 (exit $LASTEXITCODE)." }

# Task 4: LeftClick 'plusButton'
Start-Sleep -Milliseconds 1973
$targetApp = if ($App) { $App } else { 'Calculator' }
if ([string]::IsNullOrWhiteSpace($targetApp)) { throw 'No recorded window title. Run this script with -App <process-name, window-title, or PID>.' }
winapp ui click 'plusButton' --type 'Button' --class-name 'Button' --root 'StandardOperators' -a $targetApp
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 4 (exit $LASTEXITCODE)." }

# Task 5: LeftClick 'num2Button'
Start-Sleep -Milliseconds 1566
$targetApp = if ($App) { $App } else { 'Calculator' }
if ([string]::IsNullOrWhiteSpace($targetApp)) { throw 'No recorded window title. Run this script with -App <process-name, window-title, or PID>.' }
winapp ui click 'num2Button' --type 'Button' --class-name 'Button' --root 'NumberPad' -a $targetApp
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 5 (exit $LASTEXITCODE)." }

# Task 6: LeftClick 'equalButton'
Start-Sleep -Milliseconds 1518
$targetApp = if ($App) { $App } else { 'Calculator' }
if ([string]::IsNullOrWhiteSpace($targetApp)) { throw 'No recorded window title. Run this script with -App <process-name, window-title, or PID>.' }
winapp ui click 'equalButton' --type 'Button' --class-name 'Button' --root 'StandardOperators' -a $targetApp
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 6 (exit $LASTEXITCODE)." }

# Task 7: LeftClick 'CalculatorResults'
Start-Sleep -Milliseconds 2020
$targetApp = if ($App) { $App } else { 'Calculator' }
if ([string]::IsNullOrWhiteSpace($targetApp)) { throw 'No recorded window title. Run this script with -App <process-name, window-title, or PID>.' }
winapp ui click 'CalculatorResults' --type 'Text' --root 'NavView' -a $targetApp
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 7 (exit $LASTEXITCODE)." }

# Task 8: LeftClick 'Close'
Start-Sleep -Milliseconds 1582
$targetApp = if ($App) { $App } else { 'Calculator' }
if ([string]::IsNullOrWhiteSpace($targetApp)) { throw 'No recorded window title. Run this script with -App <process-name, window-title, or PID>.' }
winapp ui click 'Close' --type 'Button' --root 'TitleBar' -a $targetApp
if ($LASTEXITCODE -ne 0) { throw "winapp failed at task 8 (exit $LASTEXITCODE)." }
