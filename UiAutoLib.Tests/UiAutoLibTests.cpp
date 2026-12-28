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

        HWND AddSecondButton()
        {
            return reinterpret_cast<HWND>(SendMessageW(window, WM_APP, 0, 0));
        }

    private:
        static LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
        {
            if (message == WM_APP) {
                MoveWindow(GetDlgItem(window, 101), 0, 0, 80, 80, TRUE);
                return reinterpret_cast<LRESULT>(CreateWindowExW(0, L"BUTTON", L"Preferred target",
                    WS_CHILD | WS_VISIBLE, 80, 0, 80, 80, window, reinterpret_cast<HMENU>(102),
                    GetModuleHandleW(nullptr), nullptr));
            }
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
        static std::wstring CaptureParentPath(EqualBoundsWindow& testWindow, RECT& rect)
        {
            Assert::IsNotNull(testWindow.window);
            Assert::IsTrue(GetWindowRect(GetDlgItem(testWindow.window, 101), &rect) != FALSE);
            BuildPathToUi builder;
            std::wstring path;
            Assert::IsTrue(builder.PathFromRootToLeaf(
                (rect.left + rect.right) / 2, (rect.top + rect.bottom) / 2, path, rect) == S_OK);
            Assert::IsTrue(path.substr(path.rfind(L'{')).find(L"\"controlType\":\"Button\"") != std::wstring::npos);
            return path;
        }

        static std::wstring Geometry(const RECT& rect)
        {
            return L",\"x\":" + std::to_wstring(rect.left) + L",\"y\":" + std::to_wstring(rect.top) +
                L",\"w\":" + std::to_wstring(rect.right - rect.left) +
                L",\"h\":" + std::to_wstring(rect.bottom - rect.top);
        }

        static std::wstring AppendMissingLeaf(std::wstring path, const std::wstring& geometry)
        {
            path.insert(path.rfind(L']'),
                L",{\"controlType\":\"Menu\",\"position\":0,\"automationId\":\"contentAreaContextMenu\","
                L"\"className\":\"MozillaDropShadowWindowClass\"" + geometry + L"}");
            return path;
        }

    public:
        TEST_METHOD(OmitFlagsPreferStrictTargetOverRecordedPositionForEveryCombination)
        {
            EqualBoundsWindow testWindow;
            RECT expected{};
            const auto captured = CaptureParentPath(testWindow, expected);
            const HWND target = testWindow.AddSecondButton();
            Assert::IsNotNull(target);
            Assert::IsTrue(GetWindowRect(target, &expected) != FALSE);
            FindUiByPath finder;
            for (int omit = 0; omit <= 7; ++omit) {
                const auto path = captured.substr(0, captured.rfind(L'{')) +
                    L"{\"controlType\":\"Button\",\"position\":1,\"name\":\"Preferred target\","
                    L"\"className\":\"Button\",\"automationId\":\"102\",\"omit\":" + std::to_wstring(omit) + L"}]";
                RECT rect{};
                std::wstring state;
                Assert::IsTrue(finder.FindElement(path, FALSE, rect, state) == S_OK);
                Assert::IsTrue(EqualRect(&expected, &rect) != FALSE);
                Assert::IsTrue(state.find(L"controlType=Button,automationId=102") != std::wstring::npos);
            }
        }

        TEST_METHOD(OmitFlagsRelaxSelectedFieldsCumulativelyInNameClassIdOrder)
        {
            EqualBoundsWindow testWindow;
            RECT expected{};
            const auto captured = CaptureParentPath(testWindow, expected);
            const HWND target = testWindow.AddSecondButton();
            Assert::IsNotNull(target);
            Assert::IsTrue(GetWindowRect(target, &expected) != FALSE);
            const std::wstring leaves[] = {
                L"\"name\":\"Stale\",\"className\":\"Button\",\"automationId\":\"102\",\"omit\":1",
                L"\"name\":\"Stale\",\"className\":\"Stale\",\"automationId\":\"102\",\"omit\":3",
                L"\"name\":\"Stale\",\"className\":\"Stale\",\"automationId\":\"Stale\",\"omit\":7",
                L"\"name\":\"Preferred target\",\"className\":\"Stale\",\"automationId\":\"102\",\"omit\":2",
                L"\"name\":\"Preferred target\",\"className\":\"Button\",\"automationId\":\"Stale\",\"omit\":4",
                // Class-first would select button 101 by name; name-first selects position 2.
                L"\"name\":\"Equal bounds target\",\"className\":\"Stale\",\"omit\":3",
                // Id-first would select button 101 by name; name-first preserves id 102.
                L"\"name\":\"Equal bounds target\",\"className\":\"Button\",\"automationId\":\"102\",\"omit\":5"
            };
            FindUiByPath finder;
            for (const auto& leaf : leaves) {
                const auto path = captured.substr(0, captured.rfind(L'{')) +
                    L"{\"controlType\":\"Button\",\"position\":2," + leaf + L"}]";
                RECT rect{};
                std::wstring state;
                Assert::IsTrue(finder.FindElement(path, FALSE, rect, state) == S_OK);
                Assert::IsTrue(EqualRect(&expected, &rect) != FALSE);
            }
        }

        TEST_METHOD(OmitFlagsNeverRelaxUncheckedFieldsOrLeakIntoNextLookup)
        {
            EqualBoundsWindow testWindow;
            RECT expected{};
            const auto captured = CaptureParentPath(testWindow, expected);
            const auto path = captured.substr(0, captured.rfind(L'{')) +
                L"{\"controlType\":\"Button\",\"position\":1,\"name\":\"Stale\","
                L"\"className\":\"Stale\",\"automationId\":\"101\",\"omit\":1}]";
            FindUiByPath finder;
            RECT rect{ 1, 2, 3, 4 };
            std::wstring state = L"previous";
            Assert::IsTrue(finder.FindElement(path, FALSE, rect, state) == E_FAIL);
            Assert::IsTrue(IsRectEmpty(&rect) != FALSE);
            Assert::IsTrue(state.empty());
            Assert::IsTrue(finder.FindElement(captured, FALSE, rect, state) == S_OK);
            Assert::IsTrue(EqualRect(&expected, &rect) != FALSE);
        }

        TEST_METHOD(InvalidOmitMasksAreRejected)
        {
            FindUiByPathWithoutAutomation finder;
            const std::wstring values[] = { L"-1", L"8", L"1.5", L"invalid", L"2147483648" };
            for (const auto& value : values) {
                RECT rect{ 1, 2, 3, 4 };
                std::wstring state = L"previous";
                Assert::IsTrue(finder.FindElement(L"[{\"controlType\":\"Pane\",\"omit\":" + value + L"}]",
                    FALSE, rect, state) == E_INVALIDARG);
                Assert::IsTrue(IsRectEmpty(&rect) != FALSE);
                Assert::IsTrue(state.empty());
            }
        }

        TEST_METHOD(MissingLeafWithEqualRecordedBoundsReturnsLiveParent)
        {
            EqualBoundsWindow testWindow;
            RECT recordedRect{};
            const auto parentPath = CaptureParentPath(testWindow, recordedRect);
            const auto path = AppendMissingLeaf(parentPath, Geometry(recordedRect));
            Assert::IsTrue(MoveWindow(testWindow.window, 300, 200, 160, 80, TRUE) != FALSE);
            RECT expectedRect{};
            Assert::IsTrue(GetWindowRect(GetDlgItem(testWindow.window, 101), &expectedRect) != FALSE);

            FindUiByPath finder;
            RECT rect{};
            std::wstring state;
            Assert::IsTrue(finder.FindElement(path, FALSE, rect, state) == S_OK);
            Assert::IsTrue(EqualRect(&expectedRect, &rect) != FALSE);
            Assert::IsTrue(state.find(L"Target depth=") != std::wstring::npos);
            Assert::IsTrue(state.find(L"controlType=Button,automationId=101") != std::wstring::npos);
            Assert::IsTrue(state.find(L"contentAreaContextMenu") == std::wstring::npos);
        }

        TEST_METHOD(EqualBoundsParentFallbackWorksWithEveryOmitMask)
        {
            EqualBoundsWindow testWindow;
            RECT expected{};
            const auto parentPath = CaptureParentPath(testWindow, expected);
            FindUiByPath finder;
            for (int omit = 0; omit <= 7; ++omit) {
                const auto path = AppendMissingLeaf(parentPath, Geometry(expected) + L",\"omit\":" + std::to_wstring(omit));
                RECT rect{};
                std::wstring state;
                Assert::IsTrue(finder.FindElement(path, FALSE, rect, state) == S_OK);
                Assert::IsTrue(EqualRect(&expected, &rect) != FALSE);
                Assert::IsTrue(state.find(L"controlType=Button,automationId=101") != std::wstring::npos);
            }
        }

        TEST_METHOD(ExistingLeafWithEqualBoundsStillReturnsLeaf)
        {
            EqualBoundsWindow testWindow;
            RECT expectedRect{};
            const auto path = CaptureParentPath(testWindow, expectedRect);
            FindUiByPath finder;
            RECT rect{};
            std::wstring state;
            Assert::IsTrue(finder.FindElement(path, FALSE, rect, state) == S_OK);
            Assert::IsTrue(EqualRect(&expectedRect, &rect) != FALSE);
            Assert::IsTrue(state.find(L"Target depth=") != std::wstring::npos);
            Assert::IsTrue(state.find(L"controlType=Button,automationId=101") != std::wstring::npos);
        }

        TEST_METHOD(MissingLeafWithUnequalRecordedBoundsFails)
        {
            EqualBoundsWindow testWindow;
            RECT recordedRect{};
            const auto parentPath = CaptureParentPath(testWindow, recordedRect);
            const RECT unequalRects[] = {
                { recordedRect.left + 1, recordedRect.top, recordedRect.right + 1, recordedRect.bottom },
                { recordedRect.left, recordedRect.top + 1, recordedRect.right, recordedRect.bottom + 1 },
                { recordedRect.left, recordedRect.top, recordedRect.right + 1, recordedRect.bottom },
                { recordedRect.left, recordedRect.top, recordedRect.right, recordedRect.bottom + 1 }
            };
            FindUiByPath finder;
            for (const auto& unequalRect : unequalRects) {
                RECT rect{ 1, 2, 3, 4 };
                std::wstring state = L"previous state";
                Assert::IsTrue(finder.FindElement(AppendMissingLeaf(parentPath, Geometry(unequalRect)),
                    FALSE, rect, state) == E_FAIL);
                Assert::IsTrue(IsRectEmpty(&rect) != FALSE);
                Assert::IsTrue(state.empty());
            }
        }

        TEST_METHOD(MissingLeafWithoutCompleteValidGeometryFails)
        {
            EqualBoundsWindow testWindow;
            RECT recordedRect{};
            const auto parentPath = CaptureParentPath(testWindow, recordedRect);
            const auto geometry = Geometry(recordedRect);
            const std::wstring invalidGeometry[] = {
                L"", geometry.substr(0, geometry.rfind(L",\"h\":")),
                L",\"x\":\"invalid\",\"y\":100,\"w\":160,\"h\":80",
                L",\"x\":100,\"y\":100,\"w\":2147483648,\"h\":80"
            };
            FindUiByPath finder;
            for (const auto& value : invalidGeometry) {
                RECT rect{};
                std::wstring state;
                Assert::IsTrue(finder.FindElement(AppendMissingLeaf(parentPath, value), FALSE, rect, state) == E_FAIL);
            }
        }

        TEST_METHOD(MissingIntermediateNodeDoesNotReturnEqualBoundsAncestor)
        {
            EqualBoundsWindow testWindow;
            RECT recordedRect{};
            const auto parentPath = CaptureParentPath(testWindow, recordedRect);
            const auto path = AppendMissingLeaf(AppendMissingLeaf(parentPath, Geometry(recordedRect)), Geometry(recordedRect));
            FindUiByPath finder;
            RECT rect{};
            std::wstring state;
            Assert::IsTrue(finder.FindElement(path, FALSE, rect, state) == E_FAIL);
        }

        TEST_METHOD(MissingLeafWithMissingOrEmptyParentGeometryFails)
        {
            EqualBoundsWindow testWindow;
            RECT recordedRect{};
            const auto parentPath = CaptureParentPath(testWindow, recordedRect);
            const auto geometryStart = parentPath.rfind(L",\"x\":");
            const auto geometryEnd = parentPath.find(L",\"lx\":", geometryStart);
            Assert::IsTrue(geometryStart != std::wstring::npos && geometryEnd != std::wstring::npos);
            auto missingGeometryPath = parentPath;
            missingGeometryPath.erase(geometryStart, geometryEnd - geometryStart);
            auto emptyGeometryPath = parentPath;
            const RECT emptyRect{};
            emptyGeometryPath.replace(geometryStart, geometryEnd - geometryStart, Geometry(emptyRect));

            FindUiByPath finder;
            RECT rect{};
            std::wstring state;
            Assert::IsTrue(finder.FindElement(AppendMissingLeaf(missingGeometryPath, Geometry(recordedRect)),
                FALSE, rect, state) == E_FAIL);
            Assert::IsTrue(finder.FindElement(AppendMissingLeaf(emptyGeometryPath, Geometry(emptyRect)),
                FALSE, rect, state) == E_FAIL);
        }

        TEST_METHOD(CancelledLookupDoesNotUseEqualBoundsParent)
        {
            EqualBoundsWindow testWindow;
            RECT recordedRect{};
            const auto parentPath = CaptureParentPath(testWindow, recordedRect);
            const auto path = AppendMissingLeaf(parentPath, Geometry(recordedRect));
            FindUiByPath finder;
            RECT rect{ 1, 2, 3, 4 };
            std::wstring state = L"previous state";
            g_abortLocateUiByPath.store(true);
            const auto result = finder.FindElement(path, FALSE, rect, state);
            g_abortLocateUiByPath.store(false);
            Assert::IsTrue(result == E_ABORT);
            Assert::IsTrue(IsRectEmpty(&rect) != FALSE);
            Assert::IsTrue(state.empty());
        }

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
