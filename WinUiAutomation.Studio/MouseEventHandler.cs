using System;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using UiAutomation.Windows;

namespace WinUiAutomation.Studio
{
    public enum MouseState
    {
        Idle,
        LeftDown,
        RightDown,
        Dragging,
        Wheel
    }

    class MouseEventHandler
    {
        static int wheelAmount = 0;
        static readonly List<UiWheelPoint> wheelPoints = new();
        static uint wheelStartedTimestamp;
        static DateTime wheelStartedDateTime;
        static string wheelNodePath;
        static MouseState s_mouseState = MouseState.Idle;
        internal static MouseState CurrentState => s_mouseState;
        internal static int PendingWheelAmount => wheelAmount;
        static int leftDown, topDown, leftMove, topMove;
        static DateTime lastRecordedDateTime = DateTime.MinValue;
        internal static Func<long> TimestampMilliseconds = () => Environment.TickCount64;
        static long dragStartedTimestamp;
        static DateTime dragStartedDateTime;
        static readonly List<UiDragPoint> dragPoints = new List<UiDragPoint>();
        static string dragNodePath;
        static RECT dragStartRect;

        // recording thread
        public static Thread s_threadRecorder = null;
        static ManualResetEvent s_eventQuitRecording = new ManualResetEvent(false);
        static ManualResetEvent s_eventRecordNow = new ManualResetEvent(false);
        static AutoResetEvent s_eventKeyboardInput = new AutoResetEvent(false);

        static POINT ptUiWalking = new POINT { X = 0, Y = 0 };
        const int nMinDist = 15;
        static int moveDist = 0;

        static string s_strUiNodePath = null;
        public static RECT s_rectCursor = new RECT();
        public static object s_lockUiPath = new object();

        public static RECT s_rectLast = new RECT();
        public static RECT s_hoverRect = new RECT();

        static readonly object s_lockHoverTimer = new object();
        static Timer hoverTimer = null;
        static int hoverTimerGeneration = 0;

        static readonly TimerCallback hoverTimerCallback = new TimerCallback((state) =>
        {
            lock (s_lockHoverTimer)
            {
                if (hoverTimer == null || state is not int generation || generation != hoverTimerGeneration)
                {
                    return;
                }

                if (AreSameRect(s_hoverRect, s_rectCursor))
                {
                    return;
                }

                int width = s_rectCursor.Right - s_rectCursor.Left;
                int height = s_rectCursor.Bottom - s_rectCursor.Top;
                decimal minimumMovement = Math.Min(width, height) > 100 ? 100 : (width + height) * 0.67m;
                if (width > 0 && height > 0 && Volatile.Read(ref moveDist) >= minimumMovement)
                {
                    CreateUiTask(
                        EnumUiTaskName.MouseHover,
                        ptUiWalking.X - s_rectCursor.Left,
                        ptUiWalking.Y - s_rectCursor.Top,
                        0,
                        0);

                    s_hoverRect = s_rectCursor;
                }
                else
                {
                    hoverTimer.Change(500, Timeout.Infinite);
                }
            }
        });

        private static void StartHoverTimer()
        {
            lock (s_lockHoverTimer)
            {
                ResetHoverMovement();
                hoverTimer?.Dispose();
                hoverTimerGeneration++;
                hoverTimer = new Timer(hoverTimerCallback, hoverTimerGeneration, 2000, Timeout.Infinite);
            }
        }

        private static void CancelHoverTimer()
        {
            lock (s_lockHoverTimer)
            {
                ResetHoverMovement();
                hoverTimer?.Dispose();
                hoverTimer = null;
                hoverTimerGeneration++;
            }
        }

        internal static void ResetRecordingState()
        {
            CancelHoverTimer();
            s_strUiNodePath = null;
            lastRecordedDateTime = DateTime.MinValue;
            s_mouseState = MouseState.Idle;
            wheelAmount = 0;
            wheelPoints.Clear();
            wheelNodePath = null;
            dragPoints.Clear();
            dragNodePath = null;
        }

        public static void Init()
        {
            ResetRecordingState();
            KeyboardEventHandler.ResetRecordingState();

            s_eventQuitRecording.Reset();
            s_eventRecordNow.Reset();
            s_eventKeyboardInput.Reset();

            s_threadRecorder = new Thread(RecorderThread);
            s_threadRecorder.IsBackground = true;
            s_threadRecorder.SetApartmentState(ApartmentState.STA);
            s_threadRecorder.Start();

            MouseKeyboardHook.StartHook();
        }

        public static void UnInit()
        {
            MouseKeyboardHook.StopHook();
            CancelHoverTimer();

            s_eventRecordNow.Reset();
            s_eventQuitRecording.Set();
            UiAutoLib.HideHighlight();
            ResolvePendingWheelTask();

            if (s_threadRecorder != null)
            {
                if (!s_threadRecorder.Join(1000) && s_threadRecorder.IsAlive)
                {
                    s_threadRecorder.Interrupt();
                    s_threadRecorder.Join(500);
                }

                s_threadRecorder = null;
            }
            KeyboardEventHandler.PublishKeyboardInput();
            ResetRecordingState();
        }

        internal static void NotifyKeyboardInput() => s_eventKeyboardInput.Set();

        internal static void ResetHoverMovement() => Interlocked.Exchange(ref moveDist, 0);

        private static bool AreSameRect(RECT rect1, RECT rect2)
        {
            return (rect1.Left == rect2.Left &&
                    rect1.Top == rect2.Top &&
                    rect1.Right == rect2.Right &&
                    rect1.Bottom == rect2.Bottom);
        }

        private static void RecorderThread()
        {
            StringBuilder sb = new StringBuilder(NativeMethods.BUFFERSIZE);
            POINT pt = new POINT { X = 0, Y = 0 };
            var curProcessId = (uint)Process.GetCurrentProcess().Id;
            bool leftToRoot = MainWindow.s_walkDirection == "Up";
            WaitHandle[] recordingEvents = { s_eventQuitRecording, s_eventKeyboardInput, s_eventRecordNow };

            try
            {
                while (true)
                {
                    int recordingEvent = WaitHandle.WaitAny(recordingEvents);
                    KeyboardEventHandler.PublishKeyboardInput();

                    if (s_eventQuitRecording.WaitOne(0))
                    {
                        break;
                    }

                    if (recordingEvent == 2)
                    {
                        NativeMethods.GetPhysicalCursorPos(out pt);
                        int dist = Math.Abs(pt.X - ptUiWalking.X) + Math.Abs(pt.Y - ptUiWalking.Y);

                        if (dist > nMinDist)
                        {
                            IntPtr hwndAtCursor = NativeMethods.WindowFromPoint(pt);
                            NativeMethods.GetWindowThreadProcessId(hwndAtCursor, out uint pid);
                            bool isOwnApp = (pid == curProcessId);
                            if (!isOwnApp)
                            {
                                ptUiWalking.X = pt.X;
                                ptUiWalking.Y = pt.Y;

                                try
                                {
                                    sb.Clear();
                                    RECT capturedRect = default;
                                    UiAutoLib.CaptureUiPath(ptUiWalking.X, ptUiWalking.Y, leftToRoot, sb, sb.Capacity, ref capturedRect);
                                    if (s_eventQuitRecording.WaitOne(0))
                                    {
                                        break;
                                    }
                                    SetCapturedPath(sb.ToString(), capturedRect);

                                    if (s_mouseState == MouseState.Idle && !AreSameRect(s_rectCursor, s_rectLast))
                                    {
                                        StartHoverTimer();
                                    }
                                }
                                catch (Exception ex)
                                {
                                    // UI Automation calls against a foreign (possibly hung/elevated)
                                    // window can throw (e.g. COMException). Don't let a single bad
                                    // sample kill the recorder thread -- log and keep walking.
                                    Debug.WriteLine($"GetUiNodePath failed: {ex.Message}");
                                }
                                finally
                                {
                                    // A capture already in progress can post another frame after Stop.
                                    if (s_eventQuitRecording.WaitOne(0))
                                    {
                                        UiAutoLib.HideHighlight();
                                    }
                                }
                            }
                        }

                        if (s_eventQuitRecording.WaitOne(0))
                        {
                            break;
                        }
                        s_eventRecordNow.Reset();
                    }
                }
            }
            catch (ThreadInterruptedException)
            {
            }
        }

        internal static void SetCapturedPath(string nodePath, RECT rect)
        {
            lock (s_lockUiPath)
            {
                s_rectLast = s_rectCursor;
                s_rectCursor = rect;
                s_strUiNodePath = nodePath;
            }
        }

        public static void MouseMove(int left, int top)
        {
            if (s_mouseState == MouseState.LeftDown)
            {
                CancelHoverTimer();
                s_mouseState = MouseState.Dragging;
                RecordDragPoint(left, top);
                s_eventRecordNow.Reset();
                return;
            }

            if (s_mouseState == MouseState.Dragging)
            {
                CancelHoverTimer();
                RecordDragPoint(left, top);
                return;
            }

            int dist = Math.Abs(left - leftMove) + Math.Abs(top - topMove);
            if (dist < nMinDist)
            {
                s_eventRecordNow.Reset();
                return;
            }

            Interlocked.Add(ref moveDist, dist);
            leftMove = left;
            topMove = top;

            if (wheelAmount != 0)
            {
                CancelHoverTimer();
                ResolvePendingWheelTask();
            }

            s_eventRecordNow.Set();
        }

        private static void RecordDragPoint(int left, int top)
        {
            var point = new UiDragPoint(left - leftDown, top - topDown,
                checked((int)(TimestampMilliseconds() - dragStartedTimestamp)));
            if (dragPoints.Count == 0 || dragPoints[^1].DeltaX != point.DeltaX || dragPoints[^1].DeltaY != point.DeltaY)
                dragPoints.Add(point);
        }

        static void CreateUiTask(EnumUiTaskName taskName, int leftLocal, int topLocal, int delaX, int deltaY, UiDragGesture gesture = null)
        {
            CancelHoverTimer();
            string uiPath;
            lock (MouseEventHandler.s_lockUiPath)
            {
                uiPath = gesture == null ? MouseEventHandler.s_strUiNodePath : dragNodePath;
            }

            if (string.IsNullOrEmpty(uiPath))
            {
                // No UI path has been captured yet (e.g. the very first click right
                // after Init(), before the recorder thread has walked anything).
                Debug.WriteLine("CreateUiTask skipped: no UI path captured yet.");
                return;
            }

            lastRecordedDateTime = System.DateTime.Now;

            var nodesRootToLeaf = UiTreeNode.UiTreeNodesFromString(uiPath);
            var lastRecordedUi = new RecordedUiTask(nodesRootToLeaf, taskName);
            lastRecordedUi.LeftLocal = leftLocal;
            lastRecordedUi.TopLocal = topLocal;
            lastRecordedUi.DeltaX = delaX;
            lastRecordedUi.DeltaY = deltaY;
            lastRecordedUi.DragGesture = gesture;
            lock (s_lockUiPath)
            {
                KeyboardEventHandler.PublishKeyboardInput();
                MainWindow.AddRecordedUi(lastRecordedUi, gesture == null ? null : dragStartedDateTime);
            }
        }

        internal static void ResolvePendingWheelTask()
        {
            lock (s_lockUiPath)
            {
                if (wheelPoints.Count == 0) return;
                var nodes = string.IsNullOrEmpty(wheelNodePath)
                    ? new List<UiTreeNode>() : UiTreeNode.UiTreeNodesFromString(wheelNodePath);
                var task = new RecordedUiTask(nodes, EnumUiTaskName.MouseWheel)
                {
                    LeftLocal = wheelPoints[0].ScreenX,
                    TopLocal = wheelPoints[0].ScreenY,
                    DeltaX = wheelPoints.Count,
                    DeltaY = wheelAmount,
                    WheelGesture = new UiWheelGesture { Points = wheelPoints.ToArray() }
                };
                wheelAmount = 0;
                wheelPoints.Clear();
                wheelNodePath = null;
                if (s_mouseState == MouseState.Wheel)
                {
                    s_mouseState = MouseState.Idle;
                }
                lastRecordedDateTime = DateTime.Now;
                MainWindow.AddRecordedUi(task, wheelStartedDateTime);
            }
        }

        public static void MouseWheel(int left, int top, short delta, uint? eventTime = null)
        {
            if (delta == 0) return;
            uint now = eventTime ?? unchecked((uint)TimestampMilliseconds());
            CancelHoverTimer();
            lock (s_lockUiPath)
            {
                if (wheelAmount != 0 && Math.Sign(wheelAmount) != Math.Sign(delta))
                    ResolvePendingWheelTask();
                if (wheelPoints.Count == 0)
                {
                    KeyboardEventHandler.PublishKeyboardInput();
                    wheelStartedTimestamp = now;
                    wheelStartedDateTime = DateTime.UtcNow;
                    wheelNodePath = s_strUiNodePath;
                    s_mouseState = MouseState.Wheel;
                }
                wheelPoints.Add(new UiWheelPoint(left, top, delta, unchecked((int)(now - wheelStartedTimestamp))));
                wheelAmount += delta;
            }
        }

        public static void LeftMouseDown(int left, int top)
        {
            KeyboardEventHandler.PublishKeyboardInput();
            CancelHoverTimer();
            ResolvePendingWheelTask();

            lock (MouseEventHandler.s_lockUiPath)
            {
                if (s_mouseState == MouseState.Idle)
                {
                    s_mouseState = MouseState.LeftDown;
                    leftDown = left;
                    topDown = top;
                    dragStartedTimestamp = TimestampMilliseconds();
                    dragStartedDateTime = DateTime.UtcNow;
                    dragPoints.Clear();
                    dragNodePath = s_strUiNodePath;
                    dragStartRect = s_rectCursor;
                }
            }
        }

        public static void LeftMouseUp(int left, int top)
        {
            KeyboardEventHandler.PublishKeyboardInput();
            s_eventRecordNow.Reset();

            ResolvePendingWheelTask();
            var leftLocal = leftDown - s_rectCursor.Left;
            var topLocal = topDown - s_rectCursor.Top;
            var deltaX = left - leftDown;
            var deltaY = top - topDown;

            if (s_mouseState == MouseState.LeftDown || s_mouseState == MouseState.Dragging)
                RecordDragPoint(left, top);

            if ((s_mouseState == MouseState.LeftDown || s_mouseState == MouseState.Dragging) &&
                dragPoints.Exists(point => Math.Abs(point.DeltaX) + Math.Abs(point.DeltaY) > 1))
            {
                var gesture = new UiDragGesture
                {
                    Points = dragPoints.ToArray(),
                    DurationMilliseconds = checked((int)(TimestampMilliseconds() - dragStartedTimestamp))
                };
                CreateUiTask(EnumUiTaskName.Drag, leftDown - dragStartRect.Left, topDown - dragStartRect.Top, deltaX, deltaY, gesture);
            }
            else
            {
                int RecordedGapMs = 0;
                if (lastRecordedDateTime != DateTime.MinValue)
                {
                    RecordedGapMs = (int)(System.DateTime.Now - lastRecordedDateTime).TotalMilliseconds;
                }

                if (lastRecordedDateTime != DateTime.MinValue && RecordedGapMs < NativeMethods.GetDoubleClickTime())
                {
                    if (!RecordedUiTask.LeftClickToDoubleClick())
                    {
                        CreateUiTask(EnumUiTaskName.LeftClick, leftLocal, topLocal, deltaX, deltaY);
                    }
                }
                else
                {
                    CreateUiTask(EnumUiTaskName.LeftClick, leftLocal, topLocal, deltaX, deltaY);
                }
            }

            s_mouseState = MouseState.Idle;
            dragPoints.Clear();
            dragNodePath = null;
        }

        public static void RightMouseDown(int left, int top)
        {
            KeyboardEventHandler.PublishKeyboardInput();
            ResolvePendingWheelTask();

            if (s_mouseState == MouseState.Idle)
            {
                s_mouseState = MouseState.RightDown;
                leftDown = left;
                topDown = top;
            }
        }

        public static void RightMouseUp(int left, int top)
        {
            s_eventRecordNow.Reset();

            if (s_mouseState == MouseState.RightDown)
            {
                ResolvePendingWheelTask();

                CreateUiTask(EnumUiTaskName.RightClick,
                    leftDown - s_rectCursor.Left,
                    topDown - s_rectCursor.Top,
                    left - leftDown,
                    top - topDown);

                s_mouseState = MouseState.Idle;
            }
        }
    }
}