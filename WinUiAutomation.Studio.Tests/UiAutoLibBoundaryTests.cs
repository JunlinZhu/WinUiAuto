using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class UiAutoLibBoundaryTests
{
    [DllImport("UiAutoLib.dll", CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Unicode)]
    private static extern uint CaptureUiPath(int left, int top, [MarshalAs(UnmanagedType.Bool)] bool leafToRoot,
        StringBuilder path, int count, IntPtr bounds);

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
