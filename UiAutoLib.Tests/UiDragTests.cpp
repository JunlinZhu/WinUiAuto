#include <CppUnitTest.h>
#include <atomic>
#include <future>
#include <thread>
#include "UiPlayer.h"

using namespace Microsoft::VisualStudio::CppUnitTestFramework;
extern std::atomic_bool g_abortLocateUiByPath;

namespace UiAutoLibTests
{
    class DragWindow
    {
    public:
        explicit DragWindow(bool cancelAtEdge = false) : cancelAtEdge(cancelAtEdge)
        {
            GetCursorPos(&originalCursor);
            released = CreateEventW(nullptr, TRUE, FALSE, nullptr);
            std::promise<HWND> ready;
            auto result = ready.get_future();
            thread = std::thread([this, ready = std::move(ready)]() mutable {
                WNDCLASSW windowClass{};
                windowClass.lpfnWndProc = WindowProc;
                windowClass.hInstance = GetModuleHandleW(nullptr);
                windowClass.lpszClassName = L"UiAutoLibTimedDragTest";
                if (!RegisterClassW(&windowClass) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
                    ready.set_value(nullptr);
                    return;
                }
                HWND target = CreateWindowExW(WS_EX_TOPMOST, windowClass.lpszClassName, L"Timed drag test",
                    WS_POPUP, 100, 100, 240, 180, nullptr, nullptr, windowClass.hInstance, this);
                if (!target) {
                    ready.set_value(nullptr);
                    return;
                }
                ShowWindow(target, SW_SHOW);
                SetForegroundWindow(target);
                UpdateWindow(target);
                ready.set_value(target);
                MSG message{};
                while (GetMessageW(&message, nullptr, 0, 0) > 0) {
                    TranslateMessage(&message);
                    DispatchMessageW(&message);
                }
            });
            window = result.get();
        }

        ~DragWindow()
        {
            if (window) SendMessageW(window, WM_CLOSE, 0, 0);
            thread.join();
            CloseHandle(released);
            SetCursorPos(originalCursor.x, originalCursor.y);
            g_abortLocateUiByPath.store(false);
        }

        HWND window = nullptr;
        HANDLE released = nullptr;
        std::atomic<ULONGLONG> pressedAt{ 0 }, edgeAt{ 0 }, releasedAt{ 0 };
        std::atomic<int> scrollTicks{ 0 };

    private:
        static LRESULT CALLBACK WindowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
        {
            if (message == WM_NCCREATE) {
                auto creation = reinterpret_cast<CREATESTRUCTW*>(lParam);
                SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(creation->lpCreateParams));
            }
            auto self = reinterpret_cast<DragWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
            if (self) {
                if (message == WM_LBUTTONDOWN) {
                    self->pressedAt = GetTickCount64();
                    SetCapture(window);
                    return 0;
                }
                if (message == WM_MOUSEMOVE && (wParam & MK_LBUTTON) && HIWORD(lParam) >= 160 && self->edgeAt == 0) {
                    self->edgeAt = GetTickCount64();
                    SetTimer(window, 1, 20, nullptr);
                    if (self->cancelAtEdge) g_abortLocateUiByPath.store(true);
                    return 0;
                }
                if (message == WM_TIMER && self->pressedAt != 0 && self->releasedAt == 0) {
                    ++self->scrollTicks;
                    return 0;
                }
                if (message == WM_LBUTTONUP) {
                    self->releasedAt = GetTickCount64();
                    KillTimer(window, 1);
                    ReleaseCapture();
                    SetEvent(self->released);
                    return 0;
                }
                if (message == WM_DESTROY) {
                    PostQuitMessage(0);
                    return 0;
                }
            }
            return DefWindowProcW(window, message, wParam, lParam);
        }

        bool cancelAtEdge;
        POINT originalCursor{};
        std::thread thread;
    };

    TEST_CLASS(UiDragTests)
    {
    public:
        TEST_METHOD(HoverCirclesLiveCenterForHalfASecondAndReturnsToCenter)
        {
            DragWindow target;
            Assert::IsNotNull(target.window);
            const RECT bounds{ 210, 180, 230, 200 };
            SetCursorPos(220, 190);
            const auto start = GetTickCount64();
            auto hover = std::async(std::launch::async, [bounds] { UiPlayer::MouseHover(bounds); });
            int sides = 0;
            POINT point{};
            while (hover.wait_for(std::chrono::milliseconds(5)) != std::future_status::ready) {
                Assert::IsTrue(GetCursorPos(&point) != FALSE);
                constexpr LONG expectedRadius = 6; // 70% of 9 available pixels, rounded.
                const LONG dx = point.x - 220;
                const LONG dy = point.y - 190;
                Assert::IsTrue(abs(dx) <= expectedRadius && abs(dy) <= expectedRadius);
                if (dx == expectedRadius) sides |= 1;
                if (dy == expectedRadius) sides |= 2;
                if (dx == -expectedRadius) sides |= 4;
                if (dy == -expectedRadius) sides |= 8;
            }
            hover.get();
            const auto elapsed = GetTickCount64() - start;
            Assert::IsTrue(elapsed >= 480 && elapsed < 750);
            Assert::AreEqual(15, sides);
            Assert::IsTrue(GetCursorPos(&point) && point.x == 220 && point.y == 190);
        }

        TEST_METHOD(HoverStaysInsideOnePixelTarget)
        {
            DragWindow target;
            Assert::IsNotNull(target.window);
            SetCursorPos(215, 185);
            auto hover = std::async(std::launch::async, [] { UiPlayer::MouseHover({ 215, 185, 216, 186 }); });
            do {
                POINT point{};
                Assert::IsTrue(GetCursorPos(&point) && point.x == 215 && point.y == 185);
            } while (hover.wait_for(std::chrono::milliseconds(5)) != std::future_status::ready);
            hover.get();
        }

        TEST_METHOD(TimedDragPreservesHeldButtonEdgeScrolling)
        {
            DragWindow target;
            Assert::IsNotNull(target.window);
            g_abortLocateUiByPath.store(false);
            RECT bounds{};
            Assert::IsTrue(GetWindowRect(target.window, &bounds) != FALSE);
            UiDragPoint points[] = { { 10, 30, 80 }, { 10, 145, 160 } };

            const HRESULT hr = UiPlayer::DragTimed(bounds, 20, 20, points, 2, 800);

            Assert::IsTrue(hr == S_OK);
            Assert::IsTrue(WaitForSingleObject(target.released, 1000) == WAIT_OBJECT_0);
            Assert::IsTrue(target.pressedAt != 0 && target.edgeAt != 0);
            const auto held = target.releasedAt.load() - target.pressedAt.load();
            const auto dwell = target.releasedAt.load() - target.edgeAt.load();
            Assert::IsTrue(held >= 780 && held < 5000);
            Assert::IsTrue(dwell >= 600);
            Assert::IsTrue(target.scrollTicks >= 15);
            Assert::IsTrue((GetAsyncKeyState(VK_LBUTTON) & 0x8000) == 0);
        }

        TEST_METHOD(CancelingAnEdgeHoldReleasesTheLeftButtonPromptly)
        {
            DragWindow target(true);
            Assert::IsNotNull(target.window);
            g_abortLocateUiByPath.store(false);
            RECT bounds{};
            Assert::IsTrue(GetWindowRect(target.window, &bounds) != FALSE);
            UiDragPoint point{ 10, 145, 100 };

            const auto started = GetTickCount64();
            const HRESULT hr = UiPlayer::DragTimed(bounds, 20, 20, &point, 1, 2000);

            Assert::IsTrue(hr == E_ABORT);
            Assert::IsTrue(GetTickCount64() - started < 1000);
            Assert::IsTrue(WaitForSingleObject(target.released, 1000) == WAIT_OBJECT_0);
            Assert::IsTrue((GetAsyncKeyState(VK_LBUTTON) & 0x8000) == 0);
        }

        TEST_METHOD(InvalidTimedDragDoesNotPressTheButton)
        {
            RECT bounds{ 100, 100, 340, 280 };
            UiDragPoint points[] = { { 10, 30, 100 }, { 10, 145, 50 } };
            Assert::IsTrue(UiPlayer::DragTimed(bounds, 20, 20, points, 2, 200) == E_INVALIDARG);
            Assert::IsTrue(UiPlayer::DragTimed(bounds, 20, 20, points, 1, 50) == E_INVALIDARG);
            Assert::IsTrue(UiPlayer::DragTimed(bounds, 20, 20, nullptr, 0, 200) == E_INVALIDARG);
            Assert::IsTrue(UiPlayer::DragTimed(bounds, INT_MAX, 20, points, 1, 200) == E_INVALIDARG);
        }
    };
}
