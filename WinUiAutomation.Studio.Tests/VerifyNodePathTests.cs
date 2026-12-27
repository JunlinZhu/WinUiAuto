using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UiAutomation.Windows;
using WinUiAutomation.Runtime;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
[DoNotParallelize]
public sealed class VerifyNodePathTests
{
    [TestMethod]
    public void StudioPlaybackOptionsUseSevenRetriesAndFixedTaskSpacing()
    {
        PlaybackOptions options = VerifyNodePath.CreatePlaybackOptions();

        Assert.AreEqual(8, options.LocateRetry.MaxAttempts);
        Assert.AreEqual(TimeSpan.FromMilliseconds(1000), options.LocateRetry.Delay);
        Assert.AreEqual(TimeSpan.Zero, options.MaximumTaskDelay);
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), options.InterTaskDelay);
        Assert.AreEqual(TimeSpan.Zero, options.PostActionDelay);
        Assert.AreEqual(new PlaybackOptions().InitialDelay, options.InitialDelay);
        Assert.AreEqual(new PlaybackOptions().Stability, options.Stability);
    }

    [TestMethod]
    public void StudioPlaybackWaitsOneSecondBeforeEachRetryAndSucceedsOnSeventhRetry()
    {
        var attemptTimes = new List<long>();
        var driver = new PlaybackDriver
        {
            FoundOnAttempt = 8,
            OnStep = () => attemptTimes.Add(Stopwatch.GetTimestamp())
        };
        PlaybackOptions options = VerifyNodePath.CreatePlaybackOptions() with
        {
            InitialDelay = TimeSpan.Zero,
            Stability = new StabilityPolicy { MaxChecks = 1, Delay = TimeSpan.Zero }
        };

        PlaybackResult result = new AutomationPlayback(driver).Play(
            new[] { new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "target" } }, options);

        Assert.AreEqual(PlaybackTaskStatus.Succeeded, result.Tasks.Single().Status);
        Assert.AreEqual(8, result.Tasks.Single().LocateAttempts);
        Assert.AreEqual(8, attemptTimes.Count);
        Assert.AreEqual(1, driver.MouseActions);
        for (int index = 1; index < attemptTimes.Count; index++)
            Assert.IsTrue(Stopwatch.GetElapsedTime(attemptTimes[index - 1], attemptTimes[index]) >= TimeSpan.FromMilliseconds(1000),
                $"Retry {index} started before its 1,000 ms wait finished.");
    }

    [TestMethod]
    public void StudioPlaybackStopsLocatingAfterSevenFailedRetriesWithoutSendingInput()
    {
        var driver = new PlaybackDriver { FoundOnAttempt = int.MaxValue };
        PlaybackOptions options = VerifyNodePath.CreatePlaybackOptions();
        options = options with
        {
            InitialDelay = TimeSpan.Zero,
            LocateRetry = options.LocateRetry with { Delay = TimeSpan.Zero }
        };

        PlaybackResult result = new AutomationPlayback(driver).Play(
            new[] { new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "target" } }, options);

        Assert.AreEqual(PlaybackTaskStatus.ElementNotFound, result.Tasks.Single().Status);
        Assert.AreEqual(8, result.Tasks.Single().LocateAttempts);
        Assert.AreEqual(8, driver.LocateAttempts);
        Assert.AreEqual(0, driver.MouseActions);
        Assert.IsFalse(result.Tasks.Single().InputSent);
    }

    [TestMethod]
    public void StudioPlaybackIgnoresRecordedGapsAndWaitsAfterEveryTaskIncludingFailedLookupsAndDrags()
    {
        var afterTask = new Stopwatch();
        var driver = new PlaybackDriver
        {
            OnStep = () =>
            {
                if (afterTask.IsRunning)
                    Assert.IsTrue(afterTask.Elapsed >= TimeSpan.FromMilliseconds(250), "The next task started too early.");
            }
        };
        var recordedTasks = new[]
        {
            new RecordedUiTask(EnumUiTaskName.KeyboardInput, "", false, false, false),
            new RecordedUiTask(EnumUiTaskName.MouseWheel, "", false, false, false),
            new RecordedUiTask(EnumUiTaskName.LeftClick, "", false, false, false) { _strPath = "missing" },
            new RecordedUiTask(EnumUiTaskName.Drag, "", false, false, false)
            {
                _strPath = "target",
                DragGesture = new UiDragGesture { DurationMilliseconds = 300, Points = new[] { new UiDragPoint(0, 0, 0) } }
            },
            new RecordedUiTask(EnumUiTaskName.LeftClick, "", false, false, false) { _strPath = "target" },
            new RecordedUiTask(EnumUiTaskName.KeyboardInput, "", false, false, false)
        };
        foreach (RecordedUiTask task in recordedTasks)
            task.RecordedGapMs = 5000;
        AutomationTask[] tasks = recordedTasks.Select(task => task.ToAutomationTask(false)).ToArray();
        PlaybackOptions options = VerifyNodePath.CreatePlaybackOptions() with
        {
            InitialDelay = TimeSpan.Zero,
            LocateRetry = new RetryPolicy { MaxAttempts = 1, Delay = TimeSpan.Zero },
            Stability = new StabilityPolicy { MaxChecks = 1, Delay = TimeSpan.Zero }
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        PlaybackResult result = new AutomationPlayback(driver).Play(tasks, options,
            cancellationToken: timeout.Token, taskCompleted: _ => afterTask.Restart());

        Assert.IsFalse(result.WasCanceled, "Recorded five-second gaps must not be replayed.");
        CollectionAssert.AreEqual(new[]
        {
            PlaybackTaskStatus.Succeeded, PlaybackTaskStatus.Succeeded, PlaybackTaskStatus.ElementNotFound,
            PlaybackTaskStatus.Succeeded, PlaybackTaskStatus.Succeeded, PlaybackTaskStatus.Succeeded
        }, result.Tasks.Select(task => task.Status).ToArray());
        Assert.AreEqual(2, driver.KeyboardInputs);
        Assert.AreEqual(2, driver.MouseActions);
        Assert.AreEqual(1, driver.DragActions);
        Assert.IsTrue(tasks.All(task => task.DelayBefore == TimeSpan.FromSeconds(5)), "Playback must not mutate saved gaps.");
    }

    [TestMethod]
    public async Task HeadlessPlaybackPropagatesWorkerErrorsAndAllowsAnotherRun()
    {
        // An uninitialized driver fails before playback can send any input.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            InvalidOperationException exception = await ExceptionAssert.ThrowsAsync<InvalidOperationException>(
                async () => await VerifyNodePath.StartVerifyThread().WaitAsync(TimeSpan.FromSeconds(10)));

            Assert.AreEqual("UI automation is not initialized.", exception.Message);
            Assert.IsNull(MainWindow.s_mainWin);
        }
    }

    [TestMethod]
    public async Task ConsolePlaybackCleansUpBeforeReturningIncludingCallbackFailure()
    {
        List<RecordedUiTask> savedTasks;
        lock (RecordedUiTask.s_lockRecordedUi)
        {
            savedTasks = RecordedUiTask.s_listRecordedUi;
            RecordedUiTask.s_listRecordedUi = new List<RecordedUiTask>
            {
                new(EnumUiTaskName.LeftClick, string.Empty, false, false, false) { _strPath = string.Empty },
                new(EnumUiTaskName.LeftClick, string.Empty, false, false, false) { _strPath = string.Empty }
            };
        }

        try
        {
            var reports = new List<PlaybackTaskResult>();
            PlaybackResult result = await VerifyNodePath.StartVerifyThread(completed =>
            {
                Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState());
                Assert.IsNotNull(UiAutoLib.Automation);
                Assert.AreEqual(reports.Count, completed.Index);
                Assert.AreEqual(PlaybackTaskStatus.ElementNotFound, completed.Status);
                Assert.IsFalse(completed.InputSent);
                reports.Add(completed);
            }, initializeAutomation: true).WaitAsync(TimeSpan.FromSeconds(10));

            Assert.AreEqual(2, reports.Count);
            CollectionAssert.AreEqual(result.Tasks.ToArray(), reports.ToArray());
            ExceptionAssert.Throws<InvalidOperationException>(() => _ = UiAutoLib.Automation);

            var failure = new InvalidOperationException("Output failed.");
            InvalidOperationException exception = await ExceptionAssert.ThrowsAsync<InvalidOperationException>(
                async () => await VerifyNodePath.StartVerifyThread(_ => throw failure, initializeAutomation: true)
                    .WaitAsync(TimeSpan.FromSeconds(10)));

            Assert.AreSame(failure, exception);
            ExceptionAssert.Throws<InvalidOperationException>(() => _ = UiAutoLib.Automation);
        }
        finally
        {
            lock (RecordedUiTask.s_lockRecordedUi)
            {
                RecordedUiTask.s_listRecordedUi = savedTasks;
            }
        }
    }

    private sealed class PlaybackDriver : IAutomationDriver
    {
        public int FoundOnAttempt { get; init; } = 1;
        public Action? OnStep { get; init; }
        public int LocateAttempts { get; private set; }
        public int MouseActions { get; private set; }
        public int KeyboardInputs { get; private set; }
        public int DragActions { get; private set; }

        public UiLocateResult Locate(string nodePath, UiLocateOptions? options = null)
        {
            if (options is null)
            {
                LocateAttempts++;
                OnStep?.Invoke();
            }
            bool found = nodePath != "missing" && LocateAttempts >= FoundOnAttempt;
            return new UiLocateResult(found, false, found ? new UiRectangle(1, 2, 20, 30) : default,
                string.Empty, Array.Empty<UiElementState>(), 0);
        }

        public void AbortLocate() { }
        public void Flash(UiRectangle bounds, int red, int green, int blue, int durationMilliseconds, int inflate) { }
        public void PerformMouseAction(UiAction action, UiRectangle bounds, int offsetX, int offsetY, int deltaX, int deltaY)
        {
            if (action == UiAction.MouseWheel)
                OnStep?.Invoke();
            MouseActions++;
        }

        public void SendKeyboardInput(string text, bool capsLock, bool numLock, bool scrollLock)
        {
            OnStep?.Invoke();
            KeyboardInputs++;
        }

        public void PerformDrag(UiRectangle bounds, int offsetX, int offsetY, UiDragGesture gesture, CancellationToken cancellationToken = default)
        {
            Thread.Sleep(gesture.DurationMilliseconds);
            DragActions++;
        }
    }
}
