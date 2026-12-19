using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UiAutomation.Windows;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class UiAutoLibBoundaryTests
{
    [DllImport("UiAutoLib.dll", CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Unicode)]
    private static extern uint CaptureUiPath(int left, int top, [MarshalAs(UnmanagedType.Bool)] bool leafToRoot,
        StringBuilder path, int count, IntPtr bounds);

    [TestMethod]
    public void TimedDragInteropReportsNativeCoordinateValidationFailure()
    {
        using var automation = new UiAutomation.Windows.WinUiAutomation();
        var gesture = new UiDragGesture
        {
            DurationMilliseconds = 100,
            Points = new[] { new UiDragPoint(1, 1, 50) }
        };

        UiAutomationException error = Assert.ThrowsExactly<UiAutomationException>(() =>
            automation.PerformDrag(new UiRectangle(100, 100, 200, 200), int.MaxValue, 0, gesture));

        Assert.AreEqual(unchecked((int)0x80070057), error.HResult);
    }

    [TestMethod]
    public void PreCanceledTimedDragDoesNotSendInput()
    {
        using var automation = new UiAutomation.Windows.WinUiAutomation();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var gesture = new UiDragGesture
        {
            DurationMilliseconds = 100,
            Points = new[] { new UiDragPoint(1, 1, 50) }
        };

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            automation.PerformDrag(new UiRectangle(100, 100, 200, 200), 0, 0, gesture, cancellation.Token));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CaptureUiPathRejectsNullBounds(bool leafToRoot)
    {
        var path = new StringBuilder(256);

        uint result = CaptureUiPath(0, 0, leafToRoot, path, path.Capacity, IntPtr.Zero);

        Assert.AreEqual(0x80070057u, result);
    }
}
