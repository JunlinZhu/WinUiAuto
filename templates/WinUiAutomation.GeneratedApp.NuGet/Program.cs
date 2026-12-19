using UiAutomation.Windows;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var automation = new WinUiAutomation();
        RunGeneratedAutomation(new WinUiAutomationAdapter(automation));
    }

    internal interface IGeneratedAutomation
    {
        UiLocateResult Locate(string nodePath, UiLocateOptions? options = null);
        void PerformMouseAction(UiAction action, UiRectangle bounds, int offsetX, int offsetY, int deltaX, int deltaY);
        void PerformDrag(UiRectangle bounds, int offsetX, int offsetY, UiDragGesture gesture);
        void SendKeyboardInput(string text, bool capsLock, bool numLock, bool scrollLock);
    }

    private sealed class WinUiAutomationAdapter : IGeneratedAutomation
    {
        private readonly WinUiAutomation automation;

        public WinUiAutomationAdapter(WinUiAutomation automation) => this.automation = automation;

        public UiLocateResult Locate(string nodePath, UiLocateOptions? options = null) => automation.Locate(nodePath, options);
        public void PerformMouseAction(UiAction action, UiRectangle bounds, int offsetX, int offsetY, int deltaX, int deltaY) =>
            automation.PerformMouseAction(action, bounds, offsetX, offsetY, deltaX, deltaY);
        public void PerformDrag(UiRectangle bounds, int offsetX, int offsetY, UiDragGesture gesture) =>
            automation.PerformDrag(bounds, offsetX, offsetY, gesture);
        public void SendKeyboardInput(string text, bool capsLock, bool numLock, bool scrollLock) =>
            automation.SendKeyboardInput(text, capsLock, numLock, scrollLock);
    }

    // <generated-automation>
    // Replace this entire method with the method copied by Studio's C# button.
    internal static void RunGeneratedAutomation(IGeneratedAutomation automation, Action<int>? sleep = null)
    {
        Console.WriteLine("Record UI tasks in Studio, click C#, and replace RunGeneratedAutomation with the copied method.");
    }
    // </generated-automation>
}