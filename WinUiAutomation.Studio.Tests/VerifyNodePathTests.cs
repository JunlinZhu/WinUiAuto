using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Runtime;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
[DoNotParallelize]
public sealed class VerifyNodePathTests
{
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
}