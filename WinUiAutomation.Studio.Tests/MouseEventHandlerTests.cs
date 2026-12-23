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
