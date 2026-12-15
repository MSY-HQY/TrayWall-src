// twinject.cpp —— 把 tw_tap.dll 送进 explorer 的小工具（验证用；以后由 TrayWall 本体直接做）
// 做法跟 TB 一样：SetWindowsHookEx(WH_CALLWNDPROC) 钩住任务栏线程 + 给任务栏发一条空消息触发钩子。

#include <windows.h>
#include <cstdio>
#include <string>

static const wchar_t* READY_EVENT_NAME = L"TrayWallTap_Ready";

int wmain(int argc, wchar_t** argv)
{
    std::wstring dll;
    if (argc > 1)
    {
        dll = argv[1];
    }
    else
    {
        wchar_t self[MAX_PATH] = { 0 };
        GetModuleFileNameW(nullptr, self, MAX_PATH);
        std::wstring p(self);
        const size_t pos = p.find_last_of(L'\\');
        dll = (pos == std::wstring::npos ? std::wstring() : p.substr(0, pos + 1)) + L"tw_tap.dll";
    }

    HMODULE h = LoadLibraryW(dll.c_str());
    if (!h)
    {
        printf("LoadLibrary failed: %lu\n", GetLastError());
        return 1;
    }

    const auto proc = reinterpret_cast<HOOKPROC>(GetProcAddress(h, "TwHookProc"));
    if (!proc)
    {
        printf("TwHookProc not found\n");
        return 2;
    }

    HWND taskbar = FindWindowW(L"Shell_TrayWnd", nullptr);
    if (!taskbar)
    {
        printf("Shell_TrayWnd not found\n");
        return 3;
    }

    DWORD pid = 0;
    const DWORD tid = GetWindowThreadProcessId(taskbar, &pid);
    printf("taskbar hwnd=%p pid=%lu tid=%lu\n", static_cast<void*>(taskbar), pid, tid);

    // 先建好事件，DLL 里再 CreateEventW 会拿到同一个对象，避免竞态
    HANDLE ev = CreateEventW(nullptr, TRUE, FALSE, READY_EVENT_NAME);
    if (!ev)
    {
        printf("CreateEvent failed: %lu\n", GetLastError());
        return 4;
    }
    ResetEvent(ev);

    const HHOOK hook = SetWindowsHookExW(WH_CALLWNDPROC, proc, h, tid);
    if (!hook)
    {
        printf("SetWindowsHookEx failed: %lu\n", GetLastError());
        return 5;
    }

    PostMessageW(taskbar, WM_NULL, 0, 0);

    const DWORD w = WaitForSingleObject(ev, 35000);
    printf("ready wait=%lu (0=ok, 258=timeout)\n", w);

    UnhookWindowsHookEx(hook);
    return w == WAIT_OBJECT_0 ? 0 : 6;
}
