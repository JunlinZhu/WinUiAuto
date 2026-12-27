using Microsoft.VisualStudio.TestTools.UnitTesting;
using UiAutomation.Windows;

namespace WinUiAutomation.GeneratedApp.Tests;

[TestClass]
public sealed class GeneratedAppTests
{
    [TestMethod]
    public void GeneratedWorkflowWaits250MillisecondsBetweenTasksOnly()
    {
        var events = new List<string>();
        var automation = new FakeAutomation(Enumerable.Repeat(Found(), 6).ToArray())
        {
            BeforeLocate = call => events.Add($"Locate:{call}"),
            BeforeMouseAction = () => events.Add("Mouse"),
            BeforeKeyboardInput = () => events.Add("Keyboard")
        };

        Program.RunGeneratedAutomation_SearchCopilot(automation, milliseconds => events.Add($"Sleep:{milliseconds}"));

        CollectionAssert.AreEqual(new[]
        {
            "Locate:1", "Sleep:200", "Locate:2", "Mouse", "Sleep:250", "Keyboard", "Sleep:250",
            "Locate:3", "Sleep:200", "Locate:4", "Mouse", "Sleep:250", "Locate:5", "Sleep:200", "Locate:6", "Mouse"
        }, events);
    }

    [TestMethod]
    public void GeneratedWorkflowPreservesRetryWaitsAlongsideTaskWaits()
    {
        var automation = new FakeAutomation(NotFound(), Found(), Found(), Found(), Found(), Found(), Found());
        var sleeps = new List<int>();

        Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add);

        Assert.AreEqual(7, automation.LocateCalls);
        Assert.AreEqual(3, automation.MouseActions.Count);
        Assert.AreEqual(1, automation.KeyboardInputs);
        CollectionAssert.AreEqual(new[] { 1000, 200, 250, 250, 200, 250, 200 }, sleeps);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void InterruptedMovementRequiresConsecutiveMatchingBounds(bool throws)
    {
        var moved = Found() with { Bounds = new UiRectangle(5, 6, 24, 34) };
        var results = new List<UiLocateResult> { Found(), moved };
        if (!throws)
            results.Add(NotFound());
        results.AddRange(new[] { moved, moved, Found(), Found(), Found(), Found() });
        var automation = new FakeAutomation(results.ToArray())
        {
            BeforeLocate = call =>
            {
                if (throws && call == 3)
                    throw new UiAutomationException("Locate", unchecked((int)0x80070057));
            }
        };
        var sleeps = new List<int>();

        Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add);

        CollectionAssert.AreEqual(new[] { 200, 200, 1000, 200, 250, 250, 200, 250, 200 }, sleeps);
        Assert.AreEqual(moved.Bounds, automation.MouseBounds[0]);
    }

    [TestMethod]
    public void ContinuousMovementUsesLatestBoundsAtAttemptLimit()
    {
        var moving = Enumerable.Range(1, 8).Select(x => Found() with { Bounds = new UiRectangle(x, 2, 20, 30) }).ToArray();
        var automation = new FakeAutomation(moving.Concat(Enumerable.Repeat(Found(), 4)).ToArray());
        var sleeps = new List<int>();

        Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add);

        Assert.AreEqual(12, automation.LocateCalls);
        Assert.AreEqual(moving[^1].Bounds, automation.MouseBounds[0]);
        CollectionAssert.AreEqual(Enumerable.Repeat(200, 7).Concat(new[] { 250, 250, 200, 250, 200 }).ToArray(), sleeps);
    }

    [TestMethod]
    public void GeneratedWorkflowExecutesAllLocatedSteps()
    {
        var automation = new FakeAutomation(Enumerable.Repeat(Found(), 6).ToArray());

        Program.RunGeneratedAutomation_SearchCopilot(automation, _ => { });

        Assert.AreEqual(6, automation.LocateCalls);
        Assert.AreEqual(3, automation.MouseActions.Count);
        Assert.AreEqual(UiAction.LeftClick, automation.MouseActions[0]);
        Assert.AreEqual(UiAction.RightClick, automation.MouseActions[1]);
        Assert.AreEqual(UiAction.LeftClick, automation.MouseActions[2]);
        Assert.AreEqual(1, automation.KeyboardInputs);
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(0, 2)]
    [DataRow(0, 3)]
    [DataRow(0, 4)]
    [DataRow(0, 5)]
    [DataRow(0, 6)]
    [DataRow(0, 7)]
    [DataRow(1, 1)]
    [DataRow(1, 2)]
    [DataRow(1, 3)]
    [DataRow(1, 4)]
    [DataRow(1, 5)]
    [DataRow(1, 6)]
    [DataRow(1, 7)]
    [DataRow(2, 1)]
    [DataRow(2, 2)]
    [DataRow(2, 3)]
    [DataRow(2, 4)]
    [DataRow(2, 5)]
    [DataRow(2, 6)]
    [DataRow(2, 7)]
    public void GeneratedWorkflowRecoversOnAnyRetryWithoutRepeatingInput(int target, int failures)
    {
        var results = new List<UiLocateResult>();
        for (int index = 0; index < 3; index++)
        {
            if (index == target)
                results.AddRange(Enumerable.Repeat(NotFound(), failures));
            results.Add(Found());
            if (index != target || failures < 7)
                results.Add(Found());
        }
        var events = new List<string>();
        var automation = new FakeAutomation(results.ToArray())
        {
            BeforeLocate = call => events.Add($"Locate:{call}")
        };

        Program.RunGeneratedAutomation_SearchCopilot(automation, milliseconds => events.Add($"Sleep:{milliseconds}"));

        Assert.AreEqual(results.Count, automation.LocateCalls);
        CollectionAssert.AreEqual(new[] { UiAction.LeftClick, UiAction.RightClick, UiAction.LeftClick }, automation.MouseActions);
        Assert.AreEqual(1, automation.KeyboardInputs);
        Assert.AreEqual(failures, events.Count(item => item == "Sleep:1000"));
        Assert.AreEqual(3, events.Count(item => item == "Sleep:250"));
        Assert.AreEqual(1, automation.LocatePaths.Skip(2 * target).Take(failures + 1).Distinct().Count());
        for (int call = 2 * target + 1; call <= 2 * target + failures; call++)
        {
            int eventIndex = events.IndexOf($"Locate:{call}");
            Assert.AreEqual("Sleep:1000", events[eventIndex + 1]);
            Assert.AreEqual($"Locate:{call + 1}", events[eventIndex + 2]);
        }
    }

    [TestMethod]
    public void GeneratedWorkflowDoesNotSuppressLookupExceptions()
    {
        var expected = new InvalidOperationException("Lookup failed.");
        var automation = new FakeAutomation()
        {
            BeforeLocate = _ => throw expected
        };
        var sleeps = new List<int>();

        InvalidOperationException actual = Assert.ThrowsExactly<InvalidOperationException>(() =>
            Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add));

        Assert.AreSame(expected, actual);
        Assert.AreEqual(1, automation.LocateCalls);
        Assert.AreEqual(0, sleeps.Count);
        Assert.AreEqual(0, automation.MouseActions.Count);
        Assert.AreEqual(0, automation.KeyboardInputs);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void GeneratedWorkflowStopsAfterSevenRetriesAtAnyTarget(int target)
    {
        var automation = new FakeAutomation(Enumerable.Repeat(Found(), 2 * target)
            .Concat(Enumerable.Repeat(NotFound(), 8)).ToArray());
        var sleeps = new List<int>();

        Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add);

        Assert.AreEqual(2 * target + 8, automation.LocateCalls);
        int[] priorWaits = target switch { 0 => [], 1 => [200, 250, 250], _ => [200, 250, 250, 200, 250] };
        CollectionAssert.AreEqual(priorWaits
            .Concat(Enumerable.Repeat(1000, 7)).ToArray(), sleeps);
        Assert.AreEqual(target, automation.MouseActions.Count);
        Assert.AreEqual(target == 0 ? 0 : 1, automation.KeyboardInputs);
        Assert.AreEqual(1, automation.LocatePaths.Skip(2 * target).Distinct().Count());
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void GeneratedWorkflowRetriesAutomationLookupExceptions(int failures)
    {
        var expected = new UiAutomationException("Locate", unchecked((int)0x80070057));
        int hits = failures == 7 ? 5 : 6;
        var automation = new FakeAutomation(Enumerable.Repeat(Found(), hits).ToArray())
        {
            BeforeLocate = call =>
            {
                if (call <= failures)
                    throw expected;
            }
        };
        var sleeps = new List<int>();

        Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add);

        Assert.AreEqual(failures + hits, automation.LocateCalls);
        CollectionAssert.AreEqual(Enumerable.Repeat(1000, failures)
            .Concat(failures == 7 ? Array.Empty<int>() : new[] { 200 })
            .Concat(new[] { 250, 250, 200, 250, 200 }).ToArray(), sleeps);
        Assert.AreEqual(3, automation.MouseActions.Count);
        Assert.AreEqual(1, automation.KeyboardInputs);
    }

    [TestMethod]
    public void GeneratedWorkflowPropagatesFinalAutomationLookupException()
    {
        var expected = new UiAutomationException("Locate", unchecked((int)0x80070057));
        var automation = new FakeAutomation()
        {
            BeforeLocate = _ => throw expected
        };
        var sleeps = new List<int>();

        UiAutomationException actual = Assert.ThrowsExactly<UiAutomationException>(() =>
            Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add));

        Assert.AreSame(expected, actual);
        Assert.AreEqual(8, automation.LocateCalls);
        CollectionAssert.AreEqual(Enumerable.Repeat(1000, 7).ToArray(), sleeps);
        Assert.AreEqual(0, automation.MouseActions.Count);
        Assert.AreEqual(0, automation.KeyboardInputs);
    }

    [TestMethod]
    public void GeneratedWorkflowSharesRetryBudgetForMissingElementsAndExceptions()
    {
        var automation = new FakeAutomation(NotFound(), NotFound(), NotFound(), Found(), Found(), Found(), Found(), Found(), Found())
        {
            BeforeLocate = call =>
            {
                if (call <= 7 && call % 2 == 0)
                    throw new UiAutomationException("Locate", unchecked((int)0x80070057));
            }
        };
        var sleeps = new List<int>();

        Program.RunGeneratedAutomation_SearchCopilot(automation, sleeps.Add);

        Assert.AreEqual(12, automation.LocateCalls);
        CollectionAssert.AreEqual(Enumerable.Repeat(1000, 6)
            .Concat(new[] { 200, 250, 250, 200, 250, 200 }).ToArray(), sleeps);
        Assert.AreEqual(3, automation.MouseActions.Count);
        Assert.AreEqual(1, automation.KeyboardInputs);
    }

    private static UiLocateResult Found() => new(
        true,
        false,
        new UiRectangle(1, 2, 20, 30),
        "Target",
        Array.Empty<UiElementState>(),
        0);

    private static UiLocateResult NotFound() => new(
        false,
        false,
        default,
        string.Empty,
        Array.Empty<UiElementState>(),
        0);

    private sealed class FakeAutomation : Program.IGeneratedAutomation
    {
        private readonly Queue<UiLocateResult> locateResults;

        public FakeAutomation(params UiLocateResult[] locateResults) => this.locateResults = new(locateResults);

        public int LocateCalls { get; private set; }
        public List<string> LocatePaths { get; } = new();
        public List<UiAction> MouseActions { get; } = new();
        public List<UiRectangle> MouseBounds { get; } = new();
        public int KeyboardInputs { get; private set; }
        public Action<int>? BeforeLocate { get; init; }
        public Action? BeforeMouseAction { get; init; }
        public Action? BeforeKeyboardInput { get; init; }

        public UiLocateResult Locate(string nodePath, UiLocateOptions? options = null)
        {
            LocateCalls++;
            LocatePaths.Add(nodePath);
            BeforeLocate?.Invoke(LocateCalls);
            return locateResults.Dequeue();
        }

        public void PerformMouseAction(UiAction action, UiRectangle bounds, int offsetX, int offsetY, int deltaX, int deltaY)
        {
            BeforeMouseAction?.Invoke();
            MouseBounds.Add(bounds);
            MouseActions.Add(action);
        }

        public void SendKeyboardInput(string text, bool capsLock, bool numLock, bool scrollLock)
        {
            BeforeKeyboardInput?.Invoke();
            KeyboardInputs++;
        }
        public void PerformDrag(UiRectangle bounds, int offsetX, int offsetY, UiDragGesture gesture) =>
            MouseActions.Add(UiAction.Drag);

    }
}