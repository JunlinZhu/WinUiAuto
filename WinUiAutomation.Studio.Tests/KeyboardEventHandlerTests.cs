using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
[DoNotParallelize]
public sealed class KeyboardEventHandlerTests
{
    private RecordedUiTask[] originalTasks = [];

    [TestInitialize]
    public void Initialize()
    {
        Assert.IsNull(MouseEventHandler.s_threadRecorder);
        originalTasks = RecordedUiTask.s_listRecordedUi.ToArray();
        RecordedUiTask.s_listRecordedUi.Clear();
        KeyboardEventHandler.ResetRecordingState();
        ResetRecorderEvents();
    }

    [TestCleanup]
    public void Cleanup()
    {
        MouseEventHandler.UnInit();
        KeyboardEventHandler.ResetRecordingState();
        RecordedUiTask.s_listRecordedUi.Clear();
        RecordedUiTask.s_listRecordedUi.AddRange(originalTasks);
        ResetRecorderEvents();
    }

    [TestMethod]
    public void StopRecordingPublishesBufferedKeyboardInputExactlyOnce()
    {
        RecordLetter(VirtualKeys.A);

        MouseEventHandler.UnInit();
        MouseEventHandler.UnInit();

        RecordedUiTask task = RecordedUiTask.s_listRecordedUi.Single();
        Assert.AreEqual(EnumUiTaskName.KeyboardInput, task.UiTaskName);
        CollectionAssert.AreEqual(new byte[] { 0, 0x41, 1, 0x41 }, Convert.FromBase64String(task.Base64Text));
        Assert.AreEqual(0, KeyboardEventHandler.s_listRecordedKeycode.Count);
    }

    [TestMethod]
    public void KeyboardInputWakesRecorderWithoutMouseMovementAndStopWakesIdleRecorder()
    {
        var recorder = new Thread(typeof(MouseEventHandler)
            .GetMethod("RecorderThread", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<ThreadStart>()) { IsBackground = true };
        MouseEventHandler.s_threadRecorder = recorder;
        recorder.Start();
        RecordLetter(VirtualKeys.A);

        Assert.IsTrue(SpinWait.SpinUntil(() =>
        {
            lock (RecordedUiTask.s_lockRecordedUi)
            {
                return RecordedUiTask.s_listRecordedUi.Count == 1 &&
                    RecordedUiTask.s_listRecordedUi[0].Base64Text == Convert.ToBase64String([0, 0x41, 1, 0x41]);
            }
        }, TimeSpan.FromSeconds(5)), "Keyboard input was not published without mouse movement.");

        MouseEventHandler.UnInit();

        Assert.IsFalse(recorder.IsAlive);
        Assert.IsNull(MouseEventHandler.s_threadRecorder);
        Assert.AreEqual(1, RecordedUiTask.s_listRecordedUi.Count);
        Assert.AreEqual(0, KeyboardEventHandler.s_listRecordedKeycode.Count);
    }

    [TestMethod]
    public void ResetAllowsSameKeyAtTheStartOfTheNextSession()
    {
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, VirtualKeys.A, 0);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, VirtualKeys.A, 0);
        Assert.AreEqual(2, KeyboardEventHandler.s_listRecordedKeycode.Count);
        KeyboardEventHandler.ResetRecordingState();

        RecordLetter(VirtualKeys.A);
        KeyboardEventHandler.PublishKeyboardInput();

        CollectionAssert.AreEqual(new byte[] { 0, 0x41, 1, 0x41 },
            Convert.FromBase64String(RecordedUiTask.s_listRecordedUi.Single().Base64Text));
    }

    [TestMethod]
    public void FirstReturnKeyUpIsNotMistakenForADuplicate()
    {
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyUp, VirtualKeys.VK_RETURN, 0);
        KeyboardEventHandler.PublishKeyboardInput();

        CollectionAssert.AreEqual(new byte[] { 1, 0x0D },
            Convert.FromBase64String(RecordedUiTask.s_listRecordedUi.Single().Base64Text));
    }

    [TestMethod]
    public void ConcurrentPublishersDoNotLoseOrDuplicateBufferedInput()
    {
        RecordLetter(VirtualKeys.A);
        Parallel.For(0, 8, _ => KeyboardEventHandler.PublishKeyboardInput());
        RecordLetter(VirtualKeys.B);
        Parallel.For(0, 8, _ => KeyboardEventHandler.PublishKeyboardInput());

        CollectionAssert.AreEqual(new byte[] { 0, 0x41, 1, 0x41, 0, 0x42, 1, 0x42 },
            Convert.FromBase64String(RecordedUiTask.s_listRecordedUi.Single().Base64Text));
        Assert.AreEqual(0, KeyboardEventHandler.s_listRecordedKeycode.Count);
    }

    [TestMethod]
    public void KeyboardBatchesWithDifferentLockStatesRemainSeparate()
    {
        string first = Convert.ToBase64String([0, 0x41, 1, 0x41]);
        string second = Convert.ToBase64String([0, 0x42, 1, 0x42]);
        KeyboardEventHandler.AddKeyboardInputTask(ref first, false, false, false);
        KeyboardEventHandler.AddKeyboardInputTask(ref second, true, false, false);

        Assert.AreEqual(2, RecordedUiTask.s_listRecordedUi.Count);
        Assert.IsFalse(RecordedUiTask.s_listRecordedUi[0].CapsLock);
        Assert.IsTrue(RecordedUiTask.s_listRecordedUi[1].CapsLock);
        Assert.IsNull(first);
        Assert.IsNull(second);
    }

    private static void RecordLetter(VirtualKeys key)
    {
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyDown, key, 0);
        KeyboardEventHandler.RecordKey(KeyboardEvents.KeyUp, key, 0);
    }

    private static void ResetRecorderEvents()
    {
        foreach (string name in new[] { "s_eventQuitRecording", "s_eventRecordNow", "s_eventKeyboardInput" })
            ((EventWaitHandle)typeof(MouseEventHandler).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Reset();
    }

    [TestMethod]
    public void FromStringTaskNameMapsKnownNamesAndRejectsUnknownNames()
    {
        Assert.AreEqual(EnumUiTaskName.LeftClick, KeyboardEventHandler.FromStringTaskName("LeftClick"));
        Assert.AreEqual(EnumUiTaskName.UnknownUiTask, KeyboardEventHandler.FromStringTaskName("not-a-task"));
        Assert.AreEqual(EnumUiTaskName.UnknownUiTask, KeyboardEventHandler.FromStringTaskName(null));
    }

    [TestMethod]
    public void KeyMapsAndXmlEncodingProduceExpectedValues()
    {
        KeyboardEventHandler.s_Vk2String.Clear();
        KeyboardEventHandler.s_Vk2CharPair.Clear();
        KeyboardEventHandler.InitVk2StringMap();

        Assert.AreEqual("NumberPad0", KeyboardEventHandler.Vk2string(nameof(VirtualKeys.VK_NUMPAD0)));
        Assert.AreEqual("unmapped", KeyboardEventHandler.Vk2string("unmapped"));
        Assert.AreEqual('a', KeyboardEventHandler.Vk2char((int)VirtualKeys.A, false));
        Assert.AreEqual('A', KeyboardEventHandler.Vk2char((int)VirtualKeys.A, true));
        Assert.AreEqual((char)0, KeyboardEventHandler.Vk2char(0xFFFF, false));
        Assert.AreEqual("A&amp;B'' &lt;tag&gt;", KeyboardEventHandler.XmlEncode("A&B' <tag>"));
        Assert.IsNull(KeyboardEventHandler.XmlEncode(null));
    }
}
