using System.Diagnostics;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UiAutomation.Windows;
using WinUiAutomation.Runtime;

namespace WinUiAutomation.Runtime.Tests;

[TestClass]
public sealed class RuntimeTests
{
    [TestMethod]
    public void TimedWheelReplaysSignedSamplesWithoutSubdivisionOrLookup()
    {
        var driver = new FakeDriver();
        var task = new AutomationTask
        {
            Action = AutomationTaskAction.MouseWheel, DeltaY = -120,
            WheelGesture = new UiWheelGesture { Points = new[] { new UiWheelPoint(-10, 0, -80, 0), new UiWheelPoint(-9, 1, -40, 40) } }
        };
        var playback = new AutomationPlayback(driver);
        playback.Play(new[] { task }, ImmediatePlaybackOptions() with { DryRun = true });
        Assert.AreEqual(0, driver.MouseActions);
        var timer = Stopwatch.StartNew();
        var result = playback.Play(new[] { task }, ImmediatePlaybackOptions());
        Assert.IsTrue(timer.ElapsedMilliseconds >= 35);
        Assert.AreEqual(PlaybackTaskStatus.Succeeded, result.Tasks.Single().Status);
        CollectionAssert.AreEqual(new[] { (default(UiRectangle), -10, 0, 1, -80), (default(UiRectangle), -9, 1, 1, -40) }, driver.WheelInputs);
        ExceptionAssert.Throws<ArgumentException>(() => playback.Play(new[] { task with { DeltaY = 120 } }, ImmediatePlaybackOptions()));
        Assert.AreEqual(2, driver.MouseActions);
    }

    [TestMethod]
    public void InterTaskDelayDefaultsToZeroAndRejectsNegativeValues()
    {
        Assert.AreEqual(TimeSpan.Zero, new PlaybackOptions().InterTaskDelay);
        ExceptionAssert.Throws<ArgumentOutOfRangeException>(() => new AutomationPlayback(new FakeDriver()).Play(
            Array.Empty<AutomationTask>(), ImmediatePlaybackOptions() with { InterTaskDelay = TimeSpan.FromMilliseconds(-1) }));
    }

    [TestMethod]
    public void CancelingDuringInterTaskDelayPreventsTheNextTaskFromSendingInput()
    {
        using var cancellation = new CancellationTokenSource();
        var driver = new FakeDriver();
        var task = new AutomationTask { Action = AutomationTaskAction.MouseWheel };

        PlaybackResult result = new AutomationPlayback(driver).Play(new[] { task, task },
            ImmediatePlaybackOptions() with { InterTaskDelay = TimeSpan.FromSeconds(10) },
            cancellationToken: cancellation.Token, taskCompleted: completed =>
            {
                if (completed.Index == 0)
                    cancellation.CancelAfter(TimeSpan.FromMilliseconds(50));
            });

        Assert.IsTrue(result.WasCanceled);
        CollectionAssert.AreEqual(new[] { PlaybackTaskStatus.Succeeded, PlaybackTaskStatus.Canceled },
            result.Tasks.Select(completed => completed.Status).ToArray());
        Assert.AreEqual(1, driver.MouseActions);
        Assert.IsFalse(result.Tasks[1].InputSent);
    }

    private static UiDragGesture TimedGesture() => new()
    {
        DurationMilliseconds = 2300,
        Points = new[] { new UiDragPoint(10, 80, 100), new UiDragPoint(20, 460, 300) }
    };

    private static AutomationTask TimedTask() => new()
    {
        Action = AutomationTaskAction.Drag, NodePath = "[]", OffsetX = 4, OffsetY = 5,
        DeltaX = 20, DeltaY = 460, DragGesture = TimedGesture()
    };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TimedDragPlaybackPreservesTimelineAndDryRunSkipsInput(bool dryRun)
    {
        AutomationTask task = TimedTask();
        var driver = new FakeDriver();
        PlaybackResult result = new AutomationPlayback(driver).Play(new[] { task }, ImmediatePlaybackOptions() with { DryRun = dryRun });

        Assert.AreEqual(PlaybackTaskStatus.Succeeded, result.Tasks.Single().Status);
        Assert.AreEqual(!dryRun, result.Tasks.Single().InputSent);
        Assert.AreEqual(0, driver.MouseActions);
        Assert.AreEqual(dryRun ? 0 : 1, driver.DragActions);
        if (!dryRun)
        {
            Assert.AreSame(task.DragGesture, driver.LastGesture);
            Assert.AreEqual(new UiRectangle(1, 2, 20, 30), driver.DragBounds);
            Assert.AreEqual((4, 5), driver.DragOffset);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GapAfterTimedDragIsNotConsumedByItsHeldDuration(bool nextIsTimed)
    {
        var afterDrag = new System.Diagnostics.Stopwatch();
        var driver = new FakeDriver
        {
            OnDrag = () =>
            {
                if (!afterDrag.IsRunning)
                {
                    Thread.Sleep(250);
                    afterDrag.Start();
                }
            },
            OnLocate = () =>
            {
                if (afterDrag.IsRunning)
                    Assert.IsTrue(afterDrag.ElapsedMilliseconds >= 130, "The following press must retain its recorded gap.");
            }
        };
        AutomationTask next = TimedTask() with
        {
            DragGesture = nextIsTimed ? TimedGesture() : null,
            DelayBefore = TimeSpan.FromMilliseconds(150)
        };

        PlaybackResult result = new AutomationPlayback(driver).Play(new[] { TimedTask(), next }, ImmediatePlaybackOptions());

        Assert.AreEqual(2, result.Tasks.Count);
        Assert.IsTrue(result.Tasks.All(task => task.Status == PlaybackTaskStatus.Succeeded));
    }

    [TestMethod]
    public void LegacyDragStillUsesExistingMouseAction()
    {
        var driver = new FakeDriver();
        new AutomationPlayback(driver).Play(new[] { TimedTask() with { DragGesture = null } }, ImmediatePlaybackOptions());
        Assert.AreEqual(1, driver.MouseActions);
        Assert.AreEqual(0, driver.DragActions);
    }

    [TestMethod]
    public void CancelingDuringTimedDragReportsCanceledAndStopsSequence()
    {
        using var cancellation = new CancellationTokenSource();
        var driver = new FakeDriver { OnDrag = cancellation.Cancel };
        PlaybackResult result = new AutomationPlayback(driver).Play(new[] { TimedTask(), TimedTask() },
            ImmediatePlaybackOptions(), cancellationToken: cancellation.Token);
        Assert.IsTrue(result.WasCanceled);
        Assert.AreEqual(PlaybackTaskStatus.Canceled, result.Tasks.Single().Status);
        Assert.IsFalse(result.Tasks.Single().InputSent);
        Assert.AreEqual(1, driver.DragActions);
    }

    [TestMethod]
    public void DirectPlaybackValidatesTimedGesturesEvenInDryRun()
    {
        var playback = new AutomationPlayback(new FakeDriver());
        var options = ImmediatePlaybackOptions() with { DryRun = true };
        ExceptionAssert.Throws<ArgumentException>(() => playback.Play(new[] { TimedTask() with { Action = AutomationTaskAction.LeftClick } }, options));
        ExceptionAssert.Throws<ArgumentException>(() => playback.Play(new[] { TimedTask() with { DeltaX = 0 } }, options));
        ExceptionAssert.Throws<ArgumentException>(() => playback.Play(new[] { TimedTask() with
        {
            DragGesture = new UiDragGesture { DurationMilliseconds = 10, Points = new[] { new UiDragPoint(20, 460, 20) } }
        } }, options));
    }

    [TestMethod]
    public void SkillVersionThreeRoundTripsTheCompleteTimedDrag()
    {
        AutomationSkill skill = AutomationSkill.FromSequence(new AutomationSequence { Tasks = new[] { TimedTask() } });
        string json = AutomationSkillJson.Serialize(skill);
        AutomationTask loaded = AutomationSkillJson.Deserialize(json).ToSequence().Tasks.Single();
        Assert.AreEqual(3, skill.SchemaVersion);
        StringAssert.Contains(json, "\"dragGesture\"");
        Assert.AreEqual(2300, loaded.DragGesture!.DurationMilliseconds);
        CollectionAssert.AreEqual(TimedGesture().Points.ToArray(), loaded.DragGesture.Points.ToArray());
        Assert.AreEqual((20, 460), (loaded.DeltaX, loaded.DeltaY));
        ExceptionAssert.Throws<JsonException>(() => AutomationSkillJson.Serialize(skill with { SchemaVersion = 2 }));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void LegacySkillVersionsRemainReadableWithoutTimedGesture(int version)
    {
        AutomationSkill skill = AutomationSkill.FromSequence(new AutomationSequence { Tasks = new[] { TimedTask() with { DragGesture = null } } }) with { SchemaVersion = version };
        string json = AutomationSkillJson.Serialize(skill);
        Assert.IsFalse(json.Contains("dragGesture", StringComparison.Ordinal));
        Assert.IsNull(AutomationSkillJson.Deserialize(json).ToSequence().Tasks.Single().DragGesture);
    }

    [TestMethod]
    public void GestureRejectsMissingEmptyNegativeUnorderedOrLateSamples()
    {
        ExceptionAssert.Throws<ArgumentNullException>(() => new UiDragGesture { Points = null! }.Validate());
        ExceptionAssert.Throws<ArgumentException>(() => new UiDragGesture { Points = Array.Empty<UiDragPoint>() }.Validate());
        ExceptionAssert.Throws<ArgumentOutOfRangeException>(() => (TimedGesture() with { DurationMilliseconds = -1 }).Validate());
        ExceptionAssert.Throws<ArgumentNullException>(() => new UiDragGesture { Points = new UiDragPoint[] { null! } }.Validate());
        foreach (UiDragPoint[] points in new[]
        {
            new[] { new UiDragPoint(0, 0, -1) },
            new[] { new UiDragPoint(0, 0, 100), new UiDragPoint(0, 0, 50) },
            new[] { new UiDragPoint(0, 0, 201) }
        })
            ExceptionAssert.Throws<ArgumentException>(() => new UiDragGesture { DurationMilliseconds = 200, Points = points }.Validate());
    }

    [TestMethod]
    public void PlaybackRetriesLocateAndExecutesOnlyAfterResolution()
    {
        var driver = new FakeDriver(
            NotFound(),
            Found(),
            Found());
        var task = new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "[]" };

        PlaybackResult result = new AutomationPlayback(driver).Play(
            new[] { task },
            new PlaybackOptions
            {
                InitialDelay = TimeSpan.Zero,
                PostActionDelay = TimeSpan.Zero,
                LocateRetry = new RetryPolicy { MaxAttempts = 3, Delay = TimeSpan.Zero },
                Stability = new StabilityPolicy { MaxChecks = 1, Delay = TimeSpan.Zero }
            });

        Assert.AreEqual(PlaybackTaskStatus.Succeeded, result.Tasks[0].Status);
        Assert.AreEqual(3, result.Tasks[0].LocateAttempts);
        Assert.AreEqual(1, driver.MouseActions);
        Assert.IsTrue(result.Tasks[0].InputSent);
    }

    [TestMethod]
    public void LocateRechecksMovingBoundsEvery200MillisecondsUntilStable()
    {
        var moved = Found() with { Bounds = new UiRectangle(5, 6, 24, 34) };
        var times = new List<long>();
        var driver = new FakeDriver(Found(), moved, moved, moved) { OnLocate = () => times.Add(Stopwatch.GetTimestamp()) };
        var options = ImmediatePlaybackOptions() with { LocateRetry = new RetryPolicy { MaxAttempts = 5, Delay = TimeSpan.Zero } };
        var task = new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "target" };

        var result = new AutomationPlayback(driver).Play(new[] { task }, options).Tasks.Single();

        Assert.AreEqual(3, result.LocateAttempts);
        Assert.AreEqual(4, times.Count); // Includes the separate pre-input stability check.
        for (int i = 1; i < result.LocateAttempts; i++)
            Assert.IsTrue(Stopwatch.GetElapsedTime(times[i - 1], times[i]) >= TimeSpan.FromMilliseconds(200));
        Assert.AreEqual(moved.Bounds, result.Bounds);
        Assert.AreEqual(1, driver.MouseActions);
    }

    [TestMethod]
    public void LocateDoesNotCompareBoundsAcrossAMiss()
    {
        var driver = new FakeDriver(Found(), NotFound(), Found(), Found(), Found());
        var options = ImmediatePlaybackOptions() with { LocateRetry = new RetryPolicy { MaxAttempts = 5, Delay = TimeSpan.Zero } };
        var task = new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "target" };

        var result = new AutomationPlayback(driver).Play(new[] { task }, options).Tasks.Single();

        Assert.AreEqual(4, result.LocateAttempts);
        Assert.AreEqual(PlaybackTaskStatus.Succeeded, result.Status);
    }

    [TestMethod]
    public void LocateStopsAtAttemptLimitAndRejectsContinuedMovementBeforeInput()
    {
        var moved = Found() with { Bounds = new UiRectangle(1, 2, 21, 30) };
        var driver = new FakeDriver(Found(), moved, Found());
        var options = ImmediatePlaybackOptions() with { LocateRetry = new RetryPolicy { MaxAttempts = 2, Delay = TimeSpan.Zero } };
        var task = new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "target" };

        var result = new AutomationPlayback(driver).Play(new[] { task }, options).Tasks.Single();

        Assert.AreEqual(2, result.LocateAttempts);
        Assert.AreEqual(PlaybackTaskStatus.ElementNotStable, result.Status);
        Assert.AreEqual(0, driver.MouseActions);
    }

    [TestMethod]
    public void DryRunResolvesTargetWithoutSendingInput()
    {
        var driver = new FakeDriver(Found(), Found());
        PlaybackResult result = new AutomationPlayback(driver).Play(
            new[] { new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "[]" } },
            new PlaybackOptions
            {
                InitialDelay = TimeSpan.Zero,
                PostActionDelay = TimeSpan.Zero,
                DryRun = true,
                Stability = new StabilityPolicy { MaxChecks = 1, Delay = TimeSpan.Zero }
            });

        Assert.AreEqual(PlaybackTaskStatus.Succeeded, result.Tasks[0].Status);
        Assert.IsFalse(result.Tasks[0].InputSent);
        Assert.AreEqual(0, driver.MouseActions);
    }

    [TestMethod]
    public void PlaybackReportsResultsSynchronouslyBeforeTheNextTask()
    {
        var driver = new FakeDriver(Found(), Found());
        var reports = new List<PlaybackTaskResult>();
        driver.OnLocate = () => Assert.AreEqual(2, reports.Count);
        var sequence = new AutomationSequence
        {
            Tasks = new[]
            {
                new AutomationTask { Action = AutomationTaskAction.KeyboardInput },
                new AutomationTask { Action = AutomationTaskAction.MouseWheel },
                new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "[]" }
            }
        };

        PlaybackResult result = new AutomationPlayback(driver).Play(sequence, ImmediatePlaybackOptions(),
            taskCompleted: completed =>
            {
                Assert.AreEqual(reports.Count, completed.Index);
                Assert.AreEqual(PlaybackTaskStatus.Succeeded, completed.Status);
                Assert.AreEqual(completed.Index == 0 ? 0 : completed.Index, driver.MouseActions);
                reports.Add(completed);
            });

        Assert.AreEqual(3, reports.Count);
        CollectionAssert.AreEqual(result.Tasks.ToArray(), reports.ToArray());
    }

    [TestMethod]
    public void PlaybackReportsFailedTasksBeforeContinuing()
    {
        var driver = new FakeDriver(NotFound(), Found(),
            new UiLocateResult(true, false, new UiRectangle(5, 6, 20, 30), "Moved", Array.Empty<UiElementState>(), 0));
        var reports = new List<PlaybackTaskResult>();

        PlaybackResult result = new AutomationPlayback(driver).Play(
            new[]
            {
                new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "[]" },
                new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "[]" },
                new AutomationTask { Action = AutomationTaskAction.KeyboardInput }
            }, ImmediatePlaybackOptions(), taskCompleted: completed =>
            {
                Assert.AreEqual(reports.Count, completed.Index);
                reports.Add(completed);
            });

        CollectionAssert.AreEqual(
            new[] { PlaybackTaskStatus.ElementNotFound, PlaybackTaskStatus.ElementNotStable, PlaybackTaskStatus.Succeeded },
            reports.Select(report => report.Status).ToArray());
        CollectionAssert.AreEqual(result.Tasks.ToArray(), reports.ToArray());
        Assert.AreEqual(0, driver.MouseActions);
    }

    [TestMethod]
    public void CompletionCallbackCanCancelBeforeTheNextTaskSendsInput()
    {
        using var cancellation = new CancellationTokenSource();
        var driver = new FakeDriver();
        var reports = new List<PlaybackTaskResult>();

        PlaybackResult result = new AutomationPlayback(driver).Play(
            new[]
            {
                new AutomationTask { Action = AutomationTaskAction.KeyboardInput },
                new AutomationTask { Action = AutomationTaskAction.MouseWheel }
            }, ImmediatePlaybackOptions(), cancellationToken: cancellation.Token,
            taskCompleted: completed =>
            {
                reports.Add(completed);
                cancellation.Cancel();
            });

        Assert.IsTrue(result.WasCanceled);
        CollectionAssert.AreEqual(
            new[] { PlaybackTaskStatus.Succeeded, PlaybackTaskStatus.Canceled },
            reports.Select(report => report.Status).ToArray());
        CollectionAssert.AreEqual(result.Tasks.ToArray(), reports.ToArray());
        Assert.AreEqual(0, driver.MouseActions);
    }

    [TestMethod]
    public void CompletionCallbackExceptionsStopPlaybackAndPropagate()
    {
        var driver = new FakeDriver();
        var failure = new InvalidOperationException("Output failed.");

        InvalidOperationException exception = ExceptionAssert.Throws<InvalidOperationException>(() =>
            new AutomationPlayback(driver).Play(
                new[]
                {
                    new AutomationTask { Action = AutomationTaskAction.KeyboardInput },
                    new AutomationTask { Action = AutomationTaskAction.MouseWheel }
                }, ImmediatePlaybackOptions(), taskCompleted: _ => throw failure));

        Assert.AreSame(failure, exception);
        Assert.AreEqual(0, driver.MouseActions);
    }

    [TestMethod]
    public void PlaybackDoesNotSendInputWhenCanceledDuringLocate()
    {
        using var cancellation = new CancellationTokenSource();
        var driver = new FakeDriver(Found()) { OnLocate = cancellation.Cancel };
        PlaybackResult result = new AutomationPlayback(driver).Play(
            new[] { new AutomationTask { Action = AutomationTaskAction.LeftClick, NodePath = "[]" } },
            new PlaybackOptions
            {
                InitialDelay = TimeSpan.Zero,
                PostActionDelay = TimeSpan.Zero,
                Stability = new StabilityPolicy { MaxChecks = 1, Delay = TimeSpan.Zero }
            },
            cancellationToken: cancellation.Token);

        Assert.IsTrue(result.WasCanceled);
        Assert.AreEqual(PlaybackTaskStatus.Canceled, result.Tasks[0].Status);
        Assert.AreEqual(0, driver.MouseActions);
    }

    [TestMethod]
    public void SkillJsonRejectsUnknownProperties()
    {
        SkillRunResult result = new AutomationSkillRunner(new FakeDriver()).RunJson("{\"format\":\"win-ui-automation-skill\",\"schemaVersion\":2,\"tasks\":[],\"unexpected\":true}");

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual("JsonException", result.Error?.Type);
    }

    [TestMethod]
    public void CompletionAssertionsAreReported()
    {
        var driver = new FakeDriver(Found(), Found());
        var skill = new AutomationSkill
        {
            Name = "completion",
            Tasks = new[] { new AutomationSkillTask { Action = AutomationTaskAction.KeyboardInput, KeyboardInputBase64 = Convert.ToBase64String(new byte[] { 1 }) } },
            CompletionAssertions = new[]
            {
                new AutomationCompletionAssertion
                {
                    Kind = AutomationCompletionAssertionKind.ElementExists,
                    Target = JsonDocument.Parse("[]").RootElement.Clone(),
                    TimeoutMilliseconds = 1,
                    PollIntervalMilliseconds = 1
                }
            }
        };

        SkillRunResult result = new AutomationSkillRunner(driver).Run(skill, new PlaybackOptions { InitialDelay = TimeSpan.Zero, PostActionDelay = TimeSpan.Zero });

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(CompletionAssertionStatus.Succeeded, result.CompletionAssertions[0].Status);
        Assert.IsTrue(result.AssertionsSucceeded);
    }

    private static PlaybackOptions ImmediatePlaybackOptions() => new()
    {
        InitialDelay = TimeSpan.Zero,
        PostActionDelay = TimeSpan.Zero,
        LocateRetry = new RetryPolicy { MaxAttempts = 1, Delay = TimeSpan.Zero },
        Stability = new StabilityPolicy { MaxChecks = 1, Delay = TimeSpan.Zero }
    };

    private static UiLocateResult Found() => new(true, false, new UiRectangle(1, 2, 20, 30), "Target", new[] { new UiElementState("Target", 0, new Dictionary<string, string> { ["name"] = "Ready", ["value"] = "Ready" }) }, 0);
    private static UiLocateResult NotFound() => new(false, false, default, string.Empty, Array.Empty<UiElementState>(), 0);

    private sealed class FakeDriver : IAutomationDriver
    {
        private readonly Queue<UiLocateResult> locateResults;
        public int MouseActions { get; private set; }
        public int DragActions { get; private set; }
        public UiDragGesture? LastGesture { get; private set; }
        public UiRectangle DragBounds { get; private set; }
        public (int, int) DragOffset { get; private set; }
        public Action? OnDrag { get; set; }
        public Action? OnLocate { get; set; }

        public FakeDriver(params UiLocateResult[] locateResults) => this.locateResults = new(locateResults);
        public UiLocateResult Locate(string nodePath, UiLocateOptions? options = null)
        {
            UiLocateResult result = locateResults.Count > 0 ? locateResults.Dequeue() : Found();
            OnLocate?.Invoke();
            return result;
        }
        public void AbortLocate() { }
        public void Flash(UiRectangle bounds, int red, int green, int blue, int durationMilliseconds, int inflate) { }
        public List<(UiRectangle, int, int, int, int)> WheelInputs { get; } = new();
        public void PerformMouseAction(UiAction action, UiRectangle bounds, int offsetX, int offsetY, int deltaX, int deltaY)
        {
            MouseActions++;
            if (action == UiAction.MouseWheel)
                WheelInputs.Add((bounds, offsetX, offsetY, deltaX, deltaY));
        }
        public void SendKeyboardInput(string text, bool capsLock, bool numLock, bool scrollLock) { }
        public void PerformDrag(UiRectangle bounds, int offsetX, int offsetY, UiDragGesture gesture, CancellationToken cancellationToken = default)
        {
            DragActions++;
            LastGesture = gesture;
            DragBounds = bounds;
            DragOffset = (offsetX, offsetY);
            OnDrag?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
