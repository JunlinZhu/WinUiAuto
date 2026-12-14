#include <CppUnitTest.h>
#include <atomic>
#include <future>
#include <string>
#include <thread>
#include "BuildPathToUi.h"
#include "FindUiByPath.h"
#include "UiTreeWalkCommon.h"

using namespace Microsoft::VisualStudio::CppUnitTestFramework;

std::atomic_bool g_abortLocateUiByPath{ false };

namespace UiAutoLibTests
{
    class EqualBoundsWindow
    {
    public:
        EqualBoundsWindow()
        {
            std::promise<HWND> ready;
            auto result = ready.get_future();
            thread = std::thread([ready = std::move(ready)]() mutable {
                WNDCLASSW windowClass{};
                windowClass.lpfnWndProc = WindowProc;
                windowClass.hInstance = GetModuleHandleW(nullptr);
                windowClass.lpszClassName = L"UiAutoLibEqualBoundsTest";
                if (!RegisterClassW(&windowClass) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
                    ready.set_value(nullptr);
                    return;
                }
                HWND parent = CreateWindowExW(WS_EX_TOPMOST, windowClass.lpszClassName, L"Equal bounds wrapper",
                    WS_POPUP, 100, 100, 160, 80, nullptr, nullptr, windowClass.hInstance, nullptr);
                HWND child = parent ? CreateWindowExW(0, L"BUTTON", L"Equal bounds target", WS_CHILD | WS_VISIBLE,
                    0, 0, 160, 80, parent, reinterpret_cast<HMENU>(101), windowClass.hInstance, nullptr) : nullptr;
                if (!child) {
                    if (parent) DestroyWindow(parent);
                    ready.set_value(nullptr);
                    return;
                }
                ShowWindow(parent, SW_SHOWNOACTIVATE);
                UpdateWindow(parent);
                ready.set_value(parent);
                MSG message{};
                while (GetMessageW(&message, nullptr, 0, 0) > 0) {
                    TranslateMessage(&message);
                    DispatchMessageW(&message);
                }
            });
            window = result.get();
        }

        ~EqualBoundsWindow()
        {
            UiTreeWalkCommon::ShutdownHighlightOverlay();
            if (window) SendMessageW(window, WM_CLOSE, 0, 0);
            thread.join();
        }

        HWND window = nullptr;

    private:
        static LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
        {
            if (message == WM_DESTROY) {
                PostQuitMessage(0);
                return 0;
            }
            return DefWindowProcW(window, message, wParam, lParam);
        }

        std::thread thread;
    };

    class BuildPathToUiWithoutAutomation : public BuildPathToUi
    {
    public:
        BuildPathToUiWithoutAutomation() noexcept : BuildPathToUi(false) {}
    };

    class FindUiByPathWithoutAutomation : public FindUiByPath
    {
    public:
        FindUiByPathWithoutAutomation() noexcept : FindUiByPath(false) {}
    };

    TEST_CLASS(UiTreeWalkCommonTests)
    {
    public:
        TEST_METHOD(EncodeJsonValueEscapesQuotesSlashesAndControlCharacters)
        {
            const std::wstring input = L"\"\\\b\f\n\r\t" + std::wstring(1, L'\x01');
            const std::wstring expected = L"\\\"\\\\\\b\\f\\n\\r\\t\\u0001";

            Assert::IsTrue(UiTreeWalkCommon::EncodeJsonValue(input) == expected);
        }

        TEST_METHOD(DecodeJsonValueRestoresEscapedCharacters)
        {
            const std::wstring encoded = L"\\\"\\\\\\b\\f\\n\\r\\t\\u0001";
            const std::wstring expected = L"\"\\\b\f\n\r\t" + std::wstring(1, L'\x01');

            Assert::IsTrue(UiTreeWalkCommon::DecodeJsonValue(encoded) == expected);
        }

        TEST_METHOD(JsonValueEncodingRoundTripsControlCharacters)
        {
            const std::wstring input = L"name=\"button\"\npath=C:\\app\\test\t";
            const std::wstring encoded = UiTreeWalkCommon::EncodeJsonValue(input);

            Assert::IsTrue(UiTreeWalkCommon::DecodeJsonValue(encoded) == input);
        }

        TEST_METHOD(ContainerControlTypesAreRecognized)
        {
            Assert::IsTrue(UiTreeWalkCommon::IsContainerControlType(L"Pane"));
            Assert::IsTrue(UiTreeWalkCommon::IsContainerControlType(L"Group"));
            Assert::IsTrue(UiTreeWalkCommon::IsContainerControlType(L"Custom"));
            Assert::IsFalse(UiTreeWalkCommon::IsContainerControlType(L"Window"));
        }

        TEST_METHOD(ControlTypeNamesUseUiAutomationNames)
        {
            Assert::IsTrue(UiTreeWalkCommon::GetControlTypeName(UIA_ButtonControlTypeId) == L"Button");
            Assert::IsTrue(UiTreeWalkCommon::GetControlTypeName(UIA_PaneControlTypeId) == L"Pane");
            Assert::IsTrue(UiTreeWalkCommon::GetControlTypeName(0) == L"Element");
        }
    };

    TEST_CLASS(BuildPathToUiTests)
    {
    public:
        TEST_METHOD(TopDownCaptureIncludesTargetWithSameBoundsAsWrapper)
        {
            EqualBoundsWindow testWindow;
            Assert::IsNotNull(testWindow.window);
            RECT parentRect{}, childRect{};
            Assert::IsTrue(GetWindowRect(testWindow.window, &parentRect) != FALSE);
            Assert::IsTrue(GetWindowRect(GetDlgItem(testWindow.window, 101), &childRect) != FALSE);
            Assert::IsTrue(EqualRect(&parentRect, &childRect) != FALSE);

            BuildPathToUi builder;
            std::wstring path;
            RECT rect{};
            const HRESULT result = builder.PathFromRootToLeaf(
                (childRect.left + childRect.right) / 2, (childRect.top + childRect.bottom) / 2, path, rect);

            Assert::IsTrue(result == S_OK);
            const size_t leafStart = path.rfind(L'{');
            Assert::IsTrue(leafStart != std::wstring::npos);
            const std::wstring leaf = path.substr(leafStart);
            Assert::IsTrue(leaf.find(L"\"controlType\":\"Button\"") != std::wstring::npos);
            Assert::IsTrue(leaf.find(L"\"automationId\":\"101\"") != std::wstring::npos);
            Assert::IsTrue(leaf.find(L"\"name\":\"Equal bounds target\"") != std::wstring::npos);
        }

        TEST_METHOD(PathFromLeafToRootReturnsPointerErrorAndClearsOutputsWithoutAutomation)
        {
            BuildPathToUiWithoutAutomation builder;
            std::wstring path = L"previous path";
            RECT rect{ 1, 2, 3, 4 };

            const HRESULT result = builder.PathFromLeafToRoot(100, 200, path, rect);

            Assert::IsTrue(result == E_POINTER);
            Assert::IsTrue(path.empty());
            Assert::IsTrue(rect.left == 0 && rect.top == 0 && rect.right == 0 && rect.bottom == 0);
        }

        TEST_METHOD(PathFromRootToLeafReturnsPointerErrorAndClearsOutputsWithoutAutomation)
        {
            BuildPathToUiWithoutAutomation builder;
            std::wstring path = L"previous path";
            RECT rect{ 1, 2, 3, 4 };

            const HRESULT result = builder.PathFromRootToLeaf(100, 200, path, rect);

            Assert::IsTrue(result == E_POINTER);
            Assert::IsTrue(path.empty());
            Assert::IsTrue(rect.left == 0 && rect.top == 0 && rect.right == 0 && rect.bottom == 0);
        }

        TEST_METHOD(InvokeElementActionReturnsPointerErrorWithoutAutomation)
        {
            BuildPathToUiWithoutAutomation builder;

            Assert::IsTrue(builder.InvokeElementAction(100, 200) == E_POINTER);
        }
    };

    TEST_CLASS(FindUiByPathTests)
    {
    public:
        TEST_METHOD(FindElementRejectsPathWithoutNodesAndClearsOutputs)
        {
            FindUiByPathWithoutAutomation finder;
            std::wstring elementState = L"previous state";
            RECT rect{ 1, 2, 3, 4 };

            const HRESULT result = finder.FindElement(L"[]", FALSE, rect, elementState);

            Assert::IsTrue(result == E_INVALIDARG);
            Assert::IsTrue(elementState.empty());
            Assert::IsTrue(rect.left == 0 && rect.top == 0 && rect.right == 0 && rect.bottom == 0);
        }

        TEST_METHOD(FindElementReturnsPointerErrorForValidPathWithoutAutomation)
        {
            FindUiByPathWithoutAutomation finder;
            std::wstring elementState = L"previous state";
            RECT rect{ 1, 2, 3, 4 };

            const HRESULT result = finder.FindElement(
                L"[{\"controlType\":\"Button\",\"position\":1}]", FALSE, rect, elementState);

            Assert::IsTrue(result == E_POINTER);
            Assert::IsTrue(elementState.empty());
            Assert::IsTrue(rect.left == 0 && rect.top == 0 && rect.right == 0 && rect.bottom == 0);
        }
    };
}
