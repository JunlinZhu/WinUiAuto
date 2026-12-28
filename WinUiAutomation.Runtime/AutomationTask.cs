using UiAutomation.Windows;

namespace WinUiAutomation.Runtime;

public enum AutomationTaskAction
{
    KeyboardInput,
    LeftClick,
    RightClick,
    LeftDoubleClick,
    Drag,
    MouseWheel,
    MouseHover,
    DefaultInvoke
}

public sealed record AutomationSequence
{
    public string? Name { get; init; }
    public required IReadOnlyList<AutomationTask> Tasks { get; init; }
}

public sealed record AutomationTask
{
    public required AutomationTaskAction Action { get; init; }
    public string? NodePath { get; init; }
    public string? KeyboardInput { get; init; }
    public bool CapsLock { get; init; }
    public bool NumLock { get; init; }
    public bool ScrollLock { get; init; }
    public int OffsetX { get; init; }
    public int OffsetY { get; init; }
    public int DeltaX { get; init; }
    public int DeltaY { get; init; }
    public UiDragGesture? DragGesture { get; init; }
    public UiWheelGesture? WheelGesture { get; init; }
    public TimeSpan DelayBefore { get; init; }

    internal void ValidateGestures()
    {
        if (WheelGesture is not null)
        {
            if (Action != AutomationTaskAction.MouseWheel || !string.IsNullOrWhiteSpace(NodePath))
                throw new ArgumentException("Timed wheel input requires a targetless wheel task.", nameof(WheelGesture));
            WheelGesture.Validate();
            if (WheelGesture.Points.Sum(p => (long)p.Delta) != DeltaY)
                throw new ArgumentException("Wheel events must match the total scroll delta.", nameof(WheelGesture));
        }
        if (DragGesture is null) return;
        if (Action != AutomationTaskAction.Drag)
            throw new ArgumentException("Only drag tasks may contain a timed drag gesture.", nameof(DragGesture));
        DragGesture.Validate();
        UiDragPoint last = DragGesture.Points[^1];
        if (last.DeltaX != DeltaX || last.DeltaY != DeltaY)
            throw new ArgumentException("The final drag point must match the task displacement.", nameof(DragGesture));
    }

    internal UiAction ToUiAction() => Action switch
    {
        AutomationTaskAction.DefaultInvoke => UiAction.DefaultInvoke,
        AutomationTaskAction.LeftClick => UiAction.LeftClick,
        AutomationTaskAction.RightClick => UiAction.RightClick,
        AutomationTaskAction.LeftDoubleClick => UiAction.LeftDoubleClick,
        AutomationTaskAction.Drag => UiAction.Drag,
        AutomationTaskAction.MouseWheel => UiAction.MouseWheel,
        AutomationTaskAction.MouseHover => UiAction.MouseHover,
        _ => throw new InvalidOperationException($"{Action} is not a mouse action.")
    };
}

public sealed record RetryPolicy
{
    public int MaxAttempts { get; init; } = 3;
    public TimeSpan Delay { get; init; } = TimeSpan.FromSeconds(1);
}

public sealed record StabilityPolicy
{
    public int MaxChecks { get; init; } = 2;
    public TimeSpan Delay { get; init; } = TimeSpan.FromSeconds(1);
}

public sealed record PlaybackOptions
{
    public RetryPolicy LocateRetry { get; init; } = new();
    public StabilityPolicy Stability { get; init; } = new();
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromMilliseconds(1000);
    public TimeSpan PostActionDelay { get; init; } = TimeSpan.FromMilliseconds(200);
    public TimeSpan InterTaskDelay { get; init; } = TimeSpan.Zero;
    public TimeSpan MaximumTaskDelay { get; init; } = TimeSpan.FromSeconds(10);
    public bool FlashDuringStabilityChecks { get; init; } = true;
    public bool UseSameBoundsParentFallback { get; init; } = true;
    public bool DryRun { get; init; }
}

public enum PlaybackTaskStatus
{
    Succeeded,
    ElementNotFound,
    ElementNotStable,
    Canceled
}

public sealed record PlaybackTaskResult(
    int Index,
    AutomationTask Task,
    PlaybackTaskStatus Status,
    UiRectangle Bounds,
    bool UsedParentFallback,
    int LocateAttempts)
{
    public bool InputSent { get; init; }
}

public sealed record PlaybackResult(IReadOnlyList<PlaybackTaskResult> Tasks, bool WasCanceled)
{
    public int SucceededCount => Tasks.Count(task => task.Status == PlaybackTaskStatus.Succeeded);
}

public sealed record PlaybackProgress(int Index, AutomationTask Task);