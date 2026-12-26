#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif

#include <windows.h>
#include <winioctl.h>
#include <gdiplus.h>
#include <commctrl.h>
#include <string>
#include <vector>
#include <fstream>
#include <sstream>
#include <cmath>
#include <algorithm>
#include <memory>
#include "SetupProgress.h"

using namespace Gdiplus;

#pragma comment(lib, "gdiplus.lib")
#pragma comment(lib, "gdi32.lib")
#pragma comment(lib, "user32.lib")
#pragma comment(lib, "kernel32.lib")
#pragma comment(lib, "ole32.lib")

struct Target {
    DWORD disk;
    DWORD part;
    LONGLONG bytes;
    LONGLONG offset;
    std::wstring model;
    std::wstring busType;
    std::wstring title;
    std::wstring subtitle;
    DWORD style;
    GUID guid;
    DWORD signature;
    bool isPartition;
};

// Global State
HWND win = nullptr;
HWND nameEdit = nullptr, passEdit = nullptr, repeatEdit = nullptr, pcEdit = nullptr;
HWND btnInstall = nullptr;
HWND btnRefresh = nullptr;
HWND btnAdvanced = nullptr;
HWND btnRepair = nullptr;
HWND returnWin = nullptr;
HINSTANCE appInstance = nullptr;

bool preview = false;
bool ready = false;
bool running = false;
bool finished = false;
bool success = false;
bool review = false;
int naming = 0; // questions between disk selection and confirmation: 1 user name, 2 password, 3 PC name, 4 programs, 5 saving own files
std::wstring setupProblem; // text of Windows Setup that needs an answer; empty while everything is fine
int problemSamples = 0;
ULONGLONG progressChanged = 0;
bool restarting = false;
ULONGLONG restartAt = 0; // automatic restart after success; 0 = no countdown

std::wstring media;
std::wstring userName, userPassword, pcName;
std::wstring statusText = L"Laufwerke werden erkannt …";
std::wstring detailText = L"Wähle das Ziellaufwerk für Windows 11.";
HANDLE childProcess = nullptr;
bool childExitPending = false;
DWORD childExitCode = STILL_ACTIVE;
ULONGLONG childExitAt = 0;
bool setupWindowSeen = false;
int missingSetupSamples = 0;
DWORD ticks = 0;
DWORD installDisk = MAXDWORD; // disk Windows is being installed to
int selectedTarget = -1;
int hoveredTarget = -1;
int scrollOffset = 0;
int reportedPercent = -1;
int reportedPhase = -1;
std::wstring reportedStepText;
ULONGLONG progressUpdated = 0;


std::vector<Target> targets;
ULONG_PTR gdiplusToken = 0;

void positionControls();
void showWindowsDetails();
void restoreCrystalSetup();

// Background shared by the window and its buttons.
const Color cBgBottom(255, 12, 12, 14);

std::wstring num(long long n) { return std::to_wstring(n); }
bool stoppedByProblem() { return running && !finished && !setupProblem.empty(); }

// Programs that are installed after the first start. Switched off ones go into State\Skip.txt, which Install-All.ps1 reads.
struct AppChoice { std::wstring name; bool on; };
std::vector<AppChoice> appChoices;
int appFocus = 0, hoveredRow = -1;

// Saving own files before a disk is erased. The worker owns its job, so going back never waits for it.
struct BackupTarget { std::wstring root, title, detail; ULONGLONG space = 0; bool fits = false; };
struct BackupJob {
    DWORD disk = MAXDWORD;
    std::atomic<int> state{1}; // 1 counting, 2 choose, 3 copying, 4 finished, 5 stopped with an error
    std::atomic<bool> cancel{false};
    std::atomic<ULONGLONG> files{0}, bytes{0}, copiedFiles{0}, copiedBytes{0}, failed{0};
    std::atomic<bool> locked{false};
    std::vector<std::pair<std::wstring, std::wstring>> sources; // folder, name below the backup folder
    std::vector<BackupTarget> places;
    std::wstring folder, error;
    std::string missed; // UTF-8 list of files that could not be saved
};
std::shared_ptr<BackupJob> backup;
int backupChoice = -1; // index of the place; number of places = continue without saving

// Shared layout: painting, hit testing, scrolling and buttons use the same numbers.
const int kItemHeight = 72, kItemGap = 12, kItemPitch = kItemHeight + kItemGap, kListPad = 4;
const int kPartitionIndent = 28;

int columnWidth(int w) { return std::max(320, std::min(960, w - 144)); }
int columnLeft(int w) { return (w - columnWidth(w)) / 2; }
int listContentHeight(int count) { return std::max(1, count) * kItemPitch - kItemGap + 2 * kListPad; }
int listBottom(int h) { return h - (review ? 204 : 108); }
int listTop(int h, int count) {
    // Short lists sit a little lower, so a single disk does not stick to the top edge.
    int spare = h - 172 - 190 - listContentHeight(count);
    return 190 + std::max(0, std::min(90, spare / 3));
}
int listViewportHeight() {
    RECT r = {}; GetClientRect(win, &r);
    return std::max(1, listBottom(r.bottom) - listTop(r.bottom, (int)targets.size()));
}
int listScrollMaximum(int count, int height) {
    return std::max(0, listContentHeight(count) - height);
}
void scrollList(int requested) {
    int height = listViewportHeight();
    scrollOffset = std::max(0, std::min(requested, listScrollMaximum((int)targets.size(), height)));
    SCROLLINFO si = {sizeof(si), SIF_RANGE | SIF_PAGE | SIF_POS};
    si.nMin = 0; si.nMax = listContentHeight((int)targets.size()) - 1;
    si.nPage = height; si.nPos = scrollOffset;
    SetScrollInfo(win, SB_VERT, &si, TRUE);
    InvalidateRect(win, nullptr, FALSE);
}
void showSelectedTarget() {
    if (selectedTarget < 0) { scrollList(scrollOffset); return; }
    int top = selectedTarget * kItemPitch;
    int bottom = top + kItemHeight + 2 * kListPad;
    if (top < scrollOffset) scrollList(top);
    else if (bottom > scrollOffset + listViewportHeight()) scrollList(bottom - listViewportHeight());
    else scrollList(scrollOffset);
}
std::wstring trimmed(const std::wstring& s) {
    size_t a = s.find_first_not_of(L' '), b = s.find_last_not_of(L' ');
    return a == std::wstring::npos ? L"" : s.substr(a, b - a + 1);
}
// Empty result: the name is fine. Windows would otherwise fail much later, after the disk was erased.
std::wstring nameProblem(const std::wstring& name) {
    if (name.empty()) return L"Bitte einen Namen eingeben.";
    if (name.size() > 20) return L"Höchstens 20 Zeichen.";
    for (wchar_t c : name) {
        if (c < 32 || c == 127 || (c >= 0xD800 && c <= 0xDFFF)) return L"Dieses Zeichen geht in einem Benutzernamen nicht.";
        if (wcschr(L"\"/\\[]:;|=,+*?<>@%&^!", c)) return std::wstring(L"Dieses Zeichen geht nicht: ") + c;
    }
    if (name.back() == L'.') return L"Der Name darf nicht mit einem Punkt enden.";
    const wchar_t* reserved[] = {L"Administrator", L"Administratoren", L"Administrators", L"Gast", L"Gäste", L"Guest", L"Guests",
        L"Benutzer", L"Users", L"Hauptbenutzer", L"Jeder", L"Everyone", L"System", L"Netzwerkdienst", L"Lokaler Dienst",
        L"Network Service", L"Local Service", L"DefaultAccount", L"WDAGUtilityAccount", L"defaultuser0", L"Default", L"Default User",
        L"All Users", L"Public", L"None", L"Kein", L"CON", L"PRN", L"AUX", L"NUL"};
    for (auto word : reserved) if (_wcsicmp(name.c_str(), word) == 0) return L"Diesen Namen benutzt Windows selbst.";
    if (name.size() == 4 && (_wcsnicmp(name.c_str(), L"COM", 3) == 0 || _wcsnicmp(name.c_str(), L"LPT", 3) == 0) && iswdigit(name[3]))
        return L"Diesen Namen benutzt Windows selbst.";
    return L"";
}
// The password is optional; both fields empty means automatic sign-in.
std::wstring passwordProblem(const std::wstring& password, const std::wstring& repeated) {
    if (password.empty() && repeated.empty()) return L"";
    for (wchar_t c : password) if (c < 32 || c == 127) return L"Dieses Zeichen geht in einem Passwort nicht.";
    if (password.empty()) return L"Bitte das Passwort auch oben eingeben.";
    if (password.front() == L' ' || password.back() == L' ') return L"Das Passwort darf nicht mit einem Leerzeichen anfangen oder enden.";
    if (repeated.empty()) return L"Bitte das Passwort wiederholen.";
    if (password != repeated) return L"Die beiden Passwörter sind verschieden.";
    return L"";
}
// Empty is fine as well: Windows then picks a name itself.
std::wstring pcProblem(const std::wstring& name, const std::wstring& user) {
    if (name.empty()) return L"";
    if (name.size() > 15) return L"Höchstens 15 Zeichen.";
    bool letter = false;
    for (wchar_t c : name) {
        bool alpha = (c >= L'a' && c <= L'z') || (c >= L'A' && c <= L'Z');
        if (!alpha && !(c >= L'0' && c <= L'9') && c != L'-') return L"Nur Buchstaben von A bis Z, Ziffern und Bindestrich, ohne Leerzeichen.";
        letter = letter || alpha;
    }
    if (name.front() == L'-' || name.back() == L'-') return L"Der Bindestrich darf nicht am Anfang oder Ende stehen.";
    if (!letter) return L"Der Name braucht mindestens einen Buchstaben.";
    if (_wcsicmp(name.c_str(), user.c_str()) == 0) return L"Der PC muss anders heißen als der Benutzer.";
    return L"";
}
std::wstring typed(HWND edit, const std::wstring& stored, bool trim = true) {
    if (!win) return stored; // headless capture
    wchar_t text[128] = {}; GetWindowTextW(edit, text, 128);
    return trim ? trimmed(text) : std::wstring(text);
}
std::wstring typedName() { return typed(nameEdit, userName); }
std::wstring pageProblem() {
    if (naming == 1) return nameProblem(typedName());
    if (naming == 2) return passwordProblem(typed(passEdit, userPassword, false), typed(repeatEdit, userPassword, false));
    if (naming == 3) return pcProblem(typed(pcEdit, pcName), userName);
    if (naming == 5) {
        const int state = backup ? backup->state.load() : 0;
        if (state == 4) return L"";
        if (state != 2 || backupChoice < 0 || backupChoice > (int)backup->places.size()) return L"Bitte auswählen.";
        if (backupChoice < (int)backup->places.size() && !backup->places[backupChoice].fits) return L"Dort ist zu wenig Platz.";
    }
    return L"";
}
bool wholeDiskChosen() { return selectedTarget >= 0 && selectedTarget < (int)targets.size() && !targets[selectedTarget].isPartition; }
// Something to save, already saved, or not readable: the page about own files belongs to this disk.
bool backupPageNeeded() {
    return wholeDiskChosen() && backup && backup->disk == targets[selectedTarget].disk && (backup->state != 2 || backup->files > 0 || backup->locked);
}
int lastPage() { return backupPageNeeded() ? 5 : 4; }
// Rows of the two list pages. Programs: two columns and one more cell for all of them. Own files: places, "without", "search again".
int choiceTop(int h) { return std::max(190, std::min(250, h * 27 / 100)); }
int rowCount() {
    if (naming == 4) return (int)appChoices.size() + 1;
    if (naming == 5 && backup && backup->state == 2) return (int)backup->places.size() + 2;
    return 0;
}
RECT rowRect(int index, int w, int h) {
    int left = columnLeft(w), wide = columnWidth(w), top = choiceTop(h);
    if (naming == 4) {
        int rows = (rowCount() + 1) / 2, pitch = std::max(34, std::min(48, (h - 180 - top) / std::max(1, rows)));
        int x = left + index / rows * (wide / 2), y = top + index % rows * pitch;
        return RECT{x, y, x + wide / 2 - 16, y + pitch};
    }
    int pitch = std::max(48, std::min(66, (h - 180 - top - 40) / std::max(1, rowCount())));
    return RECT{left, top + 40 + index * pitch, left + wide, top + 40 + (index + 1) * pitch};
}
int rowAt(int mx, int my) {
    if (naming < 4 || running) return -1;
    RECT r = {}; GetClientRect(win, &r);
    for (int i = 0; i < rowCount(); i++) { RECT row = rowRect(i, r.right, r.bottom); POINT p = {mx, my}; if (PtInRect(&row, p)) return i; }
    return -1;
}
RECT nameRect(int w, int h, int row = 0) {
    int left = columnLeft(w), y = h * 2 / 5 + row * 100;
    return RECT{left, y, left + std::min(560, columnWidth(w)), y + 50};
}
void beginBackupPage();
void setNaming(int page) {
    naming = selectedTarget >= 0 && selectedTarget < (int)targets.size() ? page : 0;
    review = false;
    SetWindowTextW(btnInstall, naming ? L"Weiter" : L"Installieren");
    EnableWindow(btnInstall, naming ? pageProblem().empty() : selectedTarget >= 0);
    if (naming) ShowScrollBar(win, SB_VERT, FALSE); else showSelectedTarget();
    positionControls();
    HWND field = naming == 1 ? nameEdit : (naming == 2 ? passEdit : (naming == 3 ? pcEdit : win));
    SetFocus(field); hoveredRow = -1; appFocus = 0;
    if (field != win) SendMessageW(field, EM_SETSEL, 0, -1);
    if (naming == 5) beginBackupPage();
    InvalidateRect(win, nullptr, FALSE);
}
void setReview(bool on) {
    naming = 0;
    review = on && selectedTarget >= 0 && selectedTarget < (int)targets.size();
    SetWindowTextW(btnInstall, !review ? L"Installieren" :
                   (targets[selectedTarget].isPartition ? L"Jetzt installieren" : L"Löschen und installieren"));
    EnableWindow(btnInstall, selectedTarget >= 0);
    showSelectedTarget();
    positionControls();
}
int targetAt(int mx, int my) {
    RECT r = {}; GetClientRect(win, &r);
    int top = listTop(r.bottom, (int)targets.size());
    if (my < top || my >= listBottom(r.bottom)) return -1;
    int left = columnLeft(r.right), right = left + columnWidth(r.right);
    for (size_t i = 0; i < targets.size(); i++) {
        int y = top + kListPad + (int)i * kItemPitch - scrollOffset;
        int x = left + (targets[i].isPartition ? kPartitionIndent : 0);
        if (mx >= x && mx < right && my >= y && my < y + kItemHeight) return (int)i;
    }
    return -1;
}
void selectTarget(int index) {
    if (targets.empty() || running) return;
    selectedTarget = std::max(0, std::min(index, (int)targets.size()-1));
    setReview(false);
}

std::wstring formatSize(LONGLONG bytes) {
    double gb = (double)bytes / (1024.0 * 1024.0 * 1024.0);
    if (gb >= 999.5) {
        double tb = gb / 1024.0;
        wchar_t b[32];
        swprintf_s(b, 32, L"%.1f TB", tb);
        return b;
    }
    wchar_t b[32];
    swprintf_s(b, 32, L"%.0f GB", gb);
    return b;
}

bool exists(const std::wstring& p) {
    return GetFileAttributesW(p.c_str()) != INVALID_FILE_ATTRIBUTES;
}

std::string readStr(const std::wstring& p) {
    std::ifstream f(p.c_str(), std::ios::binary);
    return std::string((std::istreambuf_iterator<char>(f)), {});
}

bool writeStr(const std::wstring& p, const std::string& s) {
    std::ofstream f(p.c_str(), std::ios::binary);
    f << s;
    return f.good();
}

std::string toUtf8(const std::wstring& text) {
    int size = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), nullptr, 0, nullptr, nullptr);
    std::string raw(size, 0);
    WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), raw.data(), size, nullptr, nullptr);
    return raw;
}
std::wstring fromUtf8(const std::string& text) {
    int size = MultiByteToWideChar(CP_UTF8, 0, text.c_str(), (int)text.size(), nullptr, 0);
    std::wstring wide(size, 0);
    MultiByteToWideChar(CP_UTF8, 0, text.c_str(), (int)text.size(), wide.data(), size);
    return wide;
}
// The list on the medium is written by us: every program has exactly one "Name":"…" without escapes.
std::vector<AppChoice> parseApps(const std::string& json) {
    std::vector<AppChoice> list; const std::string mark = "\"Name\":\"";
    for (size_t at = 0; (at = json.find(mark, at)) != std::string::npos;) {
        at += mark.size(); size_t end = json.find('"', at);
        if (end == std::string::npos) break;
        list.push_back({fromUtf8(json.substr(at, end - at)), true}); at = end;
    }
    return list;
}
std::string skipList() {
    std::string text;
    for (auto& app : appChoices) if (!app.on) text += toUtf8(app.name) + "\r\n";
    return text;
}

bool isWinPE() {
    HKEY k;
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Control\\MiniNT", 0, KEY_READ, &k) != ERROR_SUCCESS)
        return false;
    RegCloseKey(k);
    return true;
}

HANDLE launchProcess(const std::wstring& exe, const std::wstring& args, bool hidden = false) {
    std::wstring cmd = L"\"" + exe + L"\" " + args;
    STARTUPINFOW si = { sizeof(si) };
    PROCESS_INFORMATION pi = {};
    if (hidden) {
        si.dwFlags = STARTF_USESHOWWINDOW;
        si.wShowWindow = SW_HIDE;
    }
    if (!CreateProcessW(exe.c_str(), cmd.data(), nullptr, nullptr, FALSE, hidden ? CREATE_NO_WINDOW : 0, nullptr, nullptr, &si, &pi))
        return nullptr;
    CloseHandle(pi.hThread);
    return pi.hProcess;
}

bool enableShutdownPrivilege() {
    HANDLE token = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token))
        return false;
    TOKEN_PRIVILEGES privileges = {};
    privileges.PrivilegeCount = 1;
    if (!LookupPrivilegeValueW(nullptr, SE_SHUTDOWN_NAME, &privileges.Privileges[0].Luid)) {
        CloseHandle(token);
        return false;
    }
    privileges.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
    AdjustTokenPrivileges(token, FALSE, &privileges, 0, nullptr, nullptr);
    bool enabled = GetLastError() == ERROR_SUCCESS;
    CloseHandle(token);
    return enabled;
}

bool enablePrivilege(const wchar_t* name) {
    HANDLE token = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token)) return false;
    TOKEN_PRIVILEGES p = {}; p.PrivilegeCount = 1; p.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
    bool ok = LookupPrivilegeValueW(nullptr, name, &p.Privileges[0].Luid) &&
              AdjustTokenPrivileges(token, FALSE, &p, 0, nullptr, nullptr) && GetLastError() == ERROR_SUCCESS;
    CloseHandle(token);
    return ok;
}

// The installed Windows starts CrystalBegin.exe first, which shows the ring and then starts the original program.
// Anything unexpected leaves the Windows command untouched: the setup must work without the ring, too.
std::wstring wrapFirstStart(const std::wstring& root, const std::wstring& payload) {
    const std::wstring hive = root + L"Windows\\System32\\config\\SYSTEM", folder = root + L"CustomSetup\\";
    if (GetFileAttributesW(hive.c_str()) == INVALID_FILE_ATTRIBUTES) return L"";
    CreateDirectoryW(folder.c_str(), nullptr);
    for (const wchar_t* file : {L"CrystalBegin.exe", L"CrystalStage.exe"}) {
        SetFileAttributesW((folder + file).c_str(), FILE_ATTRIBUTE_NORMAL); // files from the medium are read-only
        if (!CopyFileW((payload + file).c_str(), (folder + file).c_str(), FALSE)) return L"copy " + num(GetLastError());
        SetFileAttributesW((folder + file).c_str(), FILE_ATTRIBUTE_NORMAL);
    }
    if (!enablePrivilege(SE_RESTORE_NAME) || !enablePrivilege(SE_BACKUP_NAME)) return L"privilege";
    LONG error = RegLoadKeyW(HKEY_LOCAL_MACHINE, L"CrystalSystem", hive.c_str());
    if (error) return L"load " + num(error);
    std::wstring result;
    HKEY key = nullptr;
    if ((error = RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"CrystalSystem\\Setup", 0, KEY_READ | KEY_WRITE, &key)) == ERROR_SUCCESS) {
        wchar_t command[1024] = {}; DWORD size = sizeof(command) - sizeof(wchar_t), type = 0;
        error = RegQueryValueExW(key, L"CmdLine", nullptr, &type, (BYTE*)command, &size);
        std::wstring lower = command;
        for (auto& c : lower) c = towlower(c);
        result = L"command " + std::wstring(command);
        if (!error && type == REG_SZ && lower.find(L"windeploy") != std::wstring::npos) {
            const std::wstring own = L"C:\\CustomSetup\\CrystalBegin.exe";
            error = RegSetValueExW(key, L"CrystalCmdLine", 0, REG_SZ, (const BYTE*)command, (DWORD)((wcslen(command) + 1) * sizeof(wchar_t)));
            if (!error) error = RegSetValueExW(key, L"CmdLine", 0, REG_SZ, (const BYTE*)own.c_str(), (DWORD)((own.size() + 1) * sizeof(wchar_t)));
            result += L" wrapped " + num(error);
        } else result += L" unchanged";
        RegFlushKey(key);
        RegCloseKey(key);
    } else result = L"open " + num(error);
    RegUnLoadKeyW(HKEY_LOCAL_MACHINE, L"CrystalSystem");
    return result;
}

// Disk number of a drive letter or volume path, MAXDWORD if it has none (network, CD, RAM disk).
DWORD diskOfVolume(const std::wstring& device) {
    HANDLE handle = CreateFileW(device.c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (handle == INVALID_HANDLE_VALUE) return MAXDWORD;
    STORAGE_DEVICE_NUMBER number = {}; DWORD bytes = 0;
    bool ok = DeviceIoControl(handle, IOCTL_STORAGE_GET_DEVICE_NUMBER, nullptr, 0, &number, sizeof(number), &bytes, nullptr) && number.DeviceType == FILE_DEVICE_DISK;
    CloseHandle(handle);
    return ok ? number.DeviceNumber : MAXDWORD;
}
bool sameWord(const std::wstring& a, std::initializer_list<const wchar_t*> words) {
    for (auto word : words) if (_wcsicmp(a.c_str(), word) == 0) return true;
    return false;
}
std::vector<std::wstring> foldersIn(const std::wstring& path) {
    std::vector<std::wstring> list; WIN32_FIND_DATAW d;
    HANDLE search = FindFirstFileW((path + L"\\*").c_str(), &d);
    if (search == INVALID_HANDLE_VALUE) return list;
    do {
        std::wstring name = d.cFileName;
        if ((d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) && !(d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) && name != L"." && name != L"..") list.push_back(name);
    } while (FindNextFileW(search, &d));
    FindClose(search);
    return list;
}
// Windows drives: the personal folders of every user. Other drives on the same disk: everything, they are erased as well.
void collectSources(BackupJob& job, const std::wstring& root) {
    const std::wstring base = L"\\\\?\\" + root.substr(0, 2);
    if (exists(root + L"Windows\\System32\\config") && exists(root + L"Users")) {
        for (auto& user : foldersIn(base + L"\\Users")) {
            if (sameWord(user, {L"Default", L"Default User", L"All Users", L"defaultuser0"})) continue;
            for (auto part : {L"Desktop", L"Documents", L"Pictures", L"Videos", L"Music", L"Downloads", L"OneDrive", L"Saved Games", L"Favorites"})
                if (exists(root + L"Users\\" + user + L"\\" + part)) job.sources.push_back({base + L"\\Users\\" + user + L"\\" + part, user + L"\\" + part});
        }
    } else job.sources.push_back({base, L"Laufwerk " + root.substr(0, 1)});
}
struct CopyState { BackupJob* job; ULONGLONG before; };
DWORD CALLBACK copyProgress(LARGE_INTEGER, LARGE_INTEGER done, LARGE_INTEGER, LARGE_INTEGER, DWORD, DWORD, HANDLE, HANDLE, LPVOID data) {
    auto* c = (CopyState*)data; c->job->copiedBytes = c->before + done.QuadPart;
    return c->job->cancel ? PROGRESS_CANCEL : PROGRESS_CONTINUE;
}
void missedFile(BackupJob& job, const std::wstring& path, DWORD error) {
    job.failed++;
    if (job.missed.size() < 4000000) job.missed += toUtf8((path.rfind(L"\\\\?\\", 0) == 0 ? path.substr(4) : path) + L"  (Fehler " + num(error) + L")") + "\r\n";
}
// Counts (target empty) or copies one folder. Links are never followed. A full target ends the copy.
bool walkFolder(BackupJob& job, const std::wstring& source, const std::wstring& target) {
    if (job.cancel) return false;
    const bool copy = !target.empty();
    WIN32_FIND_DATAW d;
    HANDLE search = FindFirstFileExW((source + L"\\*").c_str(), FindExInfoBasic, &d, FindExSearchNameMatch, nullptr, FIND_FIRST_EX_LARGE_FETCH);
    if (search == INVALID_HANDLE_VALUE) { if (copy) missedFile(job, source, GetLastError()); return true; }
    if (copy && !CreateDirectoryW(target.c_str(), nullptr) && GetLastError() != ERROR_ALREADY_EXISTS) { DWORD error = GetLastError(); FindClose(search); missedFile(job, target, error); return error != ERROR_DISK_FULL; }
    bool go = true;
    do {
        std::wstring name = d.cFileName;
        if (name == L"." || name == L"..") continue;
        const std::wstring from = source + L"\\" + name;
        if (d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
            if ((d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) && (d.dwReserved0 == IO_REPARSE_TAG_MOUNT_POINT || d.dwReserved0 == IO_REPARSE_TAG_SYMLINK)) continue;
            if (sameWord(name, {L"System Volume Information", L"$RECYCLE.BIN", L"$WinREAgent", L"Recovery"}) && source.size() <= 7) continue;
            go = walkFolder(job, from, copy ? target + L"\\" + name : L"");
            continue;
        }
        if (d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT && d.dwReserved0 == IO_REPARSE_TAG_SYMLINK) continue;
        if (sameWord(name, {L"desktop.ini", L"thumbs.db"}) || (source.size() <= 7 && sameWord(name, {L"pagefile.sys", L"hiberfil.sys", L"swapfile.sys"}))) continue;
        const ULONGLONG size = ((ULONGLONG)d.nFileSizeHigh << 32) | d.nFileSizeLow;
        if (!copy) { job.files++; job.bytes += size; continue; }
        CopyState context = {&job, job.copiedBytes};
        BOOL stop = FALSE; const std::wstring to = target + L"\\" + name;
        bool good = CopyFileExW(from.c_str(), to.c_str(), copyProgress, &context, &stop, COPY_FILE_ALLOW_DECRYPTED_DESTINATION);
        DWORD error = GetLastError();
        if (good) {
            WIN32_FILE_ATTRIBUTE_DATA check = {};
            good = GetFileAttributesExW(to.c_str(), GetFileExInfoStandard, &check) && (((ULONGLONG)check.nFileSizeHigh << 32) | check.nFileSizeLow) == size;
            error = ERROR_FILE_CORRUPT;
        }
        job.copiedBytes = context.before + size;
        if (good) job.copiedFiles++;
        else if (job.cancel) go = false;
        else { missedFile(job, from, error); if (error == ERROR_DISK_FULL || error == ERROR_HANDLE_DISK_FULL || error == ERROR_NOT_READY) { job.error = error == ERROR_NOT_READY ? L"Das Laufwerk ist nicht mehr erreichbar." : L"Auf dem Laufwerk ist kein Platz mehr."; go = false; } }
    } while (go && !job.cancel && FindNextFileW(search, &d));
    FindClose(search);
    return go && !job.cancel;
}
void findPlaces(BackupJob& job) {
    job.places.clear();
    const ULONGLONG needed = job.bytes + job.files * 16384 + 200ULL * 1024 * 1024;
    for (wchar_t c = L'C'; c <= L'Z'; c++) {
        if (!(GetLogicalDrives() & (1u << (c - L'A')))) continue;
        const std::wstring letter = std::wstring(1, c) + L":", root = letter + L"\\";
        const UINT type = GetDriveTypeW(root.c_str());
        if (c == L'X' || (type != DRIVE_FIXED && type != DRIVE_REMOVABLE)) continue;
        const DWORD disk = diskOfVolume(L"\\\\.\\" + letter);
        if (disk == MAXDWORD || disk == job.disk) continue; // never on the disk that is about to be erased
        wchar_t label[64] = {}, system[32] = {}; DWORD flags = 0; ULARGE_INTEGER space = {};
        if (!GetVolumeInformationW(root.c_str(), label, 64, nullptr, nullptr, &flags, system, 32) || (flags & FILE_READ_ONLY_VOLUME)) continue;
        if (!GetDiskFreeSpaceExW(root.c_str(), &space, nullptr, nullptr) || space.QuadPart < 100ULL * 1024 * 1024) continue;
        BackupTarget place; place.root = root; place.space = space.QuadPart; place.fits = space.QuadPart > needed;
        place.title = letter + L" " + (label[0] ? std::wstring(label) : std::wstring(type == DRIVE_REMOVABLE ? L"USB-Laufwerk" : L"Festplatte"));
        place.detail = place.fits ? L"Eigene Dateien hierhin kopieren" : L"Zu wenig Platz";
        if (_wcsicmp(system, L"FAT32") == 0 && place.fits) place.detail += L", Dateien über 4 GB gehen hier nicht";
        job.places.push_back(place);
    }
    std::sort(job.places.begin(), job.places.end(), [](const BackupTarget& a, const BackupTarget& b) { return a.space > b.space; });
    if (job.places.size() > 4) job.places.resize(4);
}
DWORD WINAPI backupCount(LPVOID data) {
    std::unique_ptr<std::shared_ptr<BackupJob>> held((std::shared_ptr<BackupJob>*)data); BackupJob& job = **held;
    job.sources.clear(); job.files = 0; job.bytes = 0;
    for (wchar_t c = L'C'; c <= L'Z' && !job.cancel; c++) {
        const std::wstring letter = std::wstring(1, c) + L":";
        if (!(GetLogicalDrives() & (1u << (c - L'A'))) || diskOfVolume(L"\\\\.\\" + letter) != job.disk) continue;
        ULARGE_INTEGER total = {};
        if (!GetDiskFreeSpaceExW((letter + L"\\").c_str(), nullptr, &total, nullptr)) { if (GetLastError() == 0x80310000) job.locked = true; continue; } // locked by BitLocker
        if (total.QuadPart < 3ULL * 1024 * 1024 * 1024) continue; // start and recovery partitions
        collectSources(job, letter + L"\\");
    }
    for (auto& source : job.sources) walkFolder(job, source.first, L"");
    findPlaces(job);
    if (!job.cancel) { job.state = 2; PostMessageW(win, WM_APP + 3, 0, 0); }
    return 0;
}
bool copyAll(BackupJob& job, const std::wstring& folder) {
    job.folder = folder; job.copiedFiles = 0; job.copiedBytes = 0; job.failed = 0; job.missed.clear(); job.error.clear();
    if (!CreateDirectoryW(folder.c_str(), nullptr) && GetLastError() != ERROR_ALREADY_EXISTS) { job.error = L"Auf dieses Laufwerk kann nicht geschrieben werden."; return false; }
    bool ok = true;
    for (auto& source : job.sources) {
        std::wstring path = L"\\\\?\\" + folder; size_t cut = source.second.find(L'\\');
        if (cut != std::wstring::npos) CreateDirectoryW((path + L"\\" + source.second.substr(0, cut)).c_str(), nullptr);
        if (!(ok = walkFolder(job, source.first, path + L"\\" + source.second))) break;
    }
    // Not one file arrived: this is no backup, whatever the reason was.
    if (ok && !job.copiedFiles && job.files) { job.error = L"Es konnte keine einzige Datei gesichert werden."; ok = false; }
    if (!job.missed.empty()) writeStr(folder + L"\\Nicht-gesichert.txt", "\xEF\xBB\xBF" + job.missed);
    // Everything has to be on the drive before the other disk is erased.
    HANDLE volume = CreateFileW((L"\\\\.\\" + folder.substr(0, 2)).c_str(), GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (volume != INVALID_HANDLE_VALUE) { FlushFileBuffers(volume); CloseHandle(volume); }
    return ok;
}
DWORD WINAPI backupCopy(LPVOID data) {
    std::unique_ptr<std::shared_ptr<BackupJob>> held((std::shared_ptr<BackupJob>*)data); BackupJob& job = **held;
    bool ok = copyAll(job, job.folder);
    if (!job.cancel) { job.state = ok ? 4 : 5; PostMessageW(win, WM_APP + 3, 0, 0); }
    return 0;
}
void startBackupWorker(LPTHREAD_START_ROUTINE worker) {
    auto* held = new std::shared_ptr<BackupJob>(backup);
    HANDLE thread = CreateThread(nullptr, 0, worker, held, 0, nullptr);
    if (thread) CloseHandle(thread); else { delete held; backup->error = L"Die Sicherung konnte nicht starten."; backup->state = 5; }
}
void sampleBackup() { // preview only
    backup = std::make_shared<BackupJob>(); backup->disk = targets[selectedTarget].disk; backup->files = 12840; backup->bytes = 86ULL << 30;
    BackupTarget a; a.root = L"E:\\"; a.title = L"E: Externe Festplatte"; a.detail = L"Eigene Dateien hierhin kopieren"; a.space = 812ULL << 30; a.fits = true;
    BackupTarget b; b.root = L"F:\\"; b.title = L"F: USB-Stick"; b.detail = L"Zu wenig Platz"; b.space = 28ULL << 30;
    backup->places = {a, b}; backup->state = 2;
}
void beginBackupPage() {
    const DWORD disk = targets[selectedTarget].disk;
    if (backup && backup->disk == disk && backup->state != 5) return; // counted or saved already
    if (backup) backup->cancel = true;
    backupChoice = -1;
    if (preview) { sampleBackup(); return; }
    backup = std::make_shared<BackupJob>(); backup->disk = disk;
    startBackupWorker(backupCount);
}
void stopBackup() { // back to the choice; what was copied so far stays on the drive
    if (!backup) return;
    auto old = backup; old->cancel = true;
    backup = std::make_shared<BackupJob>(); backup->disk = old->disk; backupChoice = -1;
    if (preview) sampleBackup(); else startBackupWorker(backupCount);
}
void startBackup() {
    SYSTEMTIME t; GetLocalTime(&t); wchar_t name[80];
    swprintf_s(name, 80, L"CrystalOS-Sicherung %04d-%02d-%02d %02d-%02d-%02d", t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond);
    backup->folder = backup->places[backupChoice].root + name; backup->state = 3;
    if (preview) { backup->copiedFiles = backup->files.load(); backup->copiedBytes = backup->bytes.load(); backup->state = 4; return; }
    startBackupWorker(backupCopy);
}
// Click, space bar or arrow keys on the two list pages.
void chooseRow(int index) {
    if (index < 0 || index >= rowCount()) return;
    appFocus = index;
    if (naming == 4) {
        if (index < (int)appChoices.size()) appChoices[index].on = !appChoices[index].on;
        else { bool any = std::any_of(appChoices.begin(), appChoices.end(), [](const AppChoice& a) { return a.on; }); for (auto& app : appChoices) app.on = !any; }
    } else if (index == (int)backup->places.size() + 1) stopBackup(); // count again, a drive may have been plugged in
    else if (index == (int)backup->places.size() || backup->places[index].fits) backupChoice = index;
    EnableWindow(btnInstall, pageProblem().empty());
    InvalidateRect(win, nullptr, FALSE);
}

std::string bootReport; // goes to the logs of the new system
void showRingFirst(DWORD disk) {
    if (!isWinPE()) return;
    wchar_t volume[MAX_PATH] = {};
    HANDLE search = FindFirstVolumeW(volume, MAX_PATH);
    if (search == INVALID_HANDLE_VALUE) return;
    do {
        std::wstring root = volume, device = root.substr(0, root.size() - 1);
        HANDLE handle = CreateFileW(device.c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (handle == INVALID_HANDLE_VALUE) continue;
        STORAGE_DEVICE_NUMBER number = {};
        DWORD bytes = 0;
        bool match = DeviceIoControl(handle, IOCTL_STORAGE_GET_DEVICE_NUMBER, nullptr, 0, &number, sizeof(number), &bytes, nullptr) &&
                     number.DeviceType == FILE_DEVICE_DISK && number.DeviceNumber == disk;
        CloseHandle(handle);
        if (!match) continue;
        // Programs switched off in the setup. The first logon shows them as skipped, there they can still be added.
        if (exists(root + L"Windows\\System32\\config\\SYSTEM") && !skipList().empty()) {
            CreateDirectoryW((root + L"CustomSetup").c_str(), nullptr); CreateDirectoryW((root + L"CustomSetup\\State").c_str(), nullptr);
            writeStr(root + L"CustomSetup\\State\\Skip.txt", skipList());
        }
        std::wstring result = wrapFirstStart(root, media + L"sources\\$OEM$\\$1\\CustomSetup\\");
        if (result.empty()) continue;
        CreateDirectoryW((root + L"CustomSetup\\Logs").c_str(), nullptr);
        writeStr(root + L"CustomSetup\\Logs\\Beginn.log", std::string(result.begin(), result.end()));
        writeStr(root + L"CustomSetup\\Logs\\Startdaten.txt", bootReport);
        break;
    } while (FindNextVolumeW(search, volume, MAX_PATH));
    FindVolumeClose(search);
}

// The entries that start Windows, from the list bcdedit prints. The words are translated, winload and the numbers are not.
std::vector<std::string> windowsEntries(const std::string& list) {
    std::vector<std::string> found;
    std::string block, line;
    std::istringstream lines(list + "\n\n");
    while (std::getline(lines, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (!line.empty()) { block += line + "\n"; continue; }
        size_t from = block.find('{'), to = block.find('}', from == std::string::npos ? 0 : from);
        if (block.find("winload") != std::string::npos && from != std::string::npos && to != std::string::npos)
            found.push_back(block.substr(from, to - from + 1));
        block.clear();
    }
    return found;
}

std::string bootList(const std::wstring& store) {
    const wchar_t* file = L"X:\\Windows\\Temp\\Startdaten.txt";
    HANDLE process = launchProcess(L"X:\\Windows\\System32\\cmd.exe",
        L"/d /s /c \"X:\\Windows\\System32\\bcdedit.exe /store \"" + store + L"\" /enum all /v > " + file + L"\"", true);
    if (process) { WaitForSingleObject(process, 10000); CloseHandle(process); }
    return readStr(file);
}


// Hides the manufacturer logo and the Windows loading circle on the start screen of the installed system.
// Status texts stay, so that a disk check or an error remains visible.
// Only the boot store on the chosen disk is touched, never the one on the setup medium.
void hideBootLogo(DWORD disk) {
    if (!isWinPE()) return;
    wchar_t volume[MAX_PATH] = {};
    HANDLE search = FindFirstVolumeW(volume, MAX_PATH);
    if (search == INVALID_HANDLE_VALUE) return;
    do {
        std::wstring root = volume, device = root.substr(0, root.size() - 1);
        HANDLE handle = CreateFileW(device.c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (handle == INVALID_HANDLE_VALUE) continue;
        STORAGE_DEVICE_NUMBER number = {};
        DWORD bytes = 0;
        bool match = DeviceIoControl(handle, IOCTL_STORAGE_GET_DEVICE_NUMBER, nullptr, 0, &number, sizeof(number), &bytes, nullptr) &&
                     number.DeviceType == FILE_DEVICE_DISK && number.DeviceNumber == disk;
        CloseHandle(handle);
        if (!match) continue;
        for (const wchar_t* store : {L"EFI\\Microsoft\\Boot\\BCD", L"Boot\\BCD"}) {
            if (GetFileAttributesW((root + store).c_str()) == INVALID_FILE_ATTRIBUTES) continue;
            // bcdedit needs a drive letter, which the EFI partition normally does not have.
            wchar_t names[MAX_PATH] = {};
            DWORD length = 0;
            std::wstring letter, mounted;
            if (GetVolumePathNamesForVolumeNameW(volume, names, MAX_PATH, &length) && names[0]) letter = names;
            for (wchar_t c = L'Z'; letter.empty() && c >= L'D'; c--) {
                if (GetLogicalDrives() & (1u << (c - L'A'))) continue;
                std::wstring candidate = std::wstring(1, c) + L":\\";
                if (SetVolumeMountPointW(candidate.c_str(), volume)) letter = mounted = candidate;
            }
            if (letter.empty()) continue;
            for (const wchar_t* element : {L"16000067", L"16000069"}) {
                HANDLE process = launchProcess(L"X:\\Windows\\System32\\bcdedit.exe",
                    L"/store \"" + letter + store + L"\" /set {globalsettings} custom:" + element + L" true", true);
                if (process) { WaitForSingleObject(process, 10000); CloseHandle(process); }
            }
            // Windows 11 25H2 Home ignores both switches above; quietboot of the Windows entry is what really removes the circle.
            // The fresh store has no default entry yet, so every entry that starts Windows is set by its number.
            std::vector<std::wstring> entries = {L"{bootloadersettings}"};
            for (const auto& id : windowsEntries(bootList(letter + store))) entries.push_back(std::wstring(id.begin(), id.end()));
            for (const auto& entry : entries) {
                HANDLE quiet = launchProcess(L"X:\\Windows\\System32\\bcdedit.exe",
                    L"/store \"" + letter + store + L"\" /set " + entry + L" quietboot on", true);
                if (quiet) { WaitForSingleObject(quiet, 10000); CloseHandle(quiet); }
            }
            bootReport += bootList(letter + store);
            if (!mounted.empty()) DeleteVolumeMountPointW(mounted.c_str());
        }
    } while (FindNextVolumeW(search, volume, MAX_PATH));
    FindVolumeClose(search);
}

DWORD WINAPI rebootWorker(LPVOID) {
    if (success) { hideBootLogo(installDisk); showRingFirst(installDisk); }
    // wpeutil is the preferred WinPE path. Some firmware/VM combinations let
    // it return without completing the reboot, so use native and command-line
    // fallbacks instead of returning to the finished setup screen.
    HANDLE process = launchProcess(L"X:\\Windows\\System32\\wpeutil.exe", L"reboot", true);
    if (process) {
        WaitForSingleObject(process, 5000);
        CloseHandle(process);
    }

    enableShutdownPrivilege();
    const DWORD reason = SHTDN_REASON_MAJOR_OPERATINGSYSTEM |
                         SHTDN_REASON_MINOR_INSTALLATION |
                         SHTDN_REASON_FLAG_PLANNED;
    InitiateSystemShutdownExW(nullptr, nullptr, 0, TRUE, TRUE, reason);
    ExitWindowsEx(EWX_REBOOT | EWX_FORCEIFHUNG, reason);

    process = launchProcess(L"X:\\Windows\\System32\\shutdown.exe", L"/r /t 0 /f", true);
    if (process) CloseHandle(process);
    return 0;
}

std::string createPartXml(int order, const char* type, int size) {
    return "<CreatePartition wcm:action=\"add\"><Order>" + std::to_string(order) + "</Order><Type>" + type + "</Type>" +
           (size ? "<Size>" + std::to_string(size) + "</Size>" : "<Extend>true</Extend>") + "</CreatePartition>";
}

std::string modifyPartXml(int order, int id, const char* format, const char* label, const char* extra = "") {
    return "<ModifyPartition wcm:action=\"add\"><Order>" + std::to_string(order) + "</Order><PartitionID>" + std::to_string(id) +
           "</PartitionID><Format>" + format + "</Format><Label>" + label + "</Label>" + extra + "</ModifyPartition>";
}

std::string utf8Xml(const std::wstring& text) {
    int size = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), nullptr, 0, nullptr, nullptr);
    std::string raw(size, 0), result;
    WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), raw.data(), size, nullptr, nullptr);
    for (char c : raw) {
        if (c == '&') result += "&amp;"; else if (c == '<') result += "&lt;"; else if (c == '>') result += "&gt;"; else result += c;
    }
    return result;
}
// The answer file on the medium names the account "admin" in exactly three places.
std::string applyUserName(std::string xml, const std::wstring& name) {
    if (!nameProblem(name).empty()) return {};
    for (const char* tag : {"Name", "DisplayName", "Username"}) {
        std::string open = std::string("<") + tag + ">", close = std::string("</") + tag + ">", old = open + "admin" + close;
        size_t at = xml.find(old);
        if (at == std::string::npos || xml.find(old, at + 1) != std::string::npos) return {};
        xml.replace(at, old.size(), open + utf8Xml(name) + close);
    }
    return xml;
}
// Name, optional password and optional PC name go into the answer file before Windows Setup reads it.
std::string applyAccount(std::string xml, const std::wstring& name, const std::wstring& password, const std::wstring& pc) {
    if (!passwordProblem(password, password).empty() || !pcProblem(pc, name).empty()) return {};
    xml = applyUserName(xml, name);
    if (xml.empty()) return {};
    if (!password.empty()) {
        const std::string blank = "<Password><Value></Value>", filled = "<Password><Value>" + utf8Xml(password) + "</Value>";
        int count = 0;
        for (size_t at = 0; (at = xml.find(blank, at)) != std::string::npos; at += filled.size(), count++) xml.replace(at, blank.size(), filled);
        // One automatic sign-in installs the programs; from then on Windows asks for the password.
        const std::string always = "<LogonCount>999</LogonCount>";
        size_t at = xml.find(always);
        if (count != 2 || at == std::string::npos) return {};
        xml.replace(at, always.size(), "<LogonCount>1</LogonCount>");
    }
    if (!pc.empty()) {
        const std::string pass = "<settings pass=\"specialize\">";
        size_t at = xml.find(pass);
        if (at == std::string::npos || xml.find("<ComputerName>") != std::string::npos) return {};
        xml.insert(at + pass.size(), "<component name=\"Microsoft-Windows-Shell-Setup\" processorArchitecture=\"amd64\" publicKeyToken=\"31bf3856ad364e35\" "
            "language=\"neutral\" versionScope=\"nonSxS\"><ComputerName>" + utf8Xml(pc) + "</ComputerName></component>");
    }
    return xml;
}

std::string generateAnswerXml(std::string xml, const Target& t, bool uefi) {
    if (xml.find("<InstallTo>") != std::string::npos || xml.find("<DiskConfiguration>") != std::string::npos)
        return {};
    auto p = xml.find("<OSImage>");
    if (p == std::string::npos)
        return {};
    int part = t.part ? t.part : (uefi ? 3 : 2);
    xml.insert(p + 9, "<InstallTo><DiskID>" + std::to_string(t.disk) + "</DiskID><PartitionID>" + std::to_string(part) + "</PartitionID></InstallTo>");
    if (!t.part) {
        std::string config = "<DiskConfiguration><Disk wcm:action=\"add\"><DiskID>" + std::to_string(t.disk) + "</DiskID><WillWipeDisk>true</WillWipeDisk><CreatePartitions>";
        if (uefi)
            config += createPartXml(1, "EFI", 260) + createPartXml(2, "MSR", 16) + createPartXml(3, "Primary", 0);
        else
            config += createPartXml(1, "Primary", 550) + createPartXml(2, "Primary", 0);
        config += "</CreatePartitions><ModifyPartitions>";
        config += modifyPartXml(1, 1, uefi ? "FAT32" : "NTFS", "System", uefi ? "" : "<Active>true</Active>");
        config += modifyPartXml(2, part, "NTFS", "Windows", "<Letter>C</Letter>");
        config += "</ModifyPartitions></Disk><WillShowUI>OnError</WillShowUI></DiskConfiguration>";
        auto at = xml.find("<ImageInstall>");
        if (at == std::string::npos)
            return {};
        xml.insert(at, config);
    }
    return xml;
}

DWORD getSourceDisk() {
    if (media.length() < 2) return MAXDWORD;
    std::wstring path = L"\\\\.\\" + media.substr(0, 2);
    HANDLE h = CreateFileW(path.c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return MAXDWORD;
    BYTE buf[4096];
    DWORD n = 0;
    BOOL ok = DeviceIoControl(h, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, nullptr, 0, buf, sizeof(buf), &n, nullptr);
    CloseHandle(h);
    if (!ok) return MAXDWORD;
    auto* e = (VOLUME_DISK_EXTENTS*)buf;
    return e->NumberOfDiskExtents ? e->Extents[0].DiskNumber : MAXDWORD;
}

void enumerateTargets() {
    targets.clear();
    selectedTarget = -1;
    hoveredTarget = -1;
    scrollOffset = 0;

    if (preview) {
        Target t1 = {};
        t1.disk = 0; t1.part = 0; t1.bytes = 512LL * 1024 * 1024 * 1024;
        t1.model = L"Samsung SSD 980 PRO 500GB"; t1.busType = L"NVMe";
        t1.title = L"Datenträger 0 · NVMe SSD (500 GB)";
        t1.subtitle = L"Gesamtes Laufwerk verwenden (Empfohlen für saubere Neuinstallation)";
        t1.isPartition = false;
        targets.push_back(t1);

        Target t2 = {};
        t2.disk = 0; t2.part = 3; t2.bytes = 480LL * 1024 * 1024 * 1024;
        t2.model = L"Samsung SSD 980 PRO 500GB"; t2.busType = L"NVMe";
        t2.title = L"    Partition 3 · 480 GB (Windows)";
        t2.subtitle = L"In vorhandene Partition installieren (Daten auf anderen Partitionen bleiben erhalten)";
        t2.isPartition = true;
        targets.push_back(t2);

        Target t3 = {};
        t3.disk = 1; t3.part = 0; t3.bytes = 1000LL * 1024 * 1024 * 1024;
        t3.model = L"Crucial CT1000P3SSD8"; t3.busType = L"NVMe";
        t3.title = L"Datenträger 1 · NVMe SSD (1.0 TB)";
        t3.subtitle = L"Gesamtes Laufwerk verwenden (Alle Daten auf diesem Datenträger löschen)";
        t3.isPartition = false;
        targets.push_back(t3);
    } else if (isWinPE()) {
        DWORD excluded = getSourceDisk();
        for (DWORD d = 0; d < 128; d++) {
            if (d == excluded) continue;
            HANDLE h = CreateFileW((L"\\\\.\\PhysicalDrive" + num(d)).c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
            if (h == INVALID_HANDLE_VALUE) continue;

            GET_LENGTH_INFORMATION lenInfo = {};
            DWORD nBytes = 0;
            BYTE layoutBuf[65536] = {};
            LONGLONG diskBytes = 0;

            if (DeviceIoControl(h, IOCTL_DISK_GET_LENGTH_INFO, nullptr, 0, &lenInfo, sizeof(lenInfo), &nBytes, nullptr)) {
                diskBytes = lenInfo.Length.QuadPart;
            } else {
                DISK_GEOMETRY_EX geo = {};
                if (DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, nullptr, 0, &geo, sizeof(geo), &nBytes, nullptr)) {
                    diskBytes = geo.DiskSize.QuadPart;
                }
            }

            if (diskBytes > 0 && diskBytes < 10LL * 1024 * 1024) {
                CloseHandle(h);
                continue;
            }

            STORAGE_PROPERTY_QUERY q = { StorageDeviceProperty, PropertyStandardQuery, {0} };
            BYTE devBuf[4096] = {};
            std::wstring model = L"Festplatte";
            std::wstring bus = L"Intern";

            if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, &q, sizeof(q), devBuf, sizeof(devBuf), &nBytes, nullptr)) {
                auto* dev = (STORAGE_DEVICE_DESCRIPTOR*)devBuf;
                if (dev->BusType == BusTypeUsb) {
                    CloseHandle(h);
                    continue;
                }
                if (dev->BusType == BusTypeNvme) bus = L"NVMe";
                else if (dev->BusType == BusTypeSata) bus = L"SATA";

                if (dev->ProductIdOffset && dev->ProductIdOffset < nBytes) {
                    char* p = (char*)devBuf + dev->ProductIdOffset;
                    model.clear();
                    while (*p && p < (char*)devBuf + nBytes) {
                        model.push_back((unsigned char)*p++);
                    }
                    // Trim model string
                    while (!model.empty() && model.back() == L' ') model.pop_back();
                    while (!model.empty() && model.front() == L' ') model.erase(model.begin());
                }
            }

            bool hasLayout = DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_LAYOUT_EX, nullptr, 0, layoutBuf, sizeof(layoutBuf), &nBytes, nullptr);
            CloseHandle(h);

            Target t = {};
            t.disk = d;
            t.part = 0;
            t.bytes = diskBytes;
            t.offset = 0;
            t.model = model;
            t.busType = bus;
            t.title = L"Datenträger " + num(d) + L" · " + model + L" (" + formatSize(t.bytes) + L")";
            t.subtitle = L"Gesamtes Laufwerk verwenden (Neu partitionieren & sauber installieren)";
            t.isPartition = false;
            
            if (hasLayout) {
                auto* layout = (DRIVE_LAYOUT_INFORMATION_EX*)layoutBuf;
                t.style = (DWORD)layout->PartitionStyle;
                if (layout->PartitionStyle == PARTITION_STYLE_GPT) t.guid = layout->Gpt.DiskId;
                else if (layout->PartitionStyle == PARTITION_STYLE_MBR) t.signature = layout->Mbr.Signature;
            } else {
                t.style = 0;
            }
            targets.push_back(t);

            if (hasLayout) {
                auto* layout = (DRIVE_LAYOUT_INFORMATION_EX*)layoutBuf;
                DWORD maxPart = (nBytes - FIELD_OFFSET(DRIVE_LAYOUT_INFORMATION_EX, PartitionEntry)) / sizeof(PARTITION_INFORMATION_EX);
                const GUID basicDataGuid = { 0xebd0a0a2, 0xb9e5, 0x4433, { 0x87, 0xc0, 0x68, 0xb6, 0xb7, 0x26, 0x99, 0xc7 } };
                for (DWORD j = 0; j < layout->PartitionCount && j < maxPart; j++) {
                    auto& p = layout->PartitionEntry[j];
                    if (!p.PartitionNumber || p.PartitionLength.QuadPart < 15LL * 1024 * 1024 * 1024) continue;
                    if ((p.PartitionStyle == PARTITION_STYLE_GPT && !IsEqualGUID(p.Gpt.PartitionType, basicDataGuid)) ||
                        (p.PartitionStyle == PARTITION_STYLE_MBR && p.Mbr.PartitionType != 7))
                        continue;

                    Target sub = t;
                    sub.part = p.PartitionNumber;
                    sub.bytes = p.PartitionLength.QuadPart;
                    sub.offset = p.StartingOffset.QuadPart;
                    sub.title = L"    Partition " + num(sub.part) + L" · " + formatSize(sub.bytes);
                    sub.subtitle = L"In vorhandene Partition installieren (Daten auf anderen Partitionen bleiben erhalten)";
                    sub.isPartition = true;
                    targets.push_back(sub);
                }
            }
        }
    }

    if (targets.empty()) {
        statusText = L"Kein geeignetes internes Laufwerk erkannt.";
        detailText = L"Bitte Treiber laden oder Festplattenverbindung prüfen.";
    } else {
        statusText = L"Wähle dein Installationsziel";
        detailText = L"Ziellaufwerk auswählen. Weitere Einträge: Mausrad, Bild auf/ab oder Pfeiltasten.";
    }
    if (win) scrollList(0);
}

void loadDriversRecursive(const std::wstring& path) {
    WIN32_FIND_DATAW fd;
    HANDLE hFind = FindFirstFileW((path + L"\\*").c_str(), &fd);
    if (hFind != INVALID_HANDLE_VALUE) {
        do {
            if (wcscmp(fd.cFileName, L".") != 0 && wcscmp(fd.cFileName, L"..") != 0) {
                std::wstring fullPath = path + L"\\" + fd.cFileName;
                if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
                    loadDriversRecursive(fullPath);
                } else {
                    std::wstring name = fd.cFileName;
                    if (name.length() > 4 && _wcsicmp(name.substr(name.length() - 4).c_str(), L".inf") == 0) {
                        HANDLE p = launchProcess(L"X:\\Windows\\System32\\drvload.exe", L"\"" + fullPath + L"\"", true);
                        if (p) { WaitForSingleObject(p, 60000); CloseHandle(p); }
                    }
                }
            }
        } while (FindNextFileW(hFind, &fd));
        FindClose(hFind);
    }
}

DWORD WINAPI initializeWorker(void*) {
    if (!preview) {
        // Activate High Performance Power Plan to speed up CPU during WIM extraction
        HANDLE hPower = launchProcess(L"X:\\Windows\\System32\\powercfg.exe", L"/s 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", true);
        if (hPower) { WaitForSingleObject(hPower, 5000); CloseHandle(hPower); }

        HANDLE p = launchProcess(L"X:\\Windows\\System32\\wpeinit.exe", L"", true);
        if (p) { WaitForSingleObject(p, 180000); CloseHandle(p); }
        
        // 1. Load drivers injected directly into boot.wim first (no USB dependency)
        std::wstring internalDrivers = L"X:\\WinPE-Drivers";
        if (exists(internalDrivers)) {
            loadDriversRecursive(internalDrivers);
            Sleep(4000); // Give PnP manager time to enumerate disks
        }

        // 2. Find installation media
        for (wchar_t c = L'C'; c <= L'Z'; c++) {
            std::wstring root = std::wstring(1, c) + L":\\";
            if (exists(root + L"ModernSetup\\media.tag")) {
                media = root;
                break;
            }
        }
        
        if (media.empty()) {
            for (wchar_t c = L'C'; c <= L'Z'; c++) {
                std::wstring root = std::wstring(1, c) + L":\\";
                if (exists(root + L"sources\\install.esd") || exists(root + L"sources\\install.wim") || exists(root + L"sources\\install.swm")) {
                    media = root;
                    break;
                }
            }
        }

        // 3. Load drivers from media if they weren't in boot.wim
        if (!media.empty() && !exists(internalDrivers)) {
            std::wstring mediaDrivers = media + L"$WinPEDriver$";
            if (exists(mediaDrivers)) {
                loadDriversRecursive(mediaDrivers);
                Sleep(4000);
            }
        }
    }
    PostMessageW(win, WM_APP + 1, 0, 0);
    return 0;
}

void startSetup() {
    if (preview) {
        running = true;
        review = false;
        for (HWND edit : {nameEdit, passEdit, repeatEdit, pcEdit}) ShowWindow(edit, SW_HIDE);
        ShowWindow(btnInstall, SW_HIDE);
        ShowWindow(btnRefresh, SW_HIDE);
        ShowWindow(btnRepair, SW_HIDE);
        SetWindowTextW(btnAdvanced, L"Details");
        statusText = L"Windows 11 wird installiert";
        detailText = L"Dein Computer startet danach automatisch neu.";
        return;
    }

    if (!isWinPE() || selectedTarget < 0 || selectedTarget >= (int)targets.size()) return;
    Target chosen = targets[selectedTarget];

    // Re-verify targets
    enumerateTargets();
    bool match = false;
    for (size_t i = 0; i < targets.size(); i++) {
        auto& t = targets[i];
        if (t.disk == chosen.disk && t.part == chosen.part && t.bytes == chosen.bytes &&
            t.offset == chosen.offset && t.model == chosen.model && t.style == chosen.style &&
            t.signature == chosen.signature && IsEqualGUID(t.guid, chosen.guid)) {
            selectedTarget = (int)i;
            match = true;
            break;
        }
    }

    if (!match) {
        setReview(false);
        MessageBoxW(win, L"Laufwerkskonfiguration hat sich geändert. Bitte neu auswählen.", L"Setup", MB_ICONWARNING);
        return;
    }

    FIRMWARE_TYPE fw;
    if (!GetFirmwareType(&fw) || fw == FirmwareTypeUnknown) {
        MessageBoxW(win, L"Startmodus (UEFI/BIOS) konnte nicht ermittelt werden.", L"Setup", MB_ICONERROR);
        return;
    }

    std::string baseXml = applyAccount(readStr(media + L"Autounattend.xml"), userName, userPassword, pcName);
    std::string xml = generateAnswerXml(baseXml, chosen, fw == FirmwareTypeUefi);
    if (xml.empty() || !writeStr(L"X:\\ModernSetup\\Selected.xml", xml)) {
        MessageBoxW(win, L"Antwortdatei konnte nicht erzeugt werden.", L"Setup", MB_ICONERROR);
        return;
    }

    // This setup.exe rejects an explicit driver-path option. Drivers are found
    // through the documented $WinPEDriver$ folder and preloaded in WinPE above.
    childProcess = launchProcess(media + L"sources\\setup.exe", L"/unattend:X:\\ModernSetup\\Selected.xml /noreboot");
    if (!childProcess) {
        MessageBoxW(win, L"Windows Setup konnte nicht gestartet werden.", L"Setup", MB_ICONERROR);
        return;
    }

    installDisk = chosen.disk;
    reportedPercent=-1; reportedPhase=-1; reportedStepText.clear(); progressUpdated=0;
    setupProblem.clear();problemSamples=0;progressChanged=GetTickCount64();
    childExitPending=false;childExitCode=STILL_ACTIVE;childExitAt=0;setupWindowSeen=false;missingSetupSamples=0;
    SetupProgress::start(win,GetProcessId(childProcess));

    // Set Setup process to High Priority to accelerate extraction/installation
    SetPriorityClass(childProcess, HIGH_PRIORITY_CLASS);

    running = true;
    review = false;
    for (HWND edit : {nameEdit, passEdit, repeatEdit, pcEdit}) ShowWindow(edit, SW_HIDE);
    ShowWindow(btnInstall, SW_HIDE);
    ShowWindow(btnRefresh, SW_HIDE);
    ShowWindow(btnRepair, SW_HIDE);
    SetWindowTextW(btnAdvanced, L"Details");
    statusText = L"Windows 11 wird installiert";
    detailText = L"Dateien werden übertragen und eingerichtet. Ihr PC startet danach neu.";
    SetWindowPos(win, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
    positionControls();
    InvalidateRect(win, nullptr, FALSE);
}

// Drawing Helpers
GraphicsPath* createRoundedRectPath(RectF rect, float radius) {
    auto path = new GraphicsPath();
    float d = radius * 2.0f;
    path->AddArc(rect.X, rect.Y, d, d, 180, 90);
    path->AddArc(rect.GetRight() - d, rect.Y, d, d, 270, 90);
    path->AddArc(rect.GetRight() - d, rect.GetBottom() - d, d, d, 0, 90);
    path->AddArc(rect.X, rect.GetBottom() - d, d, d, 90, 90);
    path->CloseFigure();
    return path;
}

const wchar_t* uiFont(bool bold) {
    // WinPE ships no segoeui.ttf: asking for regular "Segoe UI" falls back to its
    // ITALIC face. Semilight and Semibold exist in WinPE and in every Windows 11.
    static const bool light = FontFamily(L"Segoe UI Semilight").IsAvailable() != FALSE;
    static const bool semi = FontFamily(L"Segoe UI Semibold").IsAvailable() != FALSE;
    return bold ? (semi ? L"Segoe UI Semibold" : L"Tahoma") : (light ? L"Segoe UI Semilight" : L"Tahoma");
}
const wchar_t* lightFont() {
    static const bool available = FontFamily(L"Segoe UI Light").IsAvailable() != FALSE;
    return available ? L"Segoe UI Light" : uiFont(false);
}
void drawText(Graphics& g, const std::wstring& text, RectF area, float size, Color color, const wchar_t* face,
              StringAlignment alignment = StringAlignmentNear, bool wrap = false) {
    Font font(face, size, FontStyleRegular, UnitPixel);
    // Typographic format: no hidden side padding, so all text shares one left edge.
    SolidBrush brush(color); StringFormat format(StringFormat::GenericTypographic());
    format.SetFormatFlags(wrap ? 0 : StringFormatFlagsNoWrap);
    format.SetAlignment(alignment); format.SetLineAlignment(StringAlignmentCenter);
    format.SetTrimming(StringTrimmingEllipsisCharacter);
    g.DrawString(text.c_str(), -1, &font, area, &format, &brush);
}
void label(Graphics& g, const std::wstring& text, RectF area, float size, Color color,
           StringAlignment alignment = StringAlignmentNear, bool bold = false) {
    drawText(g, text, area, size, color, uiFont(bold), alignment);
}

// Palette: black, warm light, and coral only for data loss and failures.
const Color cInk(255, 241, 238, 230), cSoft(255, 196, 195, 192), cQuiet(255, 150, 150, 156);
const Color cLight(255, 255, 227, 184), cSpark(255, 255, 250, 240), cDanger(255, 255, 138, 112);

Color blend(Color a, Color b, float t) {
    t = std::max(0.0f, std::min(1.0f, t));
    auto mix = [t](BYTE x, BYTE y) { return (BYTE)(x + (y - x) * t); };
    return Color(255, mix(a.GetR(),b.GetR()), mix(a.GetG(),b.GetG()), mix(a.GetB(),b.GetB()));
}
void drawGlow(Graphics& g, float cx, float cy, float radius, Color color, float strength) {
    GraphicsPath area; area.AddEllipse(cx-radius, cy-radius, radius*2, radius*2);
    PathGradientBrush brush(&area); brush.SetCenterPoint(PointF(cx, cy));
    // Many small steps along a smooth falloff: two or three stops show visible rings.
    const int count = 17; Color colors[count]; REAL positions[count];
    for (int i = 0; i < count; i++) {
        float distance = 1.0f - i / (float)(count - 1);
        float falloff = (std::exp(-4.4f*distance) - std::exp(-4.4f)) / (1.0f - std::exp(-4.4f));
        positions[i] = i / (float)(count - 1);
        colors[i] = Color((BYTE)(255 * strength * falloff), color.GetR(), color.GetG(), color.GetB());
    }
    brush.SetInterpolationColors(colors, positions, count);
    g.FillPath(&brush, &area);
}
void drawDot(Graphics& g, float cx, float cy, float radius, Color color) {
    SolidBrush brush(color); g.FillEllipse(&brush, cx-radius, cy-radius, radius*2, radius*2);
}
// A thin ring with one point of light. `turn` is the position of the light (0..1).
void drawSparkRing(Graphics& g, float cx, float cy, float radius, float turn, float tail, Color color, float pulse) {
    const float pi = 3.14159265f;
    float angle = turn * 2 * pi, x = cx + radius*std::sin(angle), y = cy - radius*std::cos(angle);
    drawGlow(g, x, y, radius*1.42f, color, .50f + .10f*pulse);
    drawDot(g, cx, cy, radius, cBgBottom); // light stays outside, the number remains easy to read
    Color rest(255, 43, 43, 48);
    Pen ring(rest, 1.5f); g.DrawEllipse(&ring, cx-radius, cy-radius, radius*2, radius*2);
    const int parts = 60;
    for (int i = 0; i < parts && tail > 0; i++) {
        float t = (i + 1) / (float)parts, power = std::pow(t, 2.2f);
        Pen pen(blend(rest, color, .16f + .84f*power), 1.5f + 3.0f*power);
        g.DrawArc(&pen, cx-radius, cy-radius, radius*2, radius*2, (turn - tail + tail*i/parts)*360 - 90, tail*360/parts + .4f);
    }
    drawDot(g, x, y, 9.0f + pulse, cSpark);
}
void drawButton(Graphics& g, RectF r, const std::wstring& text, bool primary, bool disabled, bool pressed, bool focused,
                bool danger = false, StringAlignment side = StringAlignmentNear) {
    if (!primary) {
        // Secondary actions are plain words; the full rectangle stays clickable.
        label(g, text, r, 16, disabled ? Color(255,84,84,90) : (pressed ? cLight : cSoft), side);
        if (focused && !disabled) {
            Pen line(cLight, 1.5f); float y = r.GetBottom() - 7;
            float from = side == StringAlignmentFar ? r.GetRight() - 34 : r.X;
            g.DrawLine(&line, from, y, from + 34, y);
        }
        return;
    }
    Color fill = disabled ? Color(255,34,34,38) : (danger ? cDanger : cLight);
    if (pressed && !disabled) fill = blend(fill, cBgBottom, .18f);
    r.Inflate(-1.5f, -1.5f);
    auto path = createRoundedRectPath(r, r.Height/2 - .5f);
    SolidBrush brush(fill); g.FillPath(&brush, path);
    if (focused && !disabled) { Pen edge(cSpark, 2.0f); g.DrawPath(&edge, path); }
    delete path;
    label(g, text, r, 16, disabled ? Color(255,124,124,130) : Color(255,12,12,14), StringAlignmentCenter, true);
}
void drawCrystalLogo(Graphics& g, float x, float y, float size) {
    // A faceted crystal: cyan technology on the left, mint completion on the right.
    // The open central facets form a subtle "C" when shown at larger sizes.
    PointF outer[] = {
        PointF(x + size*.50f, y), PointF(x + size*.84f, y + size*.18f),
        PointF(x + size, y + size*.48f), PointF(x + size*.62f, y + size),
        PointF(x + size*.20f, y + size*.82f), PointF(x, y + size*.46f),
        PointF(x + size*.22f, y + size*.16f)
    };
    GraphicsPath gem; gem.AddPolygon(outer, 7); gem.CloseFigure();
    SolidBrush base(Color(255, 18, 31, 40)); g.FillPath(&base, &gem);
    PointF leftFacet[] = {outer[0], outer[6], PointF(x + size*.43f,y + size*.47f), outer[4], outer[3]};
    PointF topFacet[] = {outer[0], outer[1], PointF(x + size*.43f,y + size*.47f)};
    PointF rightFacet[] = {outer[1], outer[2], outer[3], PointF(x + size*.43f,y + size*.47f)};
    SolidBrush cyan(Color(155, 76, 194, 255)); g.FillPolygon(&cyan, leftFacet, 5);
    SolidBrush ice(Color(205, 179, 237, 255)); g.FillPolygon(&ice, topFacet, 3);
    SolidBrush mint(Color(190, 131, 207, 194)); g.FillPolygon(&mint, rightFacet, 4);
    Pen outline(Color(255, 157, 226, 218), std::max(1.2f,size/18.0f));
    outline.SetLineJoin(LineJoinRound); g.DrawPath(&outline, &gem);
    Pen facet(Color(125, 229, 247, 255), 1.0f);
    g.DrawLine(&facet, outer[0], PointF(x + size*.43f,y + size*.47f));
    g.DrawLine(&facet, PointF(x + size*.43f,y + size*.47f), outer[3]);
}

void restoreCrystalSetup() {
    if (returnWin) ShowWindow(returnWin, SW_HIDE);
    if (!win || !IsWindow(win)) return;
    ShowWindow(win, SW_RESTORE);
    SetWindowPos(win, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
    SetForegroundWindow(win);
}

LRESULT CALLBACK returnWindowProc(HWND h, UINT m, WPARAM wp, LPARAM lp) {
    switch(m) {
    case WM_ERASEBKGND: return 1;
    case WM_SETCURSOR: SetCursor(LoadCursorW(nullptr, IDC_HAND)); return TRUE;
    case WM_LBUTTONUP: restoreCrystalSetup(); return 0;
    case WM_CLOSE: restoreCrystalSetup(); return 0;
    case WM_PAINT: {
        PAINTSTRUCT ps; HDC dc=BeginPaint(h,&ps); RECT r={};GetClientRect(h,&r);
        Graphics g(dc);g.SetSmoothingMode(SmoothingModeAntiAlias);g.SetTextRenderingHint(TextRenderingHintClearTypeGridFit);
        g.Clear(Color(255,14,17,23));
        RectF card(1,1,(float)r.right-2,(float)r.bottom-2);auto path=createRoundedRectPath(card,10);
        SolidBrush fill(Color(255,22,28,36));g.FillPath(&fill,path);Pen edge(Color(160,131,207,194),1);g.DrawPath(&edge,path);delete path;
        drawCrystalLogo(g,13,11,30);
        label(g,L"Zurück zu CrystalOS",RectF(55,6,(float)r.right-67,(float)r.bottom-12),15,Color(255,233,239,245),StringAlignmentNear,true);
        EndPaint(h,&ps);return 0;
    }}
    return DefWindowProcW(h,m,wp,lp);
}

void showWindowsDetails() {
    if (!returnWin || !IsWindow(returnWin)) {
        returnWin=CreateWindowExW(WS_EX_TOPMOST|WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE,L"CrystalReturn",L"Zurück zu CrystalOS",
                                  WS_POPUP,0,0,276,52,nullptr,nullptr,appInstance,nullptr);
    }
    SetWindowPos(win,HWND_NOTOPMOST,0,0,0,0,SWP_NOMOVE|SWP_NOSIZE);
    ShowWindow(win,SW_HIDE);
    int x=std::max(12,GetSystemMetrics(SM_CXSCREEN)-296);
    SetWindowPos(returnWin,HWND_TOPMOST,x,20,276,52,SWP_SHOWWINDOW|SWP_NOACTIVATE);
    InvalidateRect(returnWin,nullptr,FALSE);
}
struct ButtonLayout { RECT refresh, advanced, repair, install; };
ButtonLayout buttonLayout(int w, int h) {
    int left = columnLeft(w), right = left + columnWidth(w), y = h - 74;
    auto box = [y](int x, int width) { return RECT{x, y, x + width, y + 48}; };
    ButtonLayout b;
    b.refresh = box(left, 108);
    b.repair = box(left + 136, 78);
    b.advanced = !running ? box(left + 242, 118) : (finished || stoppedByProblem() ? box(left, 78) : box(right - 78, 78));
    b.install = box(right - 236, 236);
    return b;
}
StringAlignment detailsSide() { return running && !finished && !stoppedByProblem() ? StringAlignmentFar : StringAlignmentNear; }
bool erasesDisk() {
    return review && selectedTarget >= 0 && selectedTarget < (int)targets.size() && !targets[selectedTarget].isPartition;
}
void renderSetupView(Graphics& g, int width, int height) {
    g.SetSmoothingMode(SmoothingModeAntiAlias);
    g.SetPixelOffsetMode(PixelOffsetModeHalf);
    g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    g.Clear(cBgBottom);
    float left = (float)columnLeft(width), column = (float)columnWidth(width), right = left + column;
    // Slow breathing light: Setup is alive even while a percentage stands still.
    float pulse = .5f + .5f * std::sin((GetTickCount64() % 3600) / 3600.0f * 6.2831853f);

    if (naming == 4 && !running) {
        drawText(g, L"Welche Programme möchtest du?", RectF(left, (float)choiceTop(height) - 92, column, 56), 42, cInk, lightFont());
        int chosen = 0; std::wstring note;
        for (int i = 0; i < rowCount(); i++) {
            RECT r = rowRect(i, width, height); float mid = (r.top + r.bottom) / 2.0f, x = (float)r.left + 12;
            const bool all = i == (int)appChoices.size(), hover = hoveredRow == i, focus = win && GetFocus() == win && appFocus == i;
            const bool on = !all && appChoices[i].on; chosen += on;
            if (on) { drawGlow(g, x, mid, 26, cLight, .42f); drawDot(g, x, mid, 5, cSpark); }
            else if (!all) { Pen open(hover ? cSoft : Color(255, 92, 92, 99), 1.5f); g.DrawEllipse(&open, x - 5, mid - 5, 10.0f, 10.0f); }
            label(g, all ? L"Alle an oder aus" : appChoices[i].name, RectF((float)r.left + 40, (float)r.top, (float)(r.right - r.left) - 40, (float)(r.bottom - r.top)), all ? 16 : 19,
                  hover || focus ? cLight : (on ? cInk : cQuiet));
            if (!all && !on && note.empty() && appChoices[i].name == L"StartAllBack") note = L"Ohne StartAllBack bleiben Taskleiste und Startmenü wie bei Windows.";
            if (!all && !on && note.empty() && appChoices[i].name == L"Windhawk") note = L"Ohne Windhawk wird der Explorer nicht durchsichtig.";
        }
        if (note.empty()) note = appChoices.empty() ? L"Die Programmliste wurde nicht gefunden. Es werden alle Programme installiert." : num(chosen) + L" von " + num(appChoices.size()) + L" Programmen werden nach dem ersten Start installiert.";
        label(g, note, RectF(left, (float)height - 138, column, 26), 17, cQuiet);
    } else if (naming == 5 && !running) {
        const int state = backup ? backup->state.load() : 1;
        float top = (float)choiceTop(height);
        if (state == 3 || state == 4) {
            const bool ready = state == 4; const ULONGLONG lost = backup->failed;
            float radius = std::min(210.0f, height * .21f), cx = width / 2.0f, cy = std::max(radius + 30, height * .36f);
            float part = backup->bytes ? std::min(1.0f, (float)((double)backup->copiedBytes / (double)backup->bytes)) : 1;
            drawSparkRing(g, cx, cy, radius, ready ? 0 : part, ready ? 1 : part, cLight, pulse);
            drawText(g, ready ? std::wstring(lost ? L"Unvollständig" : L"Gesichert") : num((int)(part * 100)) + L" %", RectF(cx - radius, cy - radius * 1.04f, radius * 2, radius * 2), radius * (ready ? .27f : .46f), cInk, lightFont(), StringAlignmentCenter);
            float y = cy + radius + std::max(30.0f, height * .06f);
            label(g, ready ? num(backup->copiedFiles) + L" Dateien liegen jetzt auf " + backup->folder.substr(0, 2) : L"Deine Dateien werden gesichert", RectF(left, y, column, 32), 23, cInk, StringAlignmentCenter, true);
            label(g, ready ? L"Ordner: " + backup->folder.substr(3) : num(backup->copiedFiles) + L" von " + num(backup->files) + L" Dateien, " + formatSize(backup->copiedBytes) + L" von " + formatSize(backup->bytes), RectF(left, y + 36, column, 26), 17, cQuiet, StringAlignmentCenter);
            if (lost) label(g, num(lost) + (ready ? L" Einträge konnten nicht gesichert werden. Sie stehen dort in „Nicht-gesichert.txt“." : L" Einträge konnten nicht gesichert werden."), RectF(left, y + 66, column, 26), 17, cDanger, StringAlignmentCenter);
        } else {
            drawText(g, L"Eigene Dateien vorher sichern?", RectF(left, top - 92, column, 56), 42, cInk, lightFont());
            std::wstring text;
            if (state == 1) text = L"Dateien werden gezählt: " + num(backup ? backup->files.load() : 0);
            else if (state == 5) text = backup->error.empty() ? std::wstring(L"Die Sicherung ist nicht vollständig.") : backup->error;
            else {
                bool drives = std::any_of(backup->sources.begin(), backup->sources.end(), [](const std::pair<std::wstring, std::wstring>& p) { return p.second.rfind(L"Laufwerk ", 0) == 0; });
                text = num(backup->files) + L" Dateien, " + formatSize(backup->bytes) + (drives ? L": eigene Ordner und die weiteren Laufwerke auf diesem Datenträger." : L": Desktop, Dokumente, Bilder, Videos, Musik und Downloads.");
            }
            if (state == 2 && backup->locked) text = L"Ein Laufwerk ist mit BitLocker gesperrt. Seine Dateien können hier nicht gesichert werden.";
            label(g, text, RectF(left, top - 26, column, 28), 17, state == 5 || (state == 2 && backup->locked) ? cDanger : cQuiet);
            if (state == 5) label(g, L"Geh zurück und versuche es noch einmal oder wähle ein anderes Laufwerk.", RectF(left, top + 6, column, 28), 17, cQuiet);
            for (int i = 0; i < rowCount(); i++) {
                RECT r = rowRect(i, width, height); float y = (float)r.top, h = (float)(r.bottom - r.top), mid = y + h / 2, x = left + 12;
                const int places = (int)backup->places.size(); const bool place = i < places, again = i == places + 1, usable = !place || backup->places[i].fits;
                const bool on = backupChoice == i, hover = hoveredRow == i && usable, focus = win && GetFocus() == win && appFocus == i;
                Color accent = i == places ? cDanger : cLight;
                if (on) { drawGlow(g, x, mid, 40, accent, .55f + .1f * pulse); drawDot(g, x, mid, 6, cSpark); }
                else if (!again) drawDot(g, x, mid, hover ? 5.0f : 4.0f, hover ? cSoft : Color(255, 92, 92, 99));
                Color name = !usable ? Color(255, 96, 96, 102) : (on || hover || focus ? cInk : cSoft);
                label(g, place ? backup->places[i].title : (again ? L"Neu suchen" : L"Ohne Sicherung weiter"), RectF(left + 56, mid - 25, column - 200, 28), again ? 17 : 20, name, StringAlignmentNear, !again);
                label(g, place ? backup->places[i].detail : (again ? L"Wenn du gerade ein USB-Laufwerk angesteckt hast" : L"Alle Dateien auf diesem Datenträger gehen verloren"), RectF(left + 56, mid + 2, column - 200, 22), 15, cQuiet);
                if (place) label(g, formatSize(backup->places[i].space) + L" frei", RectF(right - 160, y, 160, h), 19, on ? cLight : name, StringAlignmentFar);
            }
            if (state == 2) label(g, L"Nicht dabei: Programme, Spielstände in AppData und Dateien, die nur in OneDrive liegen.", RectF(left, (float)height - 138, column, 26), 16, cQuiet);
        }
    } else if (naming && !running) {
        const wchar_t* questions[] = {L"", L"Wie soll der Benutzer heißen?", L"Möchtest du ein Passwort?", L"Wie soll der PC heißen?"};
        int rows = naming == 2 ? 2 : 1;
        std::wstring problem = pageProblem(), value[2];
        value[0] = naming == 1 ? typedName() : (naming == 2 ? typed(passEdit, userPassword, false) : typed(pcEdit, pcName));
        if (rows == 2) value[1] = typed(repeatEdit, userPassword, false);
        // Nothing is wrong yet while a field is still empty.
        bool wrong = !problem.empty() && !value[rows - 1].empty();
        Color accent = wrong ? cDanger : cLight;
        drawText(g, questions[naming], RectF(left, (float)nameRect(width, height).top - (rows == 2 ? 112 : 92), column, 56), 42, cInk, lightFont());
        float line = 0;
        for (int row = 0; row < rows; row++) {
            RECT field = nameRect(width, height, row); float wide = (float)(field.right - field.left); line = (float)field.bottom + 4;
            bool active = !win || rows == 1 || GetFocus() == (row ? repeatEdit : passEdit);
            if (rows == 2) label(g, row ? L"Wiederholen" : L"Passwort", RectF(left, (float)field.top - 26, wide, 24), 16, cQuiet);
            SolidBrush under(active ? accent : Color(255, 84, 84, 90));
            if (active) drawGlow(g, left + wide, line, 46, accent, .62f + .12f*pulse);
            g.FillRectangle(&under, left, line - 1, wide, 2.0f);
            if (active) drawDot(g, left + wide, line, 5, cSpark);
            if (!win) drawText(g, naming == 2 ? std::wstring(value[row].size(), L'\u25CF') : value[row], RectF(left, (float)field.top, wide, 50), naming == 2 ? 22 : 34, cInk, lightFont());
        }
        std::wstring hint, more;
        if (naming == 1) hint = value[0].empty() ? std::wstring(L"Zum Beispiel dein Vorname. Du kannst höchstens 20 Zeichen verwenden.") : L"Dein Ordner heißt dann C:\\Users\\" + value[0];
        if (naming == 2) {
            hint = value[0].empty() ? L"Leer lassen: Windows meldet dich ohne Passwort automatisch an." : L"Windows fragt beim Start danach.";
            if (!value[0].empty()) more = L"Nur zum Einrichten der Programme meldet es sich einmal selbst an.";
        }
        if (naming == 3) hint = value[0].empty() ? L"Leer lassen: Windows wählt selbst einen Namen." : L"So erscheint der PC im Netzwerk.";
        label(g, wrong ? problem : hint, RectF(left, line + 18, column, 26), 17, wrong ? cDanger : cQuiet);
        if (!wrong && !more.empty()) label(g, more, RectF(left, line + 46, column, 26), 17, cQuiet);
    } else if (!running) {
        float top = (float)listTop(height, (int)targets.size()), bottom = (float)listBottom(height);
        Color accent = erasesDisk() ? cDanger : cLight;
        drawText(g, L"Wohin mit Windows?", RectF(left, top - 88, column, 56), 42, cInk, lightFont());
        GraphicsState clip = g.Save(); g.SetClip(RectF(0, top, right + 1, std::max(1.0f, bottom - top)));
        if (targets.empty())
            label(g, ready ? L"Kein Laufwerk gefunden. Bitte Treiber und Anschluss prüfen." : L"Laufwerke werden gesucht. Einen Moment bitte.",
                  RectF(left, top + kListPad, column, (float)kItemHeight), 18, cQuiet);
        for (size_t i = 0; i < targets.size(); ++i) {
            const Target& t = targets[i];
            float y = top + kListPad + (float)i * kItemPitch - scrollOffset;
            if (y + kItemHeight < top || y > bottom) continue;
            float x = left + (t.isPartition ? kPartitionIndent : 0), mid = y + kItemHeight / 2.0f;
            bool selected = selectedTarget == (int)i, hover = hoveredTarget == (int)i;
            if (selected) { drawGlow(g, x + 12, mid, 46, accent, .62f + .12f*pulse); drawDot(g, x + 12, mid, 6, cSpark); }
            else drawDot(g, x + 12, mid, hover ? 5.0f : 4.0f, hover ? cSoft : Color(255, 92, 92, 99));
            float textX = x + 56, textW = right - 130 - textX;
            Color name = selected || hover ? cInk : cSoft;
            label(g, t.isPartition ? L"Partition " + num(t.part) : t.model, RectF(textX, y + 9, textW, 28), 21, name, StringAlignmentNear, true);
            label(g, t.isPartition ? std::wstring(L"Ohne Formatierung") : L"Datenträger " + num(t.disk) + L", wird komplett gelöscht",
                  RectF(textX, y + 38, textW, 22), 16, cQuiet);
            label(g, formatSize(t.bytes), RectF(right - 130, y, 130, (float)kItemHeight), 24, selected ? accent : name, StringAlignmentFar);
        }
        g.Restore(clip);
        if (review && selectedTarget >= 0 && selectedTarget < (int)targets.size()) {
            const Target& t = targets[selectedTarget];
            label(g, L"Benutzer: " + userName + (userPassword.empty() ? L", ohne Passwort" : L", mit Passwort") + (pcName.empty() ? L"" : L"    PC: " + pcName), RectF(left, (float)height - 190, column, 26), 18, cSoft);
            std::wstring saved;
            if (wholeDiskChosen() && backup && backup->disk == t.disk && backup->state == 4) saved = num(backup->copiedFiles) + L" Dateien gesichert auf " + backup->folder.substr(0, 2) + (backup->failed ? L", " + num(backup->failed) + L" fehlen" : L"");
            else if (backupPageNeeded()) saved = L"Ohne Sicherung";
            if (!saved.empty()) label(g, saved, RectF(left, (float)height - 190, column, 26), 18, saved == L"Ohne Sicherung" || backup->failed ? cDanger : cLight, StringAlignmentFar);
            drawText(g, t.isPartition ? L"Windows kommt auf Partition " + num(t.part) + L". Zum Fortfahren „Jetzt installieren“ wählen."
                                      : L"Alle Daten auf Datenträger " + num(t.disk) + L" werden endgültig gelöscht. Zum Fortfahren erneut bestätigen.",
                     RectF(left, (float)height - 160, column, 56), 18, t.isPartition ? cInk : cDanger, uiFont(true), StringAlignmentNear, true);
        }
    } else {
        const wchar_t* steps[5] = {
            L"Windows-Dateien werden kopiert",
            L"Dateien werden für die Installation vorbereitet",
            L"Features werden installiert",
            L"Updates werden installiert",
            L"Aktion wird abgeschlossen"
        };
        const bool problem = stoppedByProblem();
        bool failed = (finished && !success) || problem;
        float radius = std::min(230.0f, height * .23f), cx = width / 2.0f, cy = std::max(radius + 30, height * .385f);
        static float shown = -1; // eased position, so the light glides instead of jumping
        std::wstring centre, heading, text;
        if (problem) {
            shown = -1;
            drawSparkRing(g, cx, cy, radius, 0, 1, cDanger, 0);
            centre = restarting ? L"Neustart" : L"Angehalten"; heading = L"Windows-Setup meldet ein Problem"; text = setupProblem;
            if (SetupProgress::lower(text).find(L"auf diesem pc nicht") != std::wstring::npos) text += L" Häufiger Grund: Der Prozessor hat nur einen Kern.";
        } else if (finished) {
            shown = -1;
            drawSparkRing(g, cx, cy, radius, 0, 1, failed ? cDanger : cLight, failed ? 0 : pulse);
            centre = restarting ? L"Neustart" : (success ? L"Fertig" : L"Angehalten");
            heading = restarting ? L"Windows wird neu gestartet" : (success ? L"Bereit für den Neustart" : statusText);
            text = restarting ? L"Bitte eingeschaltet lassen." : (success ? (restartAt ? L"Neustart in " + num((std::max(restartAt, GetTickCount64()) - GetTickCount64() + 999) / 1000) + L" Sekunden. Danach richtet sich Windows automatisch weiter ein." : std::wstring(L"Danach richtet sich Windows automatisch weiter ein.")) : L"Öffne die Details oder starte den PC neu.");
        } else if (reportedPercent >= 0) {
            float target = reportedPercent / 100.0f;
            shown = shown < 0 ? target : shown + (target - shown) * .18f;
            drawSparkRing(g, cx, cy, radius, shown, shown, cLight, pulse);
            centre = num(reportedPercent) + L" %";
        } else {
            // No percentage available: the light simply travels, without inventing a number.
            shown = -1;
            drawSparkRing(g, cx, cy, radius, (GetTickCount64() % 5000) / 5000.0f, .30f, cLight, pulse);
            centre = L"Moment";
        }
        if (!finished && !problem) {
            heading = reportedPhase >= 0 ? steps[reportedPhase] : L"Windows wird installiert";
            text = reportedPhase >= 0 ? L"Schritt " + num(reportedPhase + 1) + L" von 5" : std::wstring(L"Der aktuelle Schritt wird erkannt.");
            // Windows keeps writing files at 100 %; without this line it looks as if Setup had stopped.
            if (reportedPhase >= 0 && reportedPhase < 4 && reportedPercent >= 100) text += L", wird noch abgeschlossen. Das kann einige Minuten dauern.";
            if (progressChanged && GetTickCount64() - progressChanged > 20 * 60000ULL) text = L"Seit über 20 Minuten unverändert. Unter Details siehst du, was Windows gerade anzeigt.";
            label(g, L"Bitte eingeschaltet lassen.", RectF(left, (float)height - 74, column - 120, 48), 16, cQuiet);
        }
        bool number = !finished && !problem && reportedPercent >= 0;
        drawText(g, centre, RectF(cx - radius, cy - radius - radius*.04f, radius*2, radius*2), radius * (number ? .46f : .27f), cInk, lightFont(), StringAlignmentCenter);
        float y = cy + radius + std::max(34.0f, height * .07f);
        label(g, heading, RectF(left, y, column, 32), 23, failed ? cDanger : cInk, StringAlignmentCenter, true);
        if (problem) drawText(g, text, RectF(left + 40, y + 38, column - 80, std::max(26.0f, std::min(84.0f, height - 84 - y - 38))), 17, cSoft, uiFont(false), StringAlignmentCenter, true);
        else label(g, text, RectF(left, y + 36, column, 26), 17, cQuiet, StringAlignmentCenter);
    }
    if (!win) {
        // Headless captures have no child windows, so paint the same buttons here.
        auto b = buttonLayout(width, height);
        auto put = [&g](const RECT& r, const std::wstring& text, bool primary, bool disabled, bool danger = false, StringAlignment side = StringAlignmentNear) {
            drawButton(g, RectF((float)r.left, (float)r.top, (float)(r.right-r.left), (float)(r.bottom-r.top)), text, primary, disabled, false, false, danger, side);
        };
        if (naming && !running) {
            put(b.refresh, naming == 5 && backup && backup->state == 3 ? L"Abbrechen" : L"Zurück", false, false); put(b.install, L"Weiter", true, !pageProblem().empty());
        } else if (!running) {
            put(b.refresh, L"Aktualisieren", false, false); put(b.repair, L"Reparatur", false, false); put(b.advanced, L"Windows-Setup", false, false);
            put(b.install, erasesDisk() ? L"Löschen und installieren" : (review ? L"Jetzt installieren" : L"Installieren"), true, selectedTarget < 0, erasesDisk());
        } else {
            put(b.advanced, L"Details", false, false, false, detailsSide());
            if (finished || stoppedByProblem()) put(b.install, success ? L"Jetzt neu starten" : L"PC neu starten", true, false);
        }
    }
}
void positionControls() {
    RECT r;
    GetClientRect(win, &r);
    auto b = buttonLayout(r.right, r.bottom);
    auto place = [](HWND control, const RECT& at, int inset = 0) {
        MoveWindow(control, at.left, at.top, at.right - at.left - inset, at.bottom - at.top, TRUE);
    };
    bool asking = naming && !running;
    // The fields end a little before the line, otherwise they cut off the glow at its end.
    const int glow = 44;
    place(nameEdit, nameRect(r.right, r.bottom), glow); place(pcEdit, nameRect(r.right, r.bottom), glow);
    place(passEdit, nameRect(r.right, r.bottom), glow); place(repeatEdit, nameRect(r.right, r.bottom, 1), glow);
    ShowWindow(nameEdit, asking && naming == 1 ? SW_SHOW : SW_HIDE);
    for (HWND edit : {passEdit, repeatEdit}) ShowWindow(edit, asking && naming == 2 ? SW_SHOW : SW_HIDE);
    ShowWindow(pcEdit, asking && naming == 3 ? SW_SHOW : SW_HIDE);
    SetWindowTextW(btnRefresh, asking ? (naming == 5 && backup && backup->state == 3 ? L"Abbrechen" : L"Zurück") : L"Aktualisieren");
    place(btnRefresh, b.refresh); place(btnAdvanced, b.advanced);
    place(btnRepair, b.repair); place(btnInstall, b.install);
    ShowWindow(btnAdvanced, asking ? SW_HIDE : SW_SHOW);

    if (!running) {
        ShowWindow(btnInstall, SW_SHOW);
        ShowWindow(btnRefresh, SW_SHOW);
        ShowWindow(btnRepair, asking ? SW_HIDE : SW_SHOW);
    } else {
        ShowScrollBar(win, SB_VERT, FALSE);
        ShowWindow(btnRefresh, SW_HIDE);
        ShowWindow(btnRepair, SW_HIDE);
        SetWindowTextW(btnAdvanced, L"Details");
        if (finished || stoppedByProblem()) {
            SetWindowTextW(btnInstall, restarting ? L"Wird neu gestartet …" : (success ? L"Jetzt neu starten" : L"PC neu starten"));
            EnableWindow(btnInstall, !restarting);
            ShowWindow(btnInstall, SW_SHOW);
        } else {
            ShowWindow(btnInstall, SW_HIDE);
        }
    }
}

LRESULT CALLBACK windowProc(HWND h, UINT m, WPARAM wp, LPARAM lp) {
    switch (m) {
    case WM_CREATE: {
        win = h;
        SetTimer(h, 1, 66, nullptr); // ~15 FPS: calm motion, leaves the CPU to Windows Setup

        // The text fields come first, so the Tab key visits them before the buttons.
        HFONT hFont = CreateFontW(-34, 0, 0, 0, FW_LIGHT, FALSE, FALSE, FALSE, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, lightFont());
        auto field = [&](int id, DWORD style, int limit) {
            HWND edit = CreateWindowExW(0, L"EDIT", L"", WS_CHILD | WS_TABSTOP | ES_AUTOHSCROLL | style, 0, 0, 0, 0, h, (HMENU)(INT_PTR)id, nullptr, nullptr);
            SendMessageW(edit, WM_SETFONT, (WPARAM)hFont, TRUE);
            SendMessageW(edit, EM_SETMARGINS, EC_LEFTMARGIN | EC_RIGHTMARGIN, 0);
            SendMessageW(edit, EM_SETLIMITTEXT, limit, 0);
            return edit;
        };
        nameEdit = field(104, 0, 20); passEdit = field(106, ES_PASSWORD, 64); repeatEdit = field(107, ES_PASSWORD, 64); pcEdit = field(108, 0, 15);
        for (HWND edit : {passEdit, repeatEdit}) SendMessageW(edit, EM_SETPASSWORDCHAR, 0x25CF, 0);

        // Custom Buttons (Owner-drawn for sleek dark theme)
        btnInstall = CreateWindowW(L"BUTTON", L"Installieren", WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_OWNERDRAW, 0, 0, 0, 0, h, (HMENU)101, nullptr, nullptr);
        btnRefresh = CreateWindowW(L"BUTTON", L"Aktualisieren", WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_OWNERDRAW, 0, 0, 0, 0, h, (HMENU)102, nullptr, nullptr);
        btnAdvanced = CreateWindowW(L"BUTTON", L"Windows-Setup", WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_OWNERDRAW, 0, 0, 0, 0, h, (HMENU)103, nullptr, nullptr);
        btnRepair = CreateWindowW(L"BUTTON", L"Reparatur", WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_OWNERDRAW, 0, 0, 0, 0, h, (HMENU)105, nullptr, nullptr);
        EnableWindow(btnInstall, FALSE);
        EnableWindow(btnRefresh, FALSE);
        EnableWindow(btnAdvanced, FALSE);
        EnableWindow(btnRepair, FALSE);

        HANDLE initThread = CreateThread(nullptr, 0, initializeWorker, nullptr, 0, nullptr);
        if (initThread) CloseHandle(initThread);
        return 0;
    }

    case WM_APP + 1:
        ready = true;
        enumerateTargets();
        appChoices = preview ? parseApps(R"([{"Name":"VLC"},{"Name":"Free Download Manager"},{"Name":"Steam"},{"Name":"Epic Games Launcher"},{"Name":"Ubisoft Connect"},{"Name":"Discord"},{"Name":"Windhawk"},{"Name":"StartAllBack"},{"Name":"NVIDIA App"},{"Name":"EA App"},{"Name":"Battle.net"}])")
                             : parseApps(readStr(media + L"sources\\$OEM$\\$1\\CustomSetup\\Apps.json"));
        EnableWindow(btnRefresh, TRUE);
        EnableWindow(btnAdvanced, TRUE);
        EnableWindow(btnRepair, TRUE);
        setReview(false);
        InvalidateRect(h, nullptr, FALSE);
        return 0;

    case WM_APP + 3: // the files are counted or saved
        if (naming == 5 && !running) {
            // Nothing to save on this disk: no question about it.
            if (backup->state == 2 && !backup->files && !backup->locked) { setReview(true); SetFocus(h); }
            else { EnableWindow(btnInstall, pageProblem().empty()); positionControls(); }
        }
        InvalidateRect(h, nullptr, FALSE);
        return 0;

    case WM_APP + 2: {
        auto sample=(SetupProgress::Sample*)lp;
        if(running&&!finished){
            // Three looks in a row, so a text that only passes by never stops the display.
            const bool before=stoppedByProblem();
            if(sample->problem.empty()){if(problemSamples>0)problemSamples--;if(!problemSamples)setupProblem.clear();}
            else{problemSamples=std::min(3,problemSamples+1);if(problemSamples==3)setupProblem=sample->problem;}
            if(before!=stoppedByProblem()&&!restarting){positionControls();}
            if(sample->phase>reportedPhase||(sample->phase==reportedPhase&&sample->percent>reportedPercent))progressChanged=GetTickCount64();
            if(sample->setupWindow){setupWindowSeen=true;missingSetupSamples=0;}else missingSetupSamples++;
            if(sample->phase>=reportedPhase&&sample->phase>=0){
                if(sample->phase>reportedPhase){reportedPhase=sample->phase;reportedPercent=sample->percent;}
                else if(sample->percent>=0&&(reportedPercent<0||sample->percent>=reportedPercent))reportedPercent=sample->percent;
                if(!sample->label.empty())reportedStepText=sample->label;
                progressUpdated=GetTickCount64();
            } else if(reportedPhase<0&&sample->percent>=0){
                reportedPercent=sample->percent;progressUpdated=GetTickCount64();
            }
        }
        delete sample;InvalidateRect(h,nullptr,FALSE);return 0;
    }
    case WM_SIZE:
        if (!running && !naming) scrollList(scrollOffset);
        positionControls();
        InvalidateRect(h, nullptr, FALSE);
        return 0;

    case WM_ERASEBKGND:
        return 1; // Prevent flicker; double-buffered in WM_PAINT

    case WM_MOUSEWHEEL:
        if (!running && !naming) scrollList(scrollOffset - (short)HIWORD(wp) / WHEEL_DELTA * kItemPitch * 2);
        return 0;
    case WM_VSCROLL: {
        if (running || naming) return 0;
        SCROLLINFO si = {sizeof(si), SIF_ALL}; GetScrollInfo(h, SB_VERT, &si);
        int next = scrollOffset;
        switch (LOWORD(wp)) {
        case SB_LINEUP: next -= kItemPitch; break;
        case SB_LINEDOWN: next += kItemPitch; break;
        case SB_PAGEUP: next -= listViewportHeight(); break;
        case SB_PAGEDOWN: next += listViewportHeight(); break;
        case SB_THUMBTRACK: case SB_THUMBPOSITION: next = si.nTrackPos; break;
        case SB_TOP: next = 0; break;
        case SB_BOTTOM: next = si.nMax; break;
        }
        scrollList(next); return 0;
    }
    case WM_KEYDOWN:
        if (!running && naming >= 4 && rowCount()) {
            const int rows = naming == 4 ? (rowCount() + 1) / 2 : rowCount(); int next = appFocus;
            if (wp == VK_UP) next--; else if (wp == VK_DOWN) next++; else if (wp == VK_LEFT) next -= rows; else if (wp == VK_RIGHT) next += rows;
            else if (wp == VK_SPACE) { chooseRow(appFocus); return 0; }
            else break;
            if (next >= 0 && next < rowCount()) appFocus = next;
            SetFocus(h); InvalidateRect(h, nullptr, FALSE); return 0;
        }
        if (!running && !naming && ready) {
            int next = selectedTarget;
            if (wp == VK_UP) --next;
            else if (wp == VK_DOWN) ++next;
            else if (wp == VK_HOME) next = 0;
            else if (wp == VK_END) next = (int)targets.size()-1;
            else if (wp == VK_PRIOR) next -= std::max(1, listViewportHeight()/kItemPitch);
            else if (wp == VK_NEXT) next += std::max(1, listViewportHeight()/kItemPitch);
            else break;
            selectTarget(next); return 0;
        }
        break;

    case WM_CTLCOLOREDIT: {
        HDC dc = (HDC)wp;
        SetTextColor(dc, RGB(241, 238, 230));
        SetBkColor(dc, RGB(12, 12, 14));
        static HBRUSH b = CreateSolidBrush(RGB(12, 12, 14));
        return (LRESULT)b;
    }

    case WM_DRAWITEM: {
        auto* dis = (DRAWITEMSTRUCT*)lp;
        Graphics g(dis->hDC);
        g.Clear(cBgBottom); // An anti-aliased fill would leave stale half-pixels at the edges.
        g.SetSmoothingMode(SmoothingModeAntiAlias);
        g.SetPixelOffsetMode(PixelOffsetModeHalf);
        g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
        RectF r((float)dis->rcItem.left, (float)dis->rcItem.top, (float)(dis->rcItem.right - dis->rcItem.left), (float)(dis->rcItem.bottom - dis->rcItem.top));
        wchar_t text[128] = {};
        GetWindowTextW(dis->hwndItem, text, 128);
        drawButton(g, r, text, dis->CtlID == 101, (dis->itemState & ODS_DISABLED) != 0,
                   (dis->itemState & ODS_SELECTED) != 0, (dis->itemState & ODS_FOCUS) && !(dis->itemState & ODS_NOFOCUSRECT),
                   dis->CtlID == 101 && erasesDisk(), dis->CtlID == 103 ? detailsSide() : StringAlignmentNear);
        return TRUE;
    }

    case WM_LBUTTONDOWN: {
        if (!running && !naming) {
            int hit = targetAt((short)LOWORD(lp), (short)HIWORD(lp));
            if (hit >= 0) { selectTarget(hit); SetFocus(h); }
        } else if (!running && naming >= 4) {
            int row = rowAt((short)LOWORD(lp), (short)HIWORD(lp));
            if (row >= 0) { SetFocus(h); chooseRow(row); }
        }
        return 0;
    }

    case WM_MOUSEMOVE: {
        if (!running && !naming) {
            int hit = targetAt((short)LOWORD(lp), (short)HIWORD(lp));
            if (hit != hoveredTarget) { hoveredTarget = hit; InvalidateRect(h, nullptr, FALSE); }
        } else if (!running && naming >= 4) {
            int row = rowAt((short)LOWORD(lp), (short)HIWORD(lp));
            if (row != hoveredRow) { hoveredRow = row; InvalidateRect(h, nullptr, FALSE); }
        }
        return 0;
    }

    case WM_COMMAND: {
        WORD id = LOWORD(wp);

        if (id == 104 || (id >= 106 && id <= 108)) { // the text fields
            if (HIWORD(wp) == EN_CHANGE && naming) EnableWindow(btnInstall, pageProblem().empty());
            InvalidateRect(h, nullptr, FALSE);
            return 0;
        }
        // Enter presses the focused button. Without one it only ever moves forward to the
        // name or the warning, so a held key can never confirm erasing a disk.
        if (id == IDOK && lp == 0) {
            HWND focus = GetFocus();
            if (naming == 2 && focus == passEdit && GetWindowTextLengthW(passEdit) && !GetWindowTextLengthW(repeatEdit)) { SetFocus(repeatEdit); return 0; }
            if (focus == btnInstall || focus == btnRefresh || focus == btnAdvanced || focus == btnRepair) {
                if (review && focus == btnInstall) return 0; // erasing needs a click or the space bar
                if (IsWindowEnabled(focus)) SendMessageW(h, WM_COMMAND, GetDlgCtrlID(focus), (LPARAM)focus);
            } else if (!review && (!running || finished) && IsWindowEnabled(btnInstall)) SendMessageW(h, WM_COMMAND, 101, (LPARAM)btnInstall);
            return 0;
        }
        if (id == IDCANCEL && lp == 0) { if (review) setNaming(lastPage()); else if (naming) SendMessageW(h, WM_COMMAND, 102, 0); return 0; }

        // Install button
        if (id == 101) {
            if (finished || stoppedByProblem()) {
                if (preview) { DestroyWindow(h); return 0; }
                restarting = true;
                positionControls();
                statusText = L"Windows wird neu gestartet";
                detailText = L"Bitte den Computer eingeschaltet lassen.";
                InvalidateRect(h, nullptr, FALSE);
                HANDLE thread = CreateThread(nullptr, 0, rebootWorker, nullptr, 0, nullptr);
                if (thread) CloseHandle(thread);
                return 0;
            }
            if (running || selectedTarget < 0) return 0;

            // First the three questions, then a second, explicit confirmation for disks and partitions.
            if (naming) {
                if (!pageProblem().empty()) return 0;
                if (naming == 1) { userName = typedName(); SetWindowTextW(nameEdit, userName.c_str()); }
                if (naming == 2) userPassword = typed(passEdit, L"", false);
                if (naming == 3) { pcName = typed(pcEdit, L""); SetWindowTextW(pcEdit, pcName.c_str()); }
                if (naming == 5 && backup->state == 2 && backupChoice < (int)backup->places.size()) { startBackup(); EnableWindow(btnInstall, pageProblem().empty()); positionControls(); }
                else if (naming < (wholeDiskChosen() ? 5 : 4)) setNaming(naming + 1);
                else { setReview(true); SetFocus(h); }
            }
            else if (!review) setNaming(1);
            else startSetup();
            InvalidateRect(h, nullptr, FALSE);
        }

        // Refresh button
        if (id == 102 && naming) {
            // During the copy the button reads "Abbrechen" and returns to the choice of the drive.
            if (naming == 5 && backup && backup->state == 3) { stopBackup(); EnableWindow(btnInstall, FALSE); positionControls(); InvalidateRect(h, nullptr, FALSE); return 0; }
            if (naming == 5 && backup && backup->state == 1) { backup->cancel = true; backup.reset(); }
            setNaming(naming - 1); return 0;
        }
        if (id == 102 && !running) {
            enumerateTargets();
            setReview(false);
            InvalidateRect(h, nullptr, FALSE);
        }

        // Advanced Options button
        if (id == 103) {
            if (running) {
                restartAt = 0; // reading the details stops the countdown
                showWindowsDetails();
            } else if (preview) {
                MessageBoxW(h, L"Vorschau: Keine echten Aktionen.", L"Vorschau", MB_OK);
            } else {
                if (MessageBoxW(h, L"Möchtest du das klassische Windows-Setup öffnen?",
                                L"Windows-Setup", MB_YESNO | MB_ICONQUESTION) == IDYES) {
                    childProcess = launchProcess(media + L"sources\\setup.exe", L"/unattend:\"" + media + L"Autounattend.xml\" /noreboot");
                    if (childProcess) {
                        reportedPercent=-1; reportedPhase=-1; reportedStepText.clear(); progressUpdated=0;
                        setupProblem.clear();problemSamples=0;progressChanged=GetTickCount64();
                        childExitPending=false;childExitCode=STILL_ACTIVE;childExitAt=0;setupWindowSeen=false;missingSetupSamples=0;
                        SetupProgress::start(win,GetProcessId(childProcess));
                        running = true;
                        review = false;
                        statusText = L"Windows Setup ist geöffnet";
                        detailText = L"Wähle im klassischen Setup das Laufwerk. Über die Schaltfläche oben rechts kehrst du jederzeit zurück.";
                        positionControls();
                        showWindowsDetails();
                    }
                }
            }
        }

        // Repair button
        if (id == 105) {
            if (preview) {
                MessageBoxW(h, L"Vorschau: Keine echten Aktionen.", L"Vorschau", MB_OK);
            } else {
                if (MessageBoxW(h, L"Möchtest du die Eingabeaufforderung für Reparatur-Tools (diskpart, sfc, etc.) öffnen?",
                                L"Erweiterte Reparatur", MB_YESNO | MB_ICONQUESTION) == IDYES) {
                    launchProcess(L"X:\\Windows\\System32\\cmd.exe", L"", false);
                }
            }
        }
        return 0;
    }

    case WM_TIMER: {
        ticks++;
        if (running && !finished) {
            // Check if process finished
            if (childProcess && WaitForSingleObject(childProcess, 0) == WAIT_OBJECT_0) {
                GetExitCodeProcess(childProcess, &childExitCode);
                CloseHandle(childProcess);
                childProcess = nullptr;
                childExitPending=true;childExitAt=GetTickCount64();
            }
            // setup.exe can finish before a detached SetupHost closes its final
            // two phases. Keep observing that window before declaring success.
            bool setupReallyDone=childExitPending && (childExitCode!=0 ||
                (setupWindowSeen && missingSetupSamples>=3) ||
                (!setupWindowSeen && GetTickCount64()-childExitAt>=10000));
            if(setupReallyDone){
                SetupProgress::stopped=true;
                finished = true;
                success = (childExitCode == 0);
                if (success && !preview) restartAt = GetTickCount64() + 15000;
                if(success){reportedPhase=4;reportedPercent=100;reportedStepText=L"Aktion wird abgeschlossen";}
                statusText = success ? L"Installation erfolgreich abgeschlossen!" : L"Setup benötigt Aufmerksamkeit (Code " + num(childExitCode) + L")";
                detailText = success ? L"Die erste Phase ist fertig. Mit Jetzt neu starten wird Windows weiter eingerichtet." : L"Fehlerprotokolle unter X:\\Windows\\Panther einsehen.";
                positionControls();
                if(returnWin)ShowWindow(returnWin,SW_HIDE);
                ShowWindow(h, SW_RESTORE);
                SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
            }
        }
        if (restartAt && finished && success && !restarting && GetTickCount64() >= restartAt) {
            restartAt = 0;
            SendMessageW(h, WM_COMMAND, 101, 0);
        }
        InvalidateRect(h, nullptr, FALSE);
        return 0;
    }

    case WM_PAINT: {
        PAINTSTRUCT ps;
        HDC screen = BeginPaint(h, &ps);
        RECT r; GetClientRect(h, &r);

        // Double Buffering
        HDC memDC = CreateCompatibleDC(screen);
        HBITMAP memBmp = CreateCompatibleBitmap(screen, r.right, r.bottom);
        auto oldBmp = SelectObject(memDC, memBmp);

        Graphics g(memDC);
        renderSetupView(g, r.right, r.bottom);

        BitBlt(screen, 0, 0, r.right, r.bottom, memDC, 0, 0, SRCCOPY);
        SelectObject(memDC, oldBmp);
        DeleteObject(memBmp);
        DeleteDC(memDC);

        EndPaint(h, &ps);
        return 0;
    }

    case WM_CLOSE: {
        if (running && !preview) {
            showWindowsDetails();
            return 0;
        }
        if (preview) {
            DestroyWindow(h);
            return 0;
        }
        if (MessageBoxW(h, L"Setup beenden und Computer herunterfahren?", L"Crystal OS 11 Setup", MB_YESNO | MB_ICONQUESTION) == IDYES) {
            HANDLE p = launchProcess(L"X:\\Windows\\System32\\wpeutil.exe", L"shutdown", true);
            if (p) CloseHandle(p);
        }
        return 0;
    }

    case WM_DESTROY:
        SetupProgress::stopped=true;
        if(returnWin&&IsWindow(returnWin)){DestroyWindow(returnWin);returnWin=nullptr;}
        PostQuitMessage(0);
        return 0;
    }

    return DefWindowProcW(h, m, wp, lp);
}

// Function to save bitmap to PNG using GDI+
bool saveToPng(Bitmap* bmp, const std::wstring& path) {
    CLSID clsidPng;
    UINT num = 0, size = 0;
    GetImageEncodersSize(&num, &size);
    if (size == 0) return false;
    auto* pImageCodecInfo = (ImageCodecInfo*)(malloc(size));
    if (!pImageCodecInfo) return false;
    GetImageEncoders(num, size, pImageCodecInfo);
    bool found = false;
    for (UINT j = 0; j < num; ++j) {
        if (wcscmp(pImageCodecInfo[j].MimeType, L"image/png") == 0) {
            clsidPng = pImageCodecInfo[j].Clsid;
            found = true;
            break;
        }
    }
    free(pImageCodecInfo);
    if (!found) return false;
    return bmp->Save(path.c_str(), &clsidPng, nullptr) == Ok;
}

std::atomic<int> probePercent{-2};
std::atomic<int> probePhase{-2};
DWORD WINAPI probeProgress(void* parameter) {
    CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    auto client=SetupProgress::connect();
    auto sample=SetupProgress::readWindow(client,(HWND)parameter,true);
    probePercent=sample.percent;probePhase=sample.phase;
    if(client)client->Release();CoUninitialize();return 0;
}
int WINAPI wWinMain(HINSTANCE hInstance, HINSTANCE, LPWSTR lpCmdLine, int) {
    appInstance = hInstance;
    GdiplusStartupInput gdiplusStartupInput;
    GdiplusStartup(&gdiplusToken, &gdiplusStartupInput, nullptr);

    std::wstring cmd = lpCmdLine ? lpCmdLine : L"";

    // 1. Self-Test
    if (cmd.find(L"--self-test") != std::string::npos) {
        Target t = { 0, 0, 512LL * 1024 * 1024 * 1024, 0, L"Test SSD", L"NVMe", L"", L"", 0, {}, 0, false };
        std::string source = readStr(L"Build\\Autounattend.xml"), xml = applyUserName(source, L"Jörg Müller");
        bool ok = !source.empty() && xml.find("<Username>J\xC3\xB6rg M\xC3\xBCller</Username>") != std::string::npos &&
                  xml.find("<Name>J\xC3\xB6rg M\xC3\xBCller</Name>") != std::string::npos && xml.find(">admin<") == std::string::npos;
        for (auto good : {L"Max", L"admin", L"Anna-Lena", L"Max 2", L"O'Neil", L"Zoë"}) ok = nameProblem(good).empty() && ok;
        for (auto bad : {L"", L"a/b", L"a:b", L"Max.", L"GAST", L"Administrator", L"con", L"LPT1", L"100%", L"abcdefghijklmnopqrstu"})
            ok = !nameProblem(bad).empty() && applyUserName(source, bad).empty() && ok;
        // Password and PC name: valid, invalid and left empty.
        std::string full = applyAccount(source, L"Max", L"Geheim<&>1", L"CRYSTAL-PC"), plain = applyAccount(source, L"Max", L"", L"");
        ok = plain == applyUserName(source, L"Max") && plain.find("<LogonCount>999<") != std::string::npos && ok;
        ok = full.find("<Password><Value></Value>") == std::string::npos && full.find("<Value>Geheim&lt;&amp;&gt;1</Value>") != std::string::npos && ok;
        ok = full.find("<LogonCount>1<") != std::string::npos && full.find("<ComputerName>CRYSTAL-PC<") != std::string::npos && ok;
        for (auto good : {L"PC", L"Max-PC", L"PC2026", L"abcdefghijklmno"}) ok = pcProblem(good, L"Max").empty() && ok;
        for (auto bad : {L"max", L"-PC", L"PC-", L"123", L"Mein PC", L"Büro", L"abcdefghijklmnop"}) ok = !pcProblem(bad, L"Max").empty() && applyAccount(source, L"Max", L"", bad).empty() && ok;
        ok = passwordProblem(L"", L"").empty() && !passwordProblem(L"a", L"b").empty() && !passwordProblem(L"a", L"").empty() && !passwordProblem(L" a", L" a").empty() && ok;
        auto entries = windowsEntries("\r\nWindows-Start-Manager\r\n---\r\nBezeichner {9dea862c-5cdd-4e70-acc1-f32b344d4795}\r\npath \\EFI\\bootmgfw.efi\r\n\r\n"
            "Windows-Startladeprogramm\r\n---\r\nBezeichner {11111111-2222-3333-4444-555555555555}\r\npath \\windows\\system32\\winload.efi\r\ninherit {6efb52bf-1766-41db-a6b3-0ee5eff72bd7}\r\n\r\n"
            "Windows-Startladeprogramm\r\n---\r\nBezeichner {66666666-2222-3333-4444-555555555555}\r\npath \\windows\\system32\\winload.exe");
        ok = entries.size() == 2 && entries[0] == "{11111111-2222-3333-4444-555555555555}" && entries[1] == "{66666666-2222-3333-4444-555555555555}" && windowsEntries("").empty() && ok;
        ok = writeStr(L"Build\\ModernSetup\\Test-Account.xml", generateAnswerXml(full, t, true)) && ok;
        ok = writeStr(L"Build\\ModernSetup\\Test-UEFI.xml", generateAnswerXml(xml, t, true)) && ok;
        ok = writeStr(L"Build\\ModernSetup\\Test-BIOS.xml", generateAnswerXml(xml, t, false)) && ok;
        t.part = 3;
        t.isPartition = true;
        ok = writeStr(L"Build\\ModernSetup\\Test-Existing.xml", generateAnswerXml(xml, t, true)) && ok;
        GdiplusShutdown(gdiplusToken);
        return ok ? 0 : 2;
    }

    // Copies one folder with the code of the backup, for tests: --backup-test <source>|<target>
    if (cmd.rfind(L"--backup-test ", 0) == 0) {
        std::wstring rest = trimmed(cmd.substr(14)); size_t cut = rest.find(L'|');
        if (cut == std::wstring::npos) return 2;
        BackupJob job; job.sources.push_back({L"\\\\?\\" + rest.substr(0, cut), L"Test\\Ordner"});
        walkFolder(job, job.sources[0].first, L"");
        const bool ok = copyAll(job, rest.substr(cut + 1));
        writeStr(rest.substr(cut + 1) + L"\\Ergebnis.txt", std::to_string(job.files) + " " + std::to_string(job.bytes) + " " + std::to_string(job.copiedFiles) + " " + std::to_string(job.copiedBytes) + " " + std::to_string(job.failed));
        GdiplusShutdown(gdiplusToken);
        return ok ? 0 : 5;
    }

    // 2. Headless Screenshot Capture
    if (cmd.find(L"--capture-disk") != std::string::npos || cmd.find(L"--capture-progress") != std::string::npos) {
        preview = true;
        enumerateTargets();
        int w = cmd.find(L"--small") != std::wstring::npos ? 1024 : 1200, h = w == 1024 ? 768 : 800;
        bool saved = false;
        {
            Bitmap bmp(w, h, PixelFormat32bppARGB);
            if (cmd.find(L"--capture-disk") != std::string::npos) {
                running = false; ready = true; selectedTarget = 0;
                review = cmd.find(L"--review") < cmd.find(L"--capture-disk");
                naming = cmd.find(L"--name") < cmd.find(L"--capture-disk") ? 1 : 0;
                if (cmd.find(L"--password") < cmd.find(L"--capture-disk")) naming = 2;
                if (cmd.find(L"--pcname") < cmd.find(L"--capture-disk")) naming = 3;
                if (review || naming) { userName = L"Max"; userPassword = L"geheim123"; pcName = L"CRYSTAL-PC"; }
                if (cmd.find(L"--badname") < cmd.find(L"--capture-disk")) { naming = 1; userName = L"Max/Mia"; }
                auto flag = [&](const wchar_t* name) { return cmd.find(name) < cmd.find(L"--capture-disk"); };
                if (flag(L"--apps")) { naming = 4; appChoices = parseApps(readStr(L"Build\\Apps.json")); if (appChoices.size() > 8) appChoices[4].on = appChoices[8].on = false; }
                if (flag(L"--backup") || flag(L"--saving") || flag(L"--saved")) { sampleBackup(); backupChoice = 0; naming = review ? 0 : 5; }
                if (flag(L"--saving")) { backup->state = 3; backup->copiedFiles = 5210; backup->copiedBytes = 37ULL << 30; }
                if (flag(L"--saved")) { backup->folder = L"E:\\CrystalOS-Sicherung 2026-12-26 15-30-00"; backup->copiedFiles = 12837; backup->failed = 3; backup->state = 4; }
                { Graphics g(&bmp); renderSetupView(g, w, h); }
                size_t p = cmd.find(L"--capture-disk");
                std::wstring outPath;
                if (p + 14 < cmd.length()) outPath = cmd.substr(p + 14);
                while (!outPath.empty() && outPath.front() == L' ') outPath.erase(outPath.begin());
                while (!outPath.empty() && outPath.back() == L' ') outPath.pop_back();
                if (outPath.size() >= 2 && outPath.front() == L'\"' && outPath.back() == L'\"') outPath = outPath.substr(1, outPath.size() - 2);
                if (outPath.empty()) outPath = L"Build\\ModernSetup\\Vorschau-Disk.png";
                saved = saveToPng(&bmp, outPath);
            } else if (cmd.find(L"--capture-progress") != std::string::npos) {
                running = true; selectedTarget = 0;
                statusText = L"Windows 11 wird installiert";
                detailText = L"Dateien werden übertragen und eingerichtet. Ihr PC startet danach neu.";
                ticks = 45;
                // The capture is a deterministic design preview. Production values
                // and step names are supplied by the UI Automation text reader.
                reportedPercent = 42;
                reportedPhase = 1;
                if (cmd.find(L"--unknown") < cmd.find(L"--capture-progress")) { reportedPercent = -1; reportedPhase = -1; }
                if (cmd.find(L"--done") < cmd.find(L"--capture-progress")) finished = success = true;
                if (cmd.find(L"--failed") < cmd.find(L"--capture-progress")) { finished = true; statusText = L"Setup benötigt Aufmerksamkeit (Code 1)"; }
                if (cmd.find(L"--problem") < cmd.find(L"--capture-progress")) setupProblem = SetupProgress::problemInText(L"Windows 11 kann auf diesem PC nicht ausgeführt werden.\r\nDieser PC erfüllt nicht die Mindestanforderungen für die Installation dieser Windows-Version.");
                reportedStepText = L"Dateien werden für die Installation vorbereitet";
                progressUpdated = GetTickCount64();
                { Graphics g(&bmp); renderSetupView(g, w, h); }
                size_t p = cmd.find(L"--capture-progress");
                std::wstring outPath;
                if (p + 18 < cmd.length()) outPath = cmd.substr(p + 18);
                while (!outPath.empty() && outPath.front() == L' ') outPath.erase(outPath.begin());
                while (!outPath.empty() && outPath.back() == L' ') outPath.pop_back();
                if (outPath.size() >= 2 && outPath.front() == L'\"' && outPath.back() == L'\"') outPath = outPath.substr(1, outPath.size() - 2);
                if (outPath.empty()) outPath = L"Build\\ModernSetup\\Vorschau-Progress.png";
                saved = saveToPng(&bmp, outPath);
            }
        }
        GdiplusShutdown(gdiplusToken);
        return saved ? 0 : 4;
    }

    preview = (cmd.find(L"--preview") != std::string::npos || cmd.find(L"--ui-self-test") != std::string::npos);
    if (!preview && !isWinPE()) {
        MessageBoxW(nullptr, L"Dieses Setup läuft im Windows-Installationssystem (WinPE).\nFür eine sichere Vorschau auf dem Desktop: --preview verwenden.", L"Crystal OS 11 Setup", MB_ICONINFORMATION);
        GdiplusShutdown(gdiplusToken);
        return 2;
    }

    SetProcessDPIAware();
    WNDCLASSW wc = {};
    wc.lpfnWndProc = windowProc;
    wc.hInstance = hInstance;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    wc.lpszClassName = L"DarkCrystalSetup";
    RegisterClassW(&wc);

    WNDCLASSW returnClass = {};
    returnClass.lpfnWndProc = returnWindowProc;
    returnClass.hInstance = hInstance;
    returnClass.hCursor = LoadCursor(nullptr, IDC_HAND);
    returnClass.lpszClassName = L"CrystalReturn";
    returnClass.style = CS_DROPSHADOW;
    RegisterClassW(&returnClass);

    int w = preview ? 1100 : GetSystemMetrics(SM_CXSCREEN);
    int h = preview ? 740 : GetSystemMetrics(SM_CYSCREEN);

    HWND window = CreateWindowExW(
        0, wc.lpszClassName, L"Crystal OS 11 Setup",
        preview ? (WS_OVERLAPPEDWINDOW | WS_VSCROLL | WS_CLIPCHILDREN) : (WS_POPUP | WS_VSCROLL | WS_CLIPCHILDREN),
        preview ? 80 : 0, preview ? 60 : 0, w, h,
        nullptr, nullptr, hInstance, nullptr
    );

    if (cmd.find(L"--ui-self-test") != std::wstring::npos) {
        // Hidden preview window only: no WinPE calls, disks or installers.
        ULONGLONG deadline=GetTickCount64()+5000;
        while(!ready && GetTickCount64()<deadline){
            MSG msg;while(PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)){TranslateMessage(&msg);DispatchMessageW(&msg);}Sleep(10);
        }
        bool ok=ready&&!targets.empty();
        {   // Buttons must get the full width of the layout, or their words are cut off.
            RECT area={};GetClientRect(window,&area);auto b=buttonLayout(area.right,area.bottom);
            auto fits=[](HWND control,const RECT& at){RECT c={};GetClientRect(control,&c);return c.right==at.right-at.left;};
            ok=ok&&fits(btnRefresh,b.refresh)&&fits(btnRepair,b.repair)&&fits(btnAdvanced,b.advanced)&&fits(btnInstall,b.install);
        }
        RECT area={};GetClientRect(window,&area);
        if(ok){
            // Disk and partition must both stop at the confirmation step first.
            for(int index=0;index<2;index++){
                selectTarget(index);SetWindowTextW(nameEdit,index?L"Max":L"");SendMessageW(window,WM_COMMAND,101,0);
                ok=naming && !review && !running && ok;
                if(index==0){
                    // Neither the button nor Enter may pass an empty or invalid name.
                    ok=!IsWindowEnabled(btnInstall) && ok;SendMessageW(window,WM_COMMAND,101,0);SendMessageW(window,WM_COMMAND,IDOK,0);ok=naming && ok;
                    SetWindowTextW(nameEdit,L"a/b");ok=!IsWindowEnabled(btnInstall) && ok;
                    SendMessageW(window,WM_COMMAND,102,0);ok=!naming && !review && ok;
                    SendMessageW(window,WM_COMMAND,101,0);SetWindowTextW(nameEdit,L" Max ");ok=IsWindowEnabled(btnInstall) && ok;
                }
                SendMessageW(window,WM_COMMAND,101,0);ok=userName==L"Max" && naming==2 && ok;
                if(index==0){
                    // Different passwords stop here, equal ones go on.
                    SetWindowTextW(passEdit,L"geheim");ok=!IsWindowEnabled(btnInstall) && ok;SetWindowTextW(repeatEdit,L"gehein");SendMessageW(window,WM_COMMAND,101,0);ok=naming==2 && ok;
                    SetWindowTextW(repeatEdit,L"geheim");
                }else{SetWindowTextW(passEdit,L"");SetWindowTextW(repeatEdit,L"");}
                SendMessageW(window,WM_COMMAND,101,0);ok=naming==3 && userPassword==(index?L"":L"geheim") && ok;
                if(index==0){SetWindowTextW(pcEdit,L"MAX");SendMessageW(window,WM_COMMAND,101,0);ok=naming==3 && ok;SendMessageW(window,WM_COMMAND,102,0);ok=naming==2 && ok;SendMessageW(window,WM_COMMAND,101,0);}
                SetWindowTextW(pcEdit,index?L"":L"MAX-PC");SendMessageW(window,WM_COMMAND,101,0);ok=pcName==(index?L"":L"MAX-PC") && naming==4 && !review && ok;
                // Programs: switch one off, all off, all on again and leave one out.
                ok=appChoices.size()==11 && rowCount()==12 && IsWindowEnabled(btnInstall) && ok;
                if(index==0){SendMessageW(window,WM_KEYDOWN,VK_DOWN,0);SendMessageW(window,WM_KEYDOWN,VK_SPACE,0);ok=skipList()=="Free Download Manager\r\n" && ok;
                    chooseRow(11);ok=std::none_of(appChoices.begin(),appChoices.end(),[](const AppChoice& a){return a.on;}) && ok;chooseRow(11);ok=skipList().empty() && ok;
                    RECT cell=rowRect(8,area.right,area.bottom);SendMessageW(window,WM_LBUTTONDOWN,0,MAKELPARAM(cell.left+20,cell.top+10));ok=skipList()=="NVIDIA App\r\n" && ok;}
                SendMessageW(window,WM_COMMAND,101,0);
                if(index==0){
                    // Own files: a choice is needed, a full drive is refused, a saved disk is not saved twice.
                    ok=naming==5 && !review && !IsWindowEnabled(btnInstall) && ok;chooseRow(1);ok=backupChoice==-1 && !IsWindowEnabled(btnInstall) && ok;
                    SendMessageW(window,WM_COMMAND,101,0);ok=naming==5 && ok;chooseRow(0);SendMessageW(window,WM_COMMAND,101,0);ok=naming==5 && backup->state==4 && ok;
                    SendMessageW(window,WM_COMMAND,102,0);ok=naming==4 && ok;SendMessageW(window,WM_COMMAND,101,0);ok=naming==5 && backup->state==4 && ok;SendMessageW(window,WM_COMMAND,101,0);
                }
                ok=review && naming==0 && ok;
                // Enter must never confirm the warning.
                SendMessageW(window,WM_COMMAND,IDOK,0);
                ok=review && !running && targets[index].isPartition==(index==1) && ok;
                selectTarget(index);ok=!review && ok;
            }
            Target sample=targets[0];while(targets.size()<30)targets.push_back(sample);
            SendMessageW(window,WM_KEYDOWN,VK_END,0);
            ok=selectedTarget==29 && scrollOffset>0 && ok;
            SendMessageW(window,WM_KEYDOWN,VK_HOME,0);
            ok=selectedTarget==0 && scrollOffset<=12 && ok;
            SendMessageW(window,WM_VSCROLL,SB_BOTTOM,0);
            ok=scrollOffset==listScrollMaximum(30,listViewportHeight()) && ok;
            SendMessageW(window,WM_MOUSEWHEEL,MAKEWPARAM(0,WHEEL_DELTA),0);
            ok=scrollOffset<listScrollMaximum(30,listViewportHeight()) && ok;
            INITCOMMONCONTROLSEX controls={sizeof(controls),ICC_PROGRESS_CLASS};InitCommonControlsEx(&controls);
            HWND bar=CreateWindowW(PROGRESS_CLASSW,L"Progress test",WS_CHILD|WS_VISIBLE,0,0,100,20,window,nullptr,hInstance,nullptr);
            SendMessageW(bar,PBM_SETRANGE32,0,100);SendMessageW(bar,PBM_SETPOS,37,0);
            HWND setupText=CreateWindowW(L"STATIC",L"Dateien werden für die Installation vorbereitet (37%)",WS_CHILD|WS_VISIBLE,0,25,500,20,window,nullptr,hInstance,nullptr);
            HANDLE testThread=CreateThread(nullptr,0,probeProgress,setupText,0,nullptr);
            deadline=GetTickCount64()+10000;
            while(probePercent==-2&&GetTickCount64()<deadline){MSG msg;while(PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)){TranslateMessage(&msg);DispatchMessageW(&msg);}Sleep(10);}
            if(testThread)CloseHandle(testThread);
            ok=probePercent==37 && probePhase==1 && SetupProgress::phaseInText(L"Dateien werden für die Installation vorbereitet (37%)")==1 &&
               SetupProgress::percentInText(L"Dateien werden für die Installation vorbereitet (37%)")==37 &&
               SetupProgress::percent(74,0,200)==37 && SetupProgress::percent(5,10,100)==-1 && ok;
            running=true;finished=false;SetupProgress::Sample* progressSample=new SetupProgress::Sample{37,1,L"Dateien werden für die Installation vorbereitet",true};
            SendMessageW(window,WM_APP+2,0,(LPARAM)progressSample);ok=reportedPercent==37 && reportedPhase==1 && ok;
            SetupProgress::Sample* later=new SetupProgress::Sample{52,3,L"Updates werden installiert",true};
            SendMessageW(window,WM_APP+2,0,(LPARAM)later);
            SetupProgress::Sample* stale=new SetupProgress::Sample{99,1,L"Dateien werden für die Installation vorbereitet",true};
            SendMessageW(window,WM_APP+2,0,(LPARAM)stale);
            ok=reportedPercent==52 && reportedPhase==3 && ok;
            SetupProgress::Sample* finalPhase=new SetupProgress::Sample{-1,4,L"Aktion wird abgeschlossen",true};
            SendMessageW(window,WM_APP+2,0,(LPARAM)finalPhase);
            ok=reportedPercent==-1 && reportedPhase==4 && ok;
            // A message of Windows Setup is shown after three looks and disappears together with its cause.
            ok=SetupProgress::problemInText(L"Windows-Dateien werden kopiert (30%)").empty() && SetupProgress::problemInText(L"Windows 11 kann auf diesem PC\r\nnicht ausgeführt werden")==L"Windows 11 kann auf diesem PC nicht ausgeführt werden" && ok;
            for(int i=0;i<3;i++){ok=!stoppedByProblem() && ok;SendMessageW(window,WM_APP+2,0,(LPARAM)new SetupProgress::Sample{-1,-1,L"",true,L"Windows 11 kann auf diesem PC nicht ausgeführt werden."});}
            ok=stoppedByProblem() && (GetWindowLongW(btnInstall,GWL_STYLE)&WS_VISIBLE) && ok;
            for(int i=0;i<3;i++)SendMessageW(window,WM_APP+2,0,(LPARAM)new SetupProgress::Sample{-1,4,L"",true,L""});
            ok=!stoppedByProblem() && !(GetWindowLongW(btnInstall,GWL_STYLE)&WS_VISIBLE) && ok;
            SendMessageW(window,WM_COMMAND,103,0);
            ok=returnWin&&IsWindowVisible(returnWin)&&!IsWindowVisible(window)&&ok;
            SendMessageW(returnWin,WM_LBUTTONUP,0,0);
            ok=IsWindowVisible(window)&&!IsWindowVisible(returnWin)&&ok;
            DestroyWindow(setupText);DestroyWindow(bar);
            // A finished setup must not be finished again by every timer tick.
            running=true;finished=true;success=false;childExitPending=true;childExitCode=1;statusText=L"unchanged";
            SendMessageW(window,WM_TIMER,1,0);ok=statusText==L"unchanged" && ok;
            positionControls();
            SendMessageW(window,WM_COMMAND,101,0);
            ok=!IsWindow(window) && ok; // Preview restart closes the window, even after failure.
        }
        if(IsWindow(window))DestroyWindow(window);
        writeStr(L"Build\\ModernSetup\\UI-Test.txt",ok?"PASS: user name, password, PC name, program and backup steps, message of Windows Setup, keyboard, scrollbar, mouse wheel, Windows-details return overlay, restart after failure, Windows Setup text progress, monotonic late phases (updates and finishing), range fallback and shared display value.":"FAIL");
        writeStr(L"Build\\ModernSetup\\Progress-Test.txt",std::to_string(probePercent.load()));
        GdiplusShutdown(gdiplusToken);return ok?0:3;
    }
    ShowWindow(window, SW_SHOW);
    UpdateWindow(window);

    MSG msg;
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) {
        if (msg.message == WM_KEYDOWN && !running && naming >= 4 &&
            (msg.wParam == VK_UP || msg.wParam == VK_DOWN || msg.wParam == VK_LEFT || msg.wParam == VK_RIGHT || (msg.wParam == VK_SPACE && GetFocus() == window))) {
            SendMessageW(window, WM_KEYDOWN, msg.wParam, msg.lParam);
            continue;
        }
        if (msg.message == WM_KEYDOWN && !running && !naming &&
            (msg.wParam == VK_UP || msg.wParam == VK_DOWN || msg.wParam == VK_HOME ||
             msg.wParam == VK_END || msg.wParam == VK_PRIOR || msg.wParam == VK_NEXT)) {
            SendMessageW(window, WM_KEYDOWN, msg.wParam, msg.lParam);
            continue;
        }
        if (!IsDialogMessageW(window, &msg)) {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }

    GdiplusShutdown(gdiplusToken);
    return 0;
}
