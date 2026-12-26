// The CrystalOS ring as a small native program. It is on the screen at once, even while Windows is busy.
//   without arguments   first program of the freshly copied Windows: shows the ring, then starts the Windows
//                       program that would have started here, waits for it and hands its result on unchanged
//   --ring <seconds> <word> <heading>   only draws; ends after that time or when a user is signed in
//   --capture <file> <word> <heading>   writes one picture, for tests
#include <windows.h>
#include <objidl.h>
#include <gdiplus.h>
#include <shellapi.h>
#include <tlhelp32.h>
#include <algorithm>
#include <cmath>
#include <string>
using namespace Gdiplus;

static std::wstring word = L"Moment", heading = L"Windows wird eingerichtet";
static ULONGLONG started = 0, limit = 1200000;
static const Color kBack(255, 12, 12, 14), kRest(255, 43, 43, 48), kLight(255, 255, 227, 184), kSpark(255, 255, 250, 240);
static const double kPi = 3.14159265358979;
// Measurements for tests only (compiler switch RINGLOG).
static void note(const char* what) {
#ifdef RINGLOG
    SYSTEMTIME t; GetLocalTime(&t); char line[200];
    int n = wsprintfA(line, "%02d:%02d:%02d.%03d begin %u %s limit %u\r\n", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds, GetCurrentProcessId(), what, (unsigned)limit);
    HANDLE f = CreateFileW(L"C:\\CustomSetup\\Logs\\Ring-Begin.log", FILE_APPEND_DATA, 3, nullptr, OPEN_ALWAYS, 0, nullptr);
    if (f != INVALID_HANDLE_VALUE) { DWORD d; WriteFile(f, line, n, &d, nullptr); CloseHandle(f); }
#else
    (void)what;
#endif
}

static Color blend(Color a, Color b, float t) {
    auto mix = [t](int x, int y) { return (BYTE)(x + (y - x) * t); };
    return Color(255, mix(a.GetR(), b.GetR()), mix(a.GetG(), b.GetG()), mix(a.GetB(), b.GetB()));
}
static void dot(Graphics& g, float x, float y, float r, Color c) { SolidBrush b(c); g.FillEllipse(&b, x - r, y - r, r * 2, r * 2); }
static void text(Graphics& g, const std::wstring& s, const wchar_t* face, float size, Color c, RectF area) {
    Font font(face, size, FontStyleRegular, UnitPixel);
    SolidBrush brush(c);
    StringFormat format(StringFormat::GenericTypographic());
    format.SetFormatFlags(StringFormatFlagsNoWrap);
    format.SetAlignment(StringAlignmentCenter); format.SetLineAlignment(StringAlignmentCenter);
    g.DrawString(s.c_str(), -1, &font, area, &format, &brush);
}
// Same picture and same clock as Stage.cs, so that a change between the two programs is not visible.
static void draw(Graphics& g, int width, int height) {
    g.SetSmoothingMode(SmoothingModeAntiAlias); g.SetPixelOffsetMode(PixelOffsetModeHalf); g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    g.Clear(kBack);
    const float zoom = std::max(.6f, std::min(width / 1230.f, height / 690.f));
    g.TranslateTransform((REAL)(int)((width - 960 * zoom) / 2), (REAL)(int)((height - 600 * zoom) / 2)); g.ScaleTransform(zoom, zoom);
    const DWORD now = GetTickCount() & 0x7FFFFFFF;
    const float pulse = .5f + .5f * (float)sin(now % 3600 / 3600.0 * 2 * kPi), turn = now % 4200 / 4200.f, tail = .34f, cx = 480, cy = 236, r = 156;
    const float x = cx + r * (float)sin(turn * 2 * kPi), y = cy - r * (float)cos(turn * 2 * kPi), glow = r * 1.42f;
    {
        GraphicsPath area; area.AddEllipse(x - glow, y - glow, glow * 2, glow * 2);
        PathGradientBrush brush(&area);
        const int count = 17; Color colors[count]; REAL positions[count]; const double end = exp(-4.4);
        for (int i = 0; i < count; i++) {
            double d = 1 - i / (double)(count - 1); positions[i] = i / (REAL)(count - 1);
            colors[i] = Color((BYTE)(255 * (.50f + .10f * pulse) * (exp(-4.4 * d) - end) / (1 - end)), 255, 227, 184);
        }
        brush.SetCenterPoint(PointF(x, y)); brush.SetInterpolationColors(colors, positions, count);
        g.FillPath(&brush, &area);
    }
    dot(g, cx, cy, r, kBack);
    { Pen ring(kRest, 1.5f); g.DrawEllipse(&ring, cx - r, cy - r, r * 2, r * 2); }
    for (int i = 0; i < 60; i++) {
        float power = (float)pow((i + 1) / 60.0, 2.2);
        Pen pen(blend(kRest, kLight, .16f + .84f * power), 1.5f + 3 * power);
        g.DrawArc(&pen, cx - r, cy - r, r * 2, r * 2, (turn - tail + tail * i / 60) * 360 - 90, tail * 360 / 60 + .4f);
    }
    dot(g, x, y, 8 + pulse, kSpark);
    text(g, word, L"Segoe UI Light", word.size() > 8 ? 44.f : 50.f, Color(255, 241, 238, 230), RectF(cx - r, cy - r - 4, r * 2, r * 2));
    text(g, heading, L"Segoe UI Semibold", 22, Color(255, 241, 238, 230), RectF(180, 446, 600, 32));
    text(g, L"Bitte eingeschaltet lassen.", L"Segoe UI", 16, Color(255, 150, 150, 156), RectF(180, 482, 600, 28));
}

static bool signedIn() {
    bool found = false;
    HANDLE list = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (list == INVALID_HANDLE_VALUE) return false;
    PROCESSENTRY32W p = { sizeof(p) };
    for (BOOL ok = Process32FirstW(list, &p); ok && !found; ok = Process32NextW(list, &p))
        found = !lstrcmpiW(p.szExeFile, L"explorer.exe") || !lstrcmpiW(p.szExeFile, L"userinit.exe") || !lstrcmpiW(p.szExeFile, L"DarkCrystalWelcome.exe");
    CloseHandle(list);
    return found;
}

static LRESULT CALLBACK proc(HWND h, UINT m, WPARAM w, LPARAM l) {
    static int frame = 0;
    static bool told = false;
    switch (m) {
    case WM_QUERYENDSESSION: return TRUE;
    case WM_ENDSESSION: note("end session"); return 0;
    case WM_ERASEBKGND: return 1;
    case WM_SETCURSOR: SetCursor(nullptr); return TRUE;
    case WM_TIMER: {
        frame++;
        const ULONGLONG age = GetTickCount64() - started;
        if (frame % 6 == 0 || age < 12000) SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        // Never stays in the way. While a session is being closed, its programs may still be there for a while.
        if (age > limit || (frame % 8 == 0 && age > 20000 && signedIn())) { DestroyWindow(h); return 0; }
        InvalidateRect(h, nullptr, FALSE);
        return 0;
    }
    case WM_PAINT: {
        PAINTSTRUCT ps; HDC screen = BeginPaint(h, &ps);
        RECT r; GetClientRect(h, &r);
        HDC memory = CreateCompatibleDC(screen); HBITMAP bitmap = CreateCompatibleBitmap(screen, r.right, r.bottom);
        HGDIOBJ old = SelectObject(memory, bitmap);
        { Graphics g(memory); draw(g, r.right, r.bottom); }
        BitBlt(screen, 0, 0, r.right, r.bottom, memory, 0, 0, SRCCOPY);
        SelectObject(memory, old); DeleteObject(bitmap); DeleteDC(memory);
        EndPaint(h, &ps);
        if (!told) { note("painted");  told = true; HANDLE e = OpenEventW(EVENT_MODIFY_STATE, FALSE, L"Global\\CrystalStage.ring"); if (e) { SetEvent(e); CloseHandle(e); } }
        return 0;
    }
    case WM_DESTROY: PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(h, m, w, l);
}

static int ring(HINSTANCE instance) {
    started = GetTickCount64();
    SetProcessDPIAware();
    SetProcessShutdownParameters(0x100, SHUTDOWN_NORETRY); // Windows asks this program last
    WNDCLASSW c = {}; c.lpfnWndProc = proc; c.hInstance = instance; c.lpszClassName = L"CrystalRing";
    RegisterClassW(&c);
    HWND h = CreateWindowExW(WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, c.lpszClassName, L"CrystalOS", WS_POPUP,
        0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN), nullptr, nullptr, instance, nullptr);
    if (!h) return 1;
    ShowWindow(h, SW_SHOWNOACTIVATE); UpdateWindow(h);
    SetTimer(h, 1, 50, nullptr);
    MSG msg;
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) DispatchMessageW(&msg);
    return 0;
}

static std::wstring value(const wchar_t* key, const wchar_t* name) {
    wchar_t text[256] = {}; DWORD size = sizeof(text) - sizeof(wchar_t);
    return RegGetValueW(HKEY_LOCAL_MACHINE, key, name, RRF_RT_REG_SZ, nullptr, text, &size) == ERROR_SUCCESS ? text : L"";
}
static int capture(const wchar_t* file) {
    Bitmap b(1600, 900, PixelFormat32bppARGB);
    { Graphics g(&b); draw(g, 1600, 900); }
    const CLSID png = { 0x557cf406, 0x1a04, 0x11d3, { 0x9a, 0x73, 0x00, 0x00, 0xf8, 0x1e, 0xf3, 0x2e } };
    return b.Save(file, &png, nullptr) == Ok ? 0 : 1;
}

static bool start(std::wstring command, HANDLE* process) {
    STARTUPINFOW si = { sizeof(si) }; PROCESS_INFORMATION pi = {};
    if (!CreateProcessW(nullptr, &command[0], nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi)) return false;
    CloseHandle(pi.hThread);
    if (process) *process = pi.hProcess; else CloseHandle(pi.hProcess);
    return true;
}

static DWORD number(const wchar_t* name) {
    DWORD n = 0, size = sizeof(n);
    return RegGetValueW(HKEY_LOCAL_MACHINE, L"SYSTEM\\Setup", name, RRF_RT_REG_DWORD, nullptr, &n, &size) == ERROR_SUCCESS ? n : 0;
}
// Windows sets its own program again for the next start of the setup. Without the ring in front of it
// the small loading circle would stay on the screen there for more than a minute.
static void keepInFront(const std::wstring& own) {
    std::wstring next = value(L"SYSTEM\\Setup", L"CmdLine"), lower = next;
    for (auto& c : lower) c = towlower(c);
    if (!number(L"SetupType") || lower.find(L"windeploy") == std::wstring::npos || lower.find(L"crystal") != std::wstring::npos || own.empty()) return;
    HKEY key = nullptr;
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SYSTEM\\Setup", 0, KEY_SET_VALUE, &key)) return;
    if (!RegSetValueExW(key, L"CrystalCmdLine", 0, REG_SZ, (const BYTE*)next.c_str(), (DWORD)((next.size() + 1) * sizeof(wchar_t))) &&
        !RegSetValueExW(key, L"CmdLine", 0, REG_SZ, (const BYTE*)own.c_str(), (DWORD)((own.size() + 1) * sizeof(wchar_t)))) RegFlushKey(key);
    RegCloseKey(key);
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, LPWSTR, int) {
    int count = 0; LPWSTR* args = CommandLineToArgvW(GetCommandLineW(), &count);
    if (args && count == 5) {
        GdiplusStartupInput input; ULONG_PTR token = 0;
        if (GdiplusStartup(&token, &input, nullptr) != Ok) return 1;
        word = args[3]; heading = args[4];
        if (!lstrcmpW(args[1], L"--capture")) return capture(args[2]);
        if (!lstrcmpW(args[1], L"--ring")) { limit = 1000ULL * wcstoul(args[2], nullptr, 10); return ring(instance); }
        return 2;
    }
    if (count > 1) return 2;
    // Only while Windows is really being set up. Started by hand on a finished PC, this program does nothing.
    if (!number(L"SystemSetupInProgress") && !number(L"OOBEInProgress") && !number(L"SetupType")) return ERROR_INVALID_FUNCTION;
    const std::wstring own = value(L"SYSTEM\\Setup", L"CmdLine");
    // A program of its own, because this one has to end together with the Windows program.
    wchar_t path[MAX_PATH] = {};
    GetModuleFileNameW(nullptr, path, MAX_PATH);
    start(L"\"" + std::wstring(path) + L"\" --ring 1200 \"Moment\" \"Windows wird eingerichtet\"", nullptr);
    // The setup stored the original command next to the one that starts this program.
    wchar_t original[1024] = {}; DWORD size = sizeof(original) - sizeof(wchar_t);
    if (RegGetValueW(HKEY_LOCAL_MACHINE, L"SYSTEM\\Setup", L"CrystalCmdLine", RRF_RT_REG_SZ, nullptr, original, &size) != ERROR_SUCCESS || !original[0]) return ERROR_FILE_NOT_FOUND;
    HANDLE process = nullptr;
    if (!start(original, &process)) return (int)GetLastError();
    WaitForSingleObject(process, INFINITE);
    DWORD code = 0; GetExitCodeProcess(process, &code); CloseHandle(process);
    std::wstring self = own; for (auto& c : self) c = towlower(c);
    if (self.find(L"crystalbegin") != std::wstring::npos) keepInFront(own);
    return (int)code;
}
