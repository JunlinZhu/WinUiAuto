#include "pch.h"
#include <string>
#include <vector> // Required for std::vector in SendText
#include "UiPlayer.h"
#include <atomic>
#include <algorithm>
#include <chrono>
#include <cmath>
#include <limits>
#include <thread>

extern std::atomic_bool g_abortLocateUiByPath;

static const std::string base64_chars =
"ABCDEFGHIJKLMNOPQRSTUVWXYZ"
"abcdefghijklmnopqrstuvwxyz"
"0123456789+/";

static inline bool is_base64(unsigned char c) {
    return (isalnum(c) || (c == '+') || (c == '/'));
}

std::string base64_encode(unsigned char const* bytes_to_encode, unsigned int in_len) {
    std::string ret;
    int i = 0, j = 0;
    unsigned char char_array_3[3], char_array_4[4];

    while (in_len--) {
        char_array_3[i++] = *(bytes_to_encode++);
        if (i == 3) {
            char_array_4[0] = (char_array_3[0] & 0xfc) >> 2;
            char_array_4[1] = ((char_array_3[0] & 0x03) << 4) + ((char_array_3[1] & 0xf0) >> 4);
            char_array_4[2] = ((char_array_3[1] & 0x0f) << 2) + ((char_array_3[2] & 0xc0) >> 6);
            char_array_4[3] = char_array_3[2] & 0x3f;

            for (i = 0; (i < 4); i++)
                ret += base64_chars[char_array_4[i]];
            i = 0;
        }
    }

    if (i)
    {
        for (j = i; j < 3; j++)
            char_array_3[j] = '\0';

        char_array_4[0] = (char_array_3[0] & 0xfc) >> 2;
        char_array_4[1] = ((char_array_3[0] & 0x03) << 4) + ((char_array_3[1] & 0xf0) >> 4);
        char_array_4[2] = ((char_array_3[1] & 0x0f) << 2) + ((char_array_3[2] & 0xc0) >> 6);
        char_array_4[3] = char_array_3[2] & 0x3f;

        for (j = 0; (j < i + 1); j++)
            ret += base64_chars[char_array_4[j]];

        while ((i++ < 3))
            ret += '=';
    }

    return ret;
}

std::string base64_decode(std::string const& encoded_string) {
    int in_len = static_cast<int>(encoded_string.size());
    int i = 0, j = 0, in_ = 0;
    unsigned char char_array_4[4], char_array_3[3];
    std::string ret;

    while (in_len-- && (encoded_string[in_] != '=') && is_base64(encoded_string[in_])) {
        char_array_4[i++] = static_cast<unsigned char>(encoded_string[in_]); in_++;
        if (i == 4) {
            for (i = 0; i < 4; i++)
                char_array_4[i] = static_cast<unsigned char>(base64_chars.find(char_array_4[i]));

            char_array_3[0] = (char_array_4[0] << 2) + ((char_array_4[1] & 0x30) >> 4);
            char_array_3[1] = ((char_array_4[1] & 0xf) << 4) + ((char_array_4[2] & 0x3c) >> 2);
            char_array_3[2] = ((char_array_4[2] & 0x3) << 6) + char_array_4[3];

            for (i = 0; (i < 3); i++) ret += char_array_3[i];
            i = 0;
        }
    }

    if (i) {
        for (j = i; j < 4; j++) char_array_4[j] = 0;
        for (j = 0; j < 4; j++) char_array_4[j] = static_cast<unsigned char>(base64_chars.find(char_array_4[j]));

        char_array_3[0] = (char_array_4[0] << 2) + ((char_array_4[1] & 0x30) >> 4);
        char_array_3[1] = ((char_array_4[1] & 0xf) << 4) + ((char_array_4[2] & 0x3c) >> 2);
        char_array_3[2] = ((char_array_4[2] & 0x3) << 6) + char_array_4[3];

        for (j = 0; (j < i - 1); j++) ret += char_array_3[j];
    }

    return ret;
}

static void SendKeycode(short vc, int zeroDownOneUp)
{
    INPUT input = { 0 };
    input.type = INPUT_KEYBOARD;
    input.ki.wVk = LOBYTE(vc);
    input.ki.dwFlags = (zeroDownOneUp != 0) ? KEYEVENTF_KEYUP : 0;
    SendInput(1, &input, sizeof(INPUT));
}

static void SetKeyState(BYTE bVk, BOOL bState)
{
    SHORT keyState = GetKeyState(bVk);
    BOOL IsKeyOn = (keyState & 1) != 0;
    if (bState != IsKeyOn)
    {
        INPUT inputs[2] = {};
        inputs[0].type = INPUT_KEYBOARD;
        inputs[0].ki.wVk = bVk;
        inputs[0].ki.dwFlags = KEYEVENTF_EXTENDEDKEY;

        inputs[1].type = INPUT_KEYBOARD;
        inputs[1].ki.wVk = bVk;
        inputs[1].ki.dwFlags = KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP;

        SendInput(2, inputs, sizeof(INPUT));
    }
}

static void SendMouseInput(DWORD flags, DWORD data = 0)
{
    INPUT input = { 0 };
    input.type = INPUT_MOUSE;
    input.mi.dwFlags = flags;
    input.mi.mouseData = data;
    SendInput(1, &input, sizeof(INPUT));
}

void GetXY(RECT& rect, int offsetLeft, int offsetTop, int* pX, int* pY)
{
    int x = (offsetLeft > 0) ? (rect.left + offsetLeft) : (rect.right + offsetLeft);
    int y = (offsetTop > 0) ? (rect.top + offsetTop) : (rect.bottom + offsetTop);

    *pX = x;
    *pY = y;
}

void UiPlayer::Click(RECT rect, int offsetLeft, int offsetTop)
{
    int x, y;
    GetXY(rect, offsetLeft, offsetTop, &x, &y);

    SetCursorPos(x, y);
    Sleep(25);
    SendMouseInput(MOUSEEVENTF_LEFTDOWN | MOUSEEVENTF_LEFTUP);
    Sleep(25);
}

void UiPlayer::RightClick(RECT rect, int offsetLeft, int offsetTop)
{
    int x, y;
    GetXY(rect, offsetLeft, offsetTop, &x, &y);

    SetCursorPos(x, y);
    Sleep(25);
    SendMouseInput(MOUSEEVENTF_RIGHTDOWN | MOUSEEVENTF_RIGHTUP);
    Sleep(25);
}

void UiPlayer::DoubleClick(RECT rect, int offsetLeft, int offsetTop)
{
    int x, y;
    GetXY(rect, offsetLeft, offsetTop, &x, &y);

    SetCursorPos(x, y);
    Sleep(25);
    SendMouseInput(MOUSEEVENTF_LEFTDOWN | MOUSEEVENTF_LEFTUP);
    Sleep(25);
    SendMouseInput(MOUSEEVENTF_LEFTDOWN | MOUSEEVENTF_LEFTUP);
    Sleep(25);
}

void UiPlayer::MouseHover(RECT rect)
{
    if (IsRectEmpty(&rect)) {
        OutputDebugStringW(L"MouseHover requires a nonempty rectangle.\n");
        return;
    }

    const LONG x = rect.left + (rect.right - rect.left) / 2;
    const LONG y = rect.top + (rect.bottom - rect.top) / 2;
    // RECT excludes the right and bottom edges.
    const LONG available = (std::min)(rect.right - 1 - x, rect.bottom - 1 - y);
    const LONG radius = (std::min)(available, (std::max)(2L, std::lround(0.7 * available)));
    constexpr int steps = 20;
    constexpr double fullTurn = 6.283185307179586;
    const auto start = std::chrono::steady_clock::now();
    for (int i = 0; i < steps; ++i) {
        const double angle = fullTurn * i / steps;
        if (!SetCursorPos(x + std::lround(radius * std::cos(angle)), y + std::lround(radius * std::sin(angle)))) {
            OutputDebugStringW(L"MouseHover could not position the cursor.\n");
            return;
        }
        std::this_thread::sleep_until(start + std::chrono::milliseconds(500 * (i + 1) / steps));
    }
    if (!SetCursorPos(x, y)) OutputDebugStringW(L"MouseHover could not center the cursor.\n");
}

void UiPlayer::Drag(RECT rect, int offsetLeft, int offsetTop, int dragX, int dragY)
{
    const int startX = rect.left + offsetLeft;
    const int startY = rect.top + offsetTop;
    const int endX = startX + dragX;
    const int endY = startY + dragY;

    SetCursorPos(startX, startY);
    SendMouseInput(MOUSEEVENTF_LEFTDOWN);
    Sleep(300);

    const int stepCount = 100;
    for (int i = 1; i < stepCount; i++)
    {
        int x = startX + ((endX - startX) * i) / stepCount;
        int y = startY + ((endY - startY) * i) / stepCount;
        SetCursorPos(x, y);
        SendMouseInput(MOUSEEVENTF_MOVE);
        Sleep(10);
    }

    SetCursorPos(endX, endY);
    SendMouseInput(MOUSEEVENTF_MOVE);
    Sleep(10);
    SendMouseInput(MOUSEEVENTF_LEFTUP);
    Sleep(300);
}

HRESULT UiPlayer::DragTimed(RECT rect, int offsetLeft, int offsetTop,
    const UiDragPoint* points, int count, int durationMilliseconds)
{
    if (!points || count <= 0 || durationMilliseconds < 0) return E_INVALIDARG;
    const auto startX = static_cast<long long>(rect.left) + offsetLeft;
    const auto startY = static_cast<long long>(rect.top) + offsetTop;
    auto ValidCoordinate = [](long long coordinate) {
        return coordinate >= (std::numeric_limits<int>::min)() &&
            coordinate <= (std::numeric_limits<int>::max)();
        };
    if (!ValidCoordinate(startX) || !ValidCoordinate(startY)) return E_INVALIDARG;
    int previousTime = 0;
    for (int i = 0; i < count; ++i) {
        if (points[i].ElapsedMilliseconds < previousTime || points[i].ElapsedMilliseconds > durationMilliseconds ||
            !ValidCoordinate(startX + points[i].DeltaX) || !ValidCoordinate(startY + points[i].DeltaY))
            return E_INVALIDARG;
        previousTime = points[i].ElapsedMilliseconds;
    }
    if (g_abortLocateUiByPath.load(std::memory_order_acquire)) return E_ABORT;
    auto Send = [](DWORD flags) -> HRESULT {
        INPUT input{};
        input.type = INPUT_MOUSE;
        input.mi.dwFlags = flags;
        if (SendInput(1, &input, sizeof(input)) == 1) return S_OK;
        const DWORD error = GetLastError();
        return error ? HRESULT_FROM_WIN32(error) : E_FAIL;
        };
    if (!SetCursorPos(static_cast<int>(startX), static_cast<int>(startY))) {
        const DWORD error = GetLastError();
        return error ? HRESULT_FROM_WIN32(error) : E_FAIL;
    }
    HRESULT hr = Send(MOUSEEVENTF_LEFTDOWN);
    if (FAILED(hr)) return hr;
    const ULONGLONG started = GetTickCount64();
    auto WaitUntil = [started](int milliseconds) -> HRESULT {
        while (true) {
            if (g_abortLocateUiByPath.load(std::memory_order_acquire)) return E_ABORT;
            const ULONGLONG elapsed = GetTickCount64() - started;
            if (elapsed >= static_cast<ULONGLONG>(milliseconds)) return S_OK;
            Sleep(static_cast<DWORD>((std::min)(static_cast<ULONGLONG>(milliseconds) - elapsed, 10ULL)));
        }
        };
    for (int i = 0; i < count && SUCCEEDED(hr); ++i) {
        hr = WaitUntil(points[i].ElapsedMilliseconds);
        if (FAILED(hr)) break;
        if (!SetCursorPos(static_cast<int>(startX + points[i].DeltaX), static_cast<int>(startY + points[i].DeltaY))) {
            const DWORD error = GetLastError();
            hr = error ? HRESULT_FROM_WIN32(error) : E_FAIL;
            break;
        }
        hr = Send(MOUSEEVENTF_MOVE);
    }
    // The gap between the last movement and release preserves edge auto-scrolling.
    if (SUCCEEDED(hr)) hr = WaitUntil(durationMilliseconds);
    const HRESULT release = Send(MOUSEEVENTF_LEFTUP);
    return FAILED(hr) ? hr : release;
}

void UiPlayer::Wheel(RECT rect, int offsetLeft, int offsetTop, int steps, int totalDelta)
{
    int x, y;
    GetXY(rect, offsetLeft, offsetTop, &x, &y);
    POINT cursor{};
    if (!GetCursorPos(&cursor) || cursor.x != x || cursor.y != y)
        SetCursorPos(x, y);

    // Older Studio recordings always requested five steps, even for a single notch.
    // Keep whole notches intact. Timed recordings request one event per sample.
    if (steps == 5)
    {
        int notches = totalDelta / WHEEL_DELTA;
        steps = totalDelta % WHEEL_DELTA == 0 && abs(notches) <= 10 ? abs(notches) : 1;
    }
    if (steps < 1) steps = 1;
    if (steps > 10) steps = 10;

    // Distribute totalDelta across `steps` wheel events without losing the
    // remainder to integer truncation. E.g. totalDelta=350, steps=3 used to
    // send 3 x 116 = 348 (2 units silently lost); this sends 117+117+116=350.
    int baseDelta = totalDelta / steps;
    int remainder = totalDelta % steps; // same sign as totalDelta, |remainder| < steps
    int remainderSteps = (remainder >= 0) ? remainder : -remainder;
    int remainderSign = (remainder >= 0) ? 1 : -1;

    for (int i = 0; i < steps; i++)
    {
        int delta = baseDelta;
        if (i < remainderSteps)
        {
            delta += remainderSign;
        }

        SendMouseInput(MOUSEEVENTF_WHEEL, static_cast<DWORD>(delta));
        // Give the receiver a chance to drain legacy events before Windows combines them.
        if (i + 1 < steps) Sleep(16);
    }
}

void UiPlayer::SendText(BSTR encodedText, BOOL isCapsLockOn, BOOL isNumLockOn, BOOL isScrollLockOn)
{
    SetKeyState(VK_CAPITAL, isCapsLockOn);
    SetKeyState(VK_NUMLOCK, isNumLockOn);
    SetKeyState(VK_SCROLL, isScrollLockOn);

    int charCount = static_cast<int>(wcslen(encodedText));
    int size_needed = WideCharToMultiByte(CP_UTF8, 0, encodedText, charCount, NULL, 0, NULL, NULL);
    std::string encodedStr(size_needed, 0);
    WideCharToMultiByte(CP_UTF8, 0, encodedText, charCount, &encodedStr[0], size_needed, NULL, NULL);

    std::string decodedStr = base64_decode(encodedStr);
    std::vector<char> bytes(decodedStr.begin(), decodedStr.end());

    size_t i = 0;
    while (i < bytes.size() / 2)
    {
        size_t n1 = i * 2;
        size_t n2 = i * 2 + 1;
        SendKeycode(static_cast<short>(bytes[n2]), bytes[n1] == 0 ? 0 : 1);
        i++;
        Sleep(77);
    }

    SetKeyState(VK_SCROLL, isScrollLockOn);
    SetKeyState(VK_NUMLOCK, isNumLockOn);
    SetKeyState(VK_CAPITAL, isCapsLockOn);
}