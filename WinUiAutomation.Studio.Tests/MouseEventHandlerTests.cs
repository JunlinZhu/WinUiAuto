using Microsoft.VisualStudio.TestTools.UnitTesting;
using UiAutomation.Windows;
using System.Reflection;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MouseEventHandlerTests
{
    private long timestamp;

    [TestInitialize]
    public void Initialize()
    {
        MouseEventHandler.ResetRecordingState();
        KeyboardEventHandler.ResetRecordingState();
        RecordedUiTask.s_listRecordedUi.Clear();
        UiTreeNode.s_uiTreeNodes.Clear();
        MouseEventHandler.TimestampMilliseconds = () => timestamp;
        MouseEventHandler.SetCapturedPath("[{\"controlType\":\"Pane\",\"name\":\"Comments\",\"position\":0,\"x\":100,\"y\":200,\"w\":500,\"h\":500}]",
            new RECT { Left = 100, Top = 200, Right = 600, Bottom = 700 });
    }

    [TestCleanup]
    public void Cleanup()
    {
        MouseEventHandler.ResetRecordingState();
        KeyboardEventHandler.ResetRecordingState();
        MouseEventHandler.TimestampMilliseconds = () => Environment.TickCount64;
        RecordedUiTask.s_listRecordedUi.Clear();
        UiTreeNode.s_uiTreeNodes.Clear();
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(15, false)]
    [DataRow(16, false)]
    [DataRow(30, false)]
    [DataRow(31, false)]
    [DataRow(99, false)]
    [DataRow(100, true)]
    [DataRow(101, true)]
    public void LargeTargetHoverRequiresAtLeast100PixelsOfMovement(int distance, bool expectedHover)
    {
        StartHoverTimerForTest();

        MouseEventHandler.MouseMove(110 + distance, 220);
        InvokeHoverTimerForTest();

        Assert.AreEqual(expectedHover ? 1 : 0, RecordedUiTask.s_listRecordedUi.Count);
        if (expectedHover)
        {
            Assert.AreEqual(EnumUiTaskName.MouseHover, RecordedUiTask.s_listRecordedUi.Single().UiTaskName);
        }
    }

    [TestMethod]
    [DataRow(101, 101, 99, false)]
    [DataRow(101, 101, 100, true)]
    [DataRow(100, 100, 133, false)]
    [DataRow(100, 100, 134, true)]
    [DataRow(40, 40, 53, false)]
    [DataRow(40, 40, 54, true)]
    [DataRow(200, 40, 160, false)]
    [DataRow(200, 40, 161, true)]
    [DataRow(40, 200, 160, false)]
    [DataRow(40, 200, 161, true)]
    [DataRow(0, 40, 100, false)]
    public void HoverThresholdDependsOnCapturedSize(int width, int height, int distance, bool expectedHover)
    {
        MouseEventHandler.s_rectCursor = new RECT { Left = 100, Top = 200, Right = 100 + width, Bottom = 200 + height };
        StartHoverTimerForTest();

        MouseEventHandler.MouseMove(110 + distance, 220);
        InvokeHoverTimerForTest();

        Assert.AreEqual(expectedHover ? 1 : 0, RecordedUiTask.s_listRecordedUi.Count);
    }

    [TestMethod]
    [DataRow(15)]
    [DataRow(16)]
    public void SmallMovementReturningToTheStartDoesNotCreateHover(int distance)
    {
        StartHoverTimerForTest();

        MouseEventHandler.MouseMove(110 + distance, 220);
        MouseEventHandler.MouseMove(110, 220);
        InvokeHoverTimerForTest();

        Assert.AreEqual(0, RecordedUiTask.s_listRecordedUi.Count);
    }

    [TestMethod]
    public void HoverUsesCumulativeMovementRatherThanNetDisplacement()
    {
        StartHoverTimerForTest();

        MouseEventHandler.MouseMove(135, 220);
        MouseEventHandler.MouseMove(135, 245);
        MouseEventHandler.MouseMove(110, 245);
        InvokeHoverTimerForTest();
        Assert.AreEqual(0, RecordedUiTask.s_listRecordedUi.Count);

        MouseEventHandler.MouseMove(110, 220);
        InvokeHoverTimerForTest();

        Assert.AreEqual(EnumUiTaskName.MouseHover, RecordedUiTask.s_listRecordedUi.Single().UiTaskName);
    }

    [TestMethod]
    public void HoverDoesNotRepeatForTheSameElementRectangle()
    {
        StartHoverTimerForTest();
        MouseEventHandler.s_hoverRect = MouseEventHandler.s_rectCursor;

        MouseEventHandler.MouseMove(210, 220);
        InvokeHoverTimerForTest();

        Assert.AreEqual(0, RecordedUiTask.s_listRecordedUi.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void KeyboardTasksResetCumulativeHoverMovement(bool appendToExistingTask)
    {
        if (appendToExistingTask)
        {
            KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, VirtualKeys.A, 0);
            KeyboardEventHandler.RecordKey(KeyboardEvents.KeyUp, VirtualKeys.A, 0);
            KeyboardEventHandler.PublishKeyboardInput();
        }
        StartHoverTimerForTest();
        MouseEventHandler.MouseMove(210, 220);

        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, VirtualKeys.B, 0);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyUp, VirtualKeys.B, 0);
        KeyboardEventHandler.PublishKeyboardInput();

        Assert.AreEqual(0, typeof(MouseEventHandler)
            .GetField("moveDist", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null));
        InvokeHoverTimerForTest();
        RecordedUiTask keyboardTask = RecordedUiTask.s_listRecordedUi.Single();
        Assert.AreEqual(EnumUiTaskName.KeyboardInput, keyboardTask.UiTaskName);
        byte[] expectedKeys = appendToExistingTask
            ? [0, 0x41, 1, 0x41, 0, 0x42, 1, 0x42]
            : [0, 0x42, 1, 0x42];
        CollectionAssert.AreEqual(expectedKeys, Convert.FromBase64String(keyboardTask.Base64Text));

        MouseEventHandler.MouseMove(260, 220);
        InvokeHoverTimerForTest();
        Assert.AreEqual(1, RecordedUiTask.s_listRecordedUi.Count);

        MouseEventHandler.MouseMove(310, 220);
        InvokeHoverTimerForTest();
        CollectionAssert.AreEqual(new[] { EnumUiTaskName.KeyboardInput, EnumUiTaskName.MouseHover },
            RecordedUiTask.s_listRecordedUi.Select(task => task.UiTaskName).ToArray());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void EmptyKeyboardInputDoesNotResetHoverMovement(string? input)
    {
        StartHoverTimerForTest();
        MouseEventHandler.MouseMove(210, 220);

        KeyboardEventHandler.AddKeyboardInputTask(ref input, false, false, false);
        KeyboardEventHandler.PublishKeyboardInput();
        InvokeHoverTimerForTest();

        Assert.AreEqual(EnumUiTaskName.MouseHover, RecordedUiTask.s_listRecordedUi.Single().UiTaskName);
    }

    private static void StartHoverTimerForTest()
    {
        MouseEventHandler.s_hoverRect = default;
        typeof(MouseEventHandler).GetField("leftMove", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, 110);
        typeof(MouseEventHandler).GetField("topMove", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, 220);
        typeof(MouseEventHandler).GetMethod("StartHoverTimer", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        StopHoverTimerSchedulingForTest();
    }

    private static void InvokeHoverTimerForTest()
    {
        var callback = (TimerCallback)typeof(MouseEventHandler)
            .GetField("hoverTimerCallback", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        object generation = typeof(MouseEventHandler)
            .GetField("hoverTimerGeneration", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        callback(generation);
        StopHoverTimerSchedulingForTest();
    }

    private static void StopHoverTimerSchedulingForTest()
    {
        var timer = (Timer?)typeof(MouseEventHandler)
            .GetField("hoverTimer", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
        timer?.Change(Timeout.Infinite, Timeout.Infinite);
    }

    [TestMethod]
    public void StationaryClicksKeepBufferedKeyboardTasksInRecordedOrder()
    {
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, VirtualKeys.A, 0);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyUp, VirtualKeys.A, 0);
        MouseEventHandler.LeftMouseDown(110, 220);
        MouseEventHandler.LeftMouseUp(110, 220);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, VirtualKeys.B, 0);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyUp, VirtualKeys.B, 0);
        MouseEventHandler.RightMouseDown(110, 220);
        MouseEventHandler.RightMouseUp(110, 220);

        CollectionAssert.AreEqual(new[] { EnumUiTaskName.KeyboardInput, EnumUiTaskName.LeftClick,
            EnumUiTaskName.KeyboardInput, EnumUiTaskName.RightClick },
            RecordedUiTask.s_listRecordedUi.Select(task => task.UiTaskName).ToArray());
        CollectionAssert.AreEqual(new byte[] { 0, 0x41, 1, 0x41 }, Convert.FromBase64String(RecordedUiTask.s_listRecordedUi[0].Base64Text));
        CollectionAssert.AreEqual(new byte[] { 0, 0x42, 1, 0x42 }, Convert.FromBase64String(RecordedUiTask.s_listRecordedUi[2].Base64Text));
    }

    [TestMethod]
    public void KeyboardInputBetweenLeftClicksPreventsDoubleClickConversion()
    {
        MouseEventHandler.LeftMouseDown(110, 220);
        MouseEventHandler.LeftMouseUp(110, 220);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, VirtualKeys.A, 0);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyUp, VirtualKeys.A, 0);
        MouseEventHandler.LeftMouseDown(110, 220);
        MouseEventHandler.LeftMouseUp(110, 220);

        CollectionAssert.AreEqual(new[] { EnumUiTaskName.LeftClick, EnumUiTaskName.KeyboardInput, EnumUiTaskName.LeftClick },
            RecordedUiTask.s_listRecordedUi.Select(task => task.UiTaskName).ToArray());
        CollectionAssert.AreEqual(new byte[] { 0, 0x41, 1, 0x41 }, Convert.FromBase64String(RecordedUiTask.s_listRecordedUi[1].Base64Text));
    }

    [TestMethod]
    public void ConsecutiveLeftClicksStillProduceADoubleClick()
    {
        MouseEventHandler.LeftMouseDown(110, 220);
        MouseEventHandler.LeftMouseUp(110, 220);
        MouseEventHandler.LeftMouseDown(110, 220);
        MouseEventHandler.LeftMouseUp(110, 220);

        Assert.AreEqual(EnumUiTaskName.LeftDblClick, RecordedUiTask.s_listRecordedUi.Single().UiTaskName);
    }

    [TestMethod]
    public void DragRecordsPathAndEdgeHoldAgainstThePressTarget()
    {
        MouseEventHandler.LeftMouseDown(110, 220);
        timestamp = 100;
        MouseEventHandler.MouseMove(120, 300);
        timestamp = 300;
        MouseEventHandler.MouseMove(130, 680);
        timestamp = 1000;
        MouseEventHandler.MouseMove(130, 680);
        MouseEventHandler.SetCapturedPath("[{\"controlType\":\"Pane\",\"name\":\"Other\",\"position\":0}]",
            new RECT { Left = 500, Top = 600 });
        timestamp = 2300;
        MouseEventHandler.LeftMouseUp(130, 680);

        RecordedUiTask task = RecordedUiTask.s_listRecordedUi.Single();
        Assert.AreEqual(EnumUiTaskName.Drag, task.UiTaskName);
        Assert.AreEqual(10, task.LeftLocal);
        Assert.AreEqual(20, task.TopLocal);
        StringAssert.Contains(task.GetJson(), "Comments");
        Assert.AreEqual(2300, task.DragGesture.DurationMilliseconds);
        CollectionAssert.AreEqual(new[] { new UiDragPoint(10, 80, 100), new UiDragPoint(20, 460, 300) }, task.DragGesture.Points.ToArray());
        Assert.AreEqual(2000, task.DragGesture.DurationMilliseconds - task.DragGesture.Points[^1].ElapsedMilliseconds);
        Assert.AreSame(task.DragGesture, task.ToAutomationTask(false, false, false).DragGesture);
    }

    [TestMethod]
    public void StudioSaveLoadPreservesRecordedDragTimeline()
    {
        MouseEventHandler.LeftMouseDown(110, 220);
        timestamp = 100;
        MouseEventHandler.MouseMove(130, 680);
        timestamp = 2300;
        MouseEventHandler.LeftMouseUp(130, 680);
        RecordedUiTask original = RecordedUiTask.s_listRecordedUi.Single();
        string file = Path.Combine(Path.GetTempPath(), $"timed-drag-{Guid.NewGuid():N}.winui-skill.json");
        try
        {
            RecordedUiTask.SaveRecordedUiTask(file);
            RecordedUiTask.ReadRecordedUiTask(file);

            RecordedUiTask loaded = RecordedUiTask.s_listRecordedUi.Single();
            Assert.AreEqual(EnumUiTaskName.Drag, loaded.UiTaskName);
            Assert.AreEqual(original.GetJson(), loaded.GetJson());
            Assert.AreEqual(original.DragGesture.DurationMilliseconds, loaded.DragGesture.DurationMilliseconds);
            CollectionAssert.AreEqual(original.DragGesture.Points.ToArray(), loaded.DragGesture.Points.ToArray());
            Assert.AreEqual((20, 460), (loaded.DeltaX, loaded.DeltaY));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public void ReleasePositionCanEstablishADragWithoutIntermediateMoves()
    {
        MouseEventHandler.LeftMouseDown(110, 220);
        timestamp = 500;
        MouseEventHandler.LeftMouseUp(130, 300);

        RecordedUiTask task = RecordedUiTask.s_listRecordedUi.Single();
        Assert.AreEqual(EnumUiTaskName.Drag, task.UiTaskName);
        Assert.AreEqual(500, task.DragGesture.DurationMilliseconds);
        Assert.AreEqual(new UiDragPoint(20, 80, 500), task.DragGesture.Points.Single());
    }

    [TestMethod]
    public void DragReturningToItsStartRetainsItsTimelineAndReleasePosition()
    {
        MouseEventHandler.LeftMouseDown(110, 220);
        timestamp = 100;
        MouseEventHandler.MouseMove(130, 300);
        timestamp = 500;
        MouseEventHandler.LeftMouseUp(110, 220);

        RecordedUiTask task = RecordedUiTask.s_listRecordedUi.Single();
        Assert.AreEqual(EnumUiTaskName.Drag, task.UiTaskName);
        Assert.AreEqual(0, task.DeltaX);
        Assert.AreEqual(0, task.DeltaY);
        Assert.AreEqual(new UiDragPoint(0, 0, 500), task.DragGesture.Points[^1]);
    }

    [TestMethod]
    public void ResetDiscardsUnfinishedGestureBetweenSessions()
    {
        MouseEventHandler.LeftMouseDown(110, 220);
        timestamp = 100;
        MouseEventHandler.MouseMove(130, 300);
        MouseEventHandler.ResetRecordingState();
        Initialize();
        timestamp = 500;
        MouseEventHandler.LeftMouseDown(110, 220);
        timestamp = 600;
        MouseEventHandler.MouseMove(120, 230);
        timestamp = 800;
        MouseEventHandler.LeftMouseUp(120, 230);

        UiDragGesture gesture = RecordedUiTask.s_listRecordedUi.Single().DragGesture;
        Assert.AreEqual(300, gesture.DurationMilliseconds);
        CollectionAssert.AreEqual(new[] { new UiDragPoint(10, 10, 100) }, gesture.Points.ToArray());
    }

    [TestMethod]
    public void RecordedGapEndsAtPressRatherThanRelease()
    {
        MainWindow.AddRecordedUi(new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", false, false, false));
        DateTime now = DateTime.UtcNow;
        typeof(MainWindow).GetField("s_lastRecordedTaskTimeUtc", BindingFlags.Static | BindingFlags.NonPublic)!
            .SetValue(null, now.AddSeconds(-5));
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, "AQID", false, false, false);

        MainWindow.AddRecordedUi(task, now.AddSeconds(-4));

        Assert.AreEqual(1000, task.RecordedGapMs);
    }

    [TestMethod]
    public void WheelKeepsOriginalScreenPointsAndTimingAcrossMoveStopAndSave()
    {
        MouseEventHandler.MouseWheel(-30, 240, -80, uint.MaxValue - 9);
        MouseEventHandler.MouseWheel(-28, 239, -40, 10);
        MouseEventHandler.MouseMove(800, 900);
        MouseEventHandler.MouseWheel(800, 900, 120, 50);
        MouseEventHandler.UnInit();
        string file = Path.Combine(Path.GetTempPath(), $"wheel-{Guid.NewGuid():N}.winui-skill.json");
        try
        {
            RecordedUiTask.SaveRecordedUiTask(file);
            RecordedUiTask.ReadRecordedUiTask(file);
            var tasks = RecordedUiTask.s_listRecordedUi.ToArray();
            Assert.AreEqual(2, tasks.Length);
            Assert.AreEqual(-120, tasks[0].DeltaY);
            CollectionAssert.AreEqual(new[] { new UiWheelPoint(-30, 240, -80, 0), new UiWheelPoint(-28, 239, -40, 20) },
                tasks[0].WheelGesture.Points.ToArray());
            Assert.AreEqual(new UiWheelPoint(800, 900, 120, 0), tasks[1].WheelGesture.Points.Single());
            string code = tasks[0].CreateCSCode(3, 2);
            StringAssert.Contains(code, "new(-28, 239, -40, 20)");
            StringAssert.Contains(code, "UiAction.MouseWheel, default, p.ScreenX, p.ScreenY, 1, p.Delta");
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public void FirstWheelWithoutCapturedPathIsNotDropped()
    {
        MouseEventHandler.ResetRecordingState();
        MouseEventHandler.MouseWheel(0, 0, 120);
        MouseEventHandler.UnInit();
        var task = RecordedUiTask.s_listRecordedUi.Single().ToAutomationTask(false);
        Assert.AreEqual(new UiWheelPoint(0, 0, 120, 0), task.WheelGesture!.Points.Single());
    }

    [TestMethod]
    public void WheelDeltasAccumulateAndFlushBeforeLeftPress()
    {
        MouseEventHandler.MouseWheel(10, 20, 80);
        MouseEventHandler.MouseWheel(10, 20, 40);

        Assert.AreEqual(MouseState.Wheel, MouseEventHandler.CurrentState);
        Assert.AreEqual(120, MouseEventHandler.PendingWheelAmount);

        MouseEventHandler.MouseWheel(10, 20, -30);

        Assert.AreEqual(MouseState.Wheel, MouseEventHandler.CurrentState);
        Assert.AreEqual(-30, MouseEventHandler.PendingWheelAmount);

        MouseEventHandler.LeftMouseDown(10, 20);

        Assert.AreEqual(MouseState.LeftDown, MouseEventHandler.CurrentState);
        Assert.AreEqual(0, MouseEventHandler.PendingWheelAmount);

        MouseEventHandler.LeftMouseUp(10, 20);

        Assert.AreEqual(MouseState.Idle, MouseEventHandler.CurrentState);
        Assert.AreEqual(0, MouseEventHandler.PendingWheelAmount);
    }
}
