using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class WinAppCodeGeneratorTests
{
    [TestMethod]
    [DataRow("AKAARQGgAUUARAFEAEcARQFHAUUADQEN", "shift+vk=0x45 vk=0x44 vk=0x47 vk=0x45 vk=0x0D", "Edge")]
    [DataRow("AKAAUwGgAVMARQFFAEEBQQBIAUgAQQFBAFcBVwBLAUsAUwFTAA0BDQ==", "shift+vk=0x53 vk=0x45 vk=0x41 vk=0x48 vk=0x41 vk=0x57 vk=0x4B vk=0x53 vk=0x0D", "Seahawks")]
    [DataRow("AKAAQwGgAUMATwFPAFABUABJAUkATAFMAE8BTwBUAVQADQEN", "shift+vk=0x43 vk=0x4F vk=0x50 vk=0x49 vk=0x4C vk=0x4F vk=0x54 vk=0x0D", "Copilot")]
    public void RecordedTypingExportsInKeyDownOrderDespiteOverlappingReleases(string base64, string expectedKeys, string text)
    {
        string keys = WinAppCodeGenerator.DecodeKeys(base64);
        Assert.AreEqual(expectedKeys, keys);
        Assert.AreEqual(text + "[Enter]", WinAppCodeGenerator.DescribeKeys(keys, false, false));
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, base64, false, false, false);
        string script = WinAppCodeGenerator.Generate([task]);
        string precedingKeys = expectedKeys[..^" vk=0x0D".Length];
        StringAssert.Contains(script, $"# Task 1: KeyboardInput '{text}[Enter]'");
        StringAssert.Contains(script, $"winapp ui send-keys '{precedingKeys}' @keyboardTarget --via send-input @systemKeyOptions");
        int keysIndex = script.IndexOf($"winapp ui send-keys '{precedingKeys}'", StringComparison.Ordinal);
        int delayIndex = script.IndexOf("Start-Sleep -Milliseconds $SubmitDelayMs", keysIndex, StringComparison.Ordinal);
        int enterIndex = script.IndexOf("winapp ui send-keys 'enter'", delayIndex, StringComparison.Ordinal);
        Assert.IsTrue(keysIndex < delayIndex && delayIndex < enterIndex);
        Assert.AreEqual(base64, task.Base64Text);
    }

    [TestMethod]
    public void OverlappingKeysCaptureModifiersAtEachKeyDown()
    {
        byte[] events = [0, 0xA0, 0, 0x41, 1, 0xA0, 0, 0x42, 1, 0x41, 1, 0x42];
        Assert.AreEqual("shift+vk=0x41 vk=0x42", WinAppCodeGenerator.DecodeKeys(Convert.ToBase64String(events)));
    }

    [TestMethod]
    public void OverlappingShortcutKeysPreserveTheirModifiersAndKeyDownOrder()
    {
        byte[] events = [0, 0xA2, 0, 0x41, 0, 0x43, 1, 0xA2, 1, 0x43, 1, 0x41];
        Assert.AreEqual("ctrl+vk=0x41 ctrl+vk=0x43", WinAppCodeGenerator.DecodeKeys(Convert.ToBase64String(events)));
    }

    [TestMethod]
    [DataRow("00410141", "vk=0x41")]
    [DataRow("00240124", "vk=0x24")]
    [DataRow("00A20043014301A2", "ctrl+vk=0x43")]
    [DataRow("00A0004101410042014201A0", "shift+vk=0x41 shift+vk=0x42")]
    public void BalancedKeysAndShortcutsKeepTheirExistingTokens(string hex, string expected)
    {
        Assert.AreEqual(expected, WinAppCodeGenerator.DecodeKeys(Convert.ToBase64String(Convert.FromHexString(hex))));
    }

    [TestMethod]
    [DataRow("0141")]
    [DataRow("0041")]
    [DataRow("004100410141")]
    [DataRow("00A001A0")]
    [DataRow("00A000410141")]
    [DataRow("004101420141")]
    [DataRow("0241")]
    [DataRow("00000100")]
    [DataRow("004101")]
    public void InvalidOrUnbalancedInputStillPreventsExport(string hex)
    {
        string base64 = Convert.ToBase64String(Convert.FromHexString(hex));
        Assert.ThrowsExactly<NotSupportedException>(() => WinAppCodeGenerator.DecodeKeys(base64));
        var task = new RecordedUiTask(EnumUiTaskName.KeyboardInput, base64, false, false, false);
        Assert.ThrowsExactly<NotSupportedException>(() => WinAppCodeGenerator.Generate([task]));
    }
}
