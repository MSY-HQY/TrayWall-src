// twtap.cpp —— TrayWall 的任务栏外观注入件（自己的实现）
// 机制参考 TranslucentTB 的 ExplorerTAP（GPLv3）：钩子把 DLL 钉进 explorer，
// 再用 XAML Diagnostics 找到任务栏里名为 BackgroundFill 的 Rectangle 换掉它的 Fill。
// 本文件只做：换 brush、存原 brush、退出/还原。别的 hook 一律不装。

#include <windows.h>
#include <ocidl.h>
#include <combaseapi.h>
#include <xamlOM.h>

#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Shapes.h>

#include <chrono>
#include <cstdio>
#include <cstring>
#include <ctime>
#include <map>
#include <string>
#include <string_view>
#include <thread>

namespace wux = winrt::Windows::UI::Xaml;
namespace wuxm = winrt::Windows::UI::Xaml::Media;
namespace wuxs = winrt::Windows::UI::Xaml::Shapes;

// 我们自己的 CLSID（不是 TB 的）
static const GUID CLSID_TwTapSite =
    { 0x8e7b2c41, 0x5d3a, 0x4f6e, { 0x9c, 0x2b, 0x7a, 0x1d, 0x0e, 0x3f, 0x5b, 0x64 } };

static const wchar_t* READY_EVENT_NAME = L"TrayWallTap_Ready";

static HMODULE g_hModule = nullptr;
static HANDLE g_readyEvent = nullptr;
static winrt::com_ptr<IXamlDiagnostics> g_diag;
static winrt::com_ptr<IVisualTreeServiceCallback2> g_watcher;
static winrt::Windows::System::DispatcherQueueTimer g_timer{ nullptr };

struct ShapeEntry
{
    wuxs::Shape shape{ nullptr };
    wuxm::Brush originalFill{ nullptr };
    InstanceHandle shapeHandle = 0;
    wuxs::Shape border{ nullptr };
    wuxm::Brush originalBorderFill{ nullptr };
    InstanceHandle borderHandle = 0;
};

// key = TaskbarFrame 的 InstanceHandle
static std::map<InstanceHandle, ShapeEntry> g_entries;

static int g_lastStyle = -1;
static unsigned g_lastColor = 0;
static int g_lastLine = -1;
static int g_hbTick = 0;
static bool g_dirty = true;

static std::wstring ModulePath()
{
    wchar_t buf[MAX_PATH] = { 0 };
    GetModuleFileNameW(g_hModule, buf, MAX_PATH);
    return std::wstring(buf);
}

static std::wstring DirOf(const std::wstring& p)
{
    const size_t pos = p.find_last_of(L'\\');
    return pos == std::wstring::npos ? std::wstring() : p.substr(0, pos + 1);
}

static std::wstring LogPath() { return DirOf(ModulePath()) + L"tw_tap.log"; }
static std::wstring StylePath() { return DirOf(ModulePath()) + L"tw_style.txt"; }
static std::wstring HeartbeatPath() { return DirOf(ModulePath()) + L"tw_tap.alive"; }

static void Log(const char* msg)
{
    SYSTEMTIME st{};
    GetLocalTime(&st);
    char line[512];
    snprintf(line, sizeof(line), "%02d:%02d:%02d [t%lu] %s\r\n",
             st.wHour, st.wMinute, st.wSecond, GetCurrentThreadId(), msg);
    FILE* f = _wfopen(LogPath().c_str(), L"ab");
    if (f)
    {
        fwrite(line, 1, strlen(line), f);
        fclose(f);
    }
}

static void LogHr(const char* what, HRESULT hr)
{
    char buf[256];
    snprintf(buf, sizeof(buf), "%s hr=0x%08X", what, static_cast<unsigned>(hr));
    Log(buf);
}

static winrt::Windows::Foundation::IInspectable FromHandle(InstanceHandle handle)
{
    winrt::Windows::Foundation::IInspectable obj{ nullptr };
    winrt::check_hresult(g_diag->GetIInspectableFromHandle(
        handle, reinterpret_cast<::IInspectable**>(winrt::put_abi(obj))));
    return obj;
}

static wux::FrameworkElement FindParent(std::wstring_view name, wux::FrameworkElement element)
{
    const auto parent = wux::Media::VisualTreeHelper::GetParent(element).try_as<wux::FrameworkElement>();
    if (!parent)
    {
        return nullptr;
    }
    if (parent.Name() == name)
    {
        return parent;
    }
    return FindParent(name, parent);
}

static winrt::Windows::UI::Color ToColor(unsigned argb)
{
    return winrt::Windows::UI::Color{
        static_cast<uint8_t>((argb >> 24) & 0xFF),
        static_cast<uint8_t>((argb >> 16) & 0xFF),
        static_cast<uint8_t>((argb >> 8) & 0xFF),
        static_cast<uint8_t>(argb & 0xFF)
    };
}

// style: 0 还原 / 1 不透明纯色 / 2 全透明 / 3 亚克力
// line : 1 保留任务栏细线 / 0 隐藏细线（BackgroundStroke 改成全透明画刷）
static void ApplyAll(int style, unsigned argb, int line)
{
    int applied = 0;
    for (auto& kv : g_entries)
    {
        ShapeEntry& e = kv.second;
        if (!e.shape)
        {
            continue;
        }
        try
        {
            switch (style)
            {
            case 0:
                if (e.originalFill)
                {
                    e.shape.Fill(e.originalFill);
                }
                break;
            case 1:
            {
                wuxm::SolidColorBrush b;
                b.Color(ToColor(argb));
                e.shape.Fill(b);
                break;
            }
            case 2:
            {
                wuxm::SolidColorBrush b;
                b.Color(winrt::Windows::UI::Color{ 0, 0, 0, 0 });
                e.shape.Fill(b);
                break;
            }
            case 3:
            {
                wuxm::AcrylicBrush b;
                b.BackgroundSource(wuxm::AcrylicBackgroundSource::Backdrop);
                b.TintColor(ToColor(argb));
                e.shape.Fill(b);
                break;
            }
            default:
                break;
            }
            ++applied;
        }
        catch (...)
        {
            Log("apply: set Fill failed");
        }

        // 细线：只管 BackgroundStroke，背景不动
        try
        {
            if (e.border)
            {
                if (line == 0)
                {
                    wuxm::SolidColorBrush hidden;
                    hidden.Opacity(0);
                    e.border.Fill(hidden);
                }
                else if (e.originalBorderFill)
                {
                    e.border.Fill(e.originalBorderFill);
                }
            }
        }
        catch (...)
        {
            Log("apply: set border Fill failed");
        }
    }

    char msg[160];
    snprintf(msg, sizeof(msg), "apply style=%d color=0x%08X line=%d shapes=%d", style, argb, line, applied);
    Log(msg);
}

static void ReadDesired(int& style, unsigned& argb, int& line)
{
    style = 0;
    argb = 0x00202020;
    line = 1;
    FILE* f = _wfopen(StylePath().c_str(), L"rb");
    if (!f)
    {
        return;
    }
    char buf[512] = { 0 };
    const size_t n = fread(buf, 1, sizeof(buf) - 1, f);
    fclose(f);
    buf[n] = 0;

    const char* s = strstr(buf, "style=");
    if (s)
    {
        style = atoi(s + 6);
    }
    const char* c = strstr(buf, "color=");
    if (c)
    {
        argb = static_cast<unsigned>(strtoul(c + 6, nullptr, 0));
    }
    const char* l = strstr(buf, "line=");
    if (l)
    {
        line = atoi(l + 5);
    }
}

static void PollAndApply()
{
    // 心跳：让 TrayWall 知道注入件还活着（explorer 重启后 DLL 没了，靠这个发现并重新注入）
    if (++g_hbTick >= 4)
    {
        g_hbTick = 0;
        FILE* hb = _wfopen(HeartbeatPath().c_str(), L"wb");
        if (hb)
        {
            char buf[32];
            const int n = snprintf(buf, sizeof(buf), "%llu", static_cast<unsigned long long>(time(nullptr)));
            fwrite(buf, 1, n, hb);
            fclose(hb);
        }
    }

    int style = 0;
    unsigned argb = 0;
    int line = 1;
    ReadDesired(style, argb, line);
    if (!g_dirty && style == g_lastStyle && argb == g_lastColor && line == g_lastLine)
    {
        return;
    }
    g_lastStyle = style;
    g_lastColor = argb;
    g_lastLine = line;
    g_dirty = false;
    ApplyAll(style, argb, line);
}

static void StartTimer()
{
    const auto dq = winrt::Windows::System::DispatcherQueue::GetForCurrentThread();
    if (!dq)
    {
        Log("timer: no DispatcherQueue on this thread");
        return;
    }
    g_timer = dq.CreateTimer();
    g_timer.Interval(std::chrono::milliseconds(500));
    g_timer.Tick([](auto, auto) { PollAndApply(); });
    g_timer.Start();
    Log("timer started (500ms poll)");
}

struct TwWatcher : winrt::implements<TwWatcher, IVisualTreeServiceCallback2, winrt::non_agile>
{
    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation relation,
                                                 VisualElement element,
                                                 VisualMutationType mutationType) override
    {
        try
        {
            if (mutationType == Remove)
            {
                g_entries.erase(element.Handle);
                for (auto it = g_entries.begin(); it != g_entries.end();)
                {
                    if (it->second.shapeHandle == element.Handle || it->second.borderHandle == element.Handle)
                    {
                        it = g_entries.erase(it);
                    }
                    else
                    {
                        ++it;
                    }
                }
                return S_OK;
            }

            std::wstring type = element.Type ? std::wstring(element.Type, SysStringLen(element.Type)) : std::wstring();
            std::wstring name = element.Name ? std::wstring(element.Name, SysStringLen(element.Name)) : std::wstring();
            if (element.Type) SysFreeString(element.Type);
            if (element.Name) SysFreeString(element.Name);

            if (type != L"Windows.UI.Xaml.Shapes.Rectangle")
            {
                return S_OK;
            }
            const bool isFill = (name == L"BackgroundFill");
            const bool isStroke = (name == L"BackgroundStroke");
            if (!isFill && !isStroke)
            {
                return S_OK;
            }

            const auto parentObj = FromHandle(relation.Parent).try_as<wux::FrameworkElement>();
            if (!parentObj)
            {
                return S_OK;
            }
            const auto frame = FindParent(L"TaskbarFrame", parentObj);
            if (!frame)
            {
                return S_OK;
            }

            InstanceHandle frameHandle = 0;
            winrt::check_hresult(g_diag->GetHandleFromIInspectable(
                static_cast<::IInspectable*>(winrt::get_abi(frame)), &frameHandle));

            const auto shape = FromHandle(relation.Child).try_as<wuxs::Shape>();
            if (!shape)
            {
                return S_OK;
            }

            ShapeEntry& e = g_entries[frameHandle];
            if (isFill)
            {
                e.shape = shape;
                e.originalFill = shape.Fill();
                e.shapeHandle = element.Handle;
            }
            else
            {
                e.border = shape;
                e.originalBorderFill = shape.Fill();
                e.borderHandle = element.Handle;
            }
            g_dirty = true;

            char msg[160];
            snprintf(msg, sizeof(msg), "registered %s frame=%llu", isFill ? "BackgroundFill" : "BackgroundStroke",
                     static_cast<unsigned long long>(frameHandle));
            Log(msg);
        }
        catch (...)
        {
            Log("OnVisualTreeChange: exception");
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) noexcept override
    {
        return S_OK;
    }
};

struct TwSite : winrt::implements<TwSite, IObjectWithSite, winrt::non_agile>
{
    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* pUnkSite) override
    {
        try
        {
            if (!pUnkSite)
            {
                return S_OK;
            }

            winrt::com_ptr<IUnknown> site;
            site.copy_from(pUnkSite);
            g_diag = site.as<IXamlDiagnostics>();
            Log("SetSite: got IXamlDiagnostics");

            auto watcher = winrt::make_self<TwWatcher>();
            g_watcher = watcher.as<IVisualTreeServiceCallback2>();

            // 关键：AdviseVisualTreeChange 要在另一个线程里调（TB 源码注释：能解决挂起）
            std::thread([watcher]()
            {
                HRESULT hr = E_FAIL;
                try
                {
                    const auto svc = g_diag.as<IVisualTreeService3>();
                    hr = svc->AdviseVisualTreeChange(watcher.get());
                }
                catch (...)
                {
                    hr = winrt::to_hresult();
                }
                LogHr("AdviseVisualTreeChange", hr);
                if (g_readyEvent)
                {
                    SetEvent(g_readyEvent);
                }
            }).detach();

            StartTimer();
        }
        catch (...)
        {
            Log("SetSite: exception");
            if (g_readyEvent)
            {
                SetEvent(g_readyEvent);
            }
            return winrt::to_hresult();
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE GetSite(REFIID riid, void** ppvSite) noexcept override
    {
        return E_NOINTERFACE;
    }
};

struct TwFactory : winrt::implements<TwFactory, IClassFactory, winrt::non_agile>
{
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override
    {
        if (outer)
        {
            return CLASS_E_NOAGGREGATION;
        }
        *ppv = nullptr;
        Log("Factory::CreateInstance called");
        try
        {
            const HRESULT hr = winrt::make<TwSite>().as(riid, ppv);
            LogHr("Factory::CreateInstance as()", hr);
            return hr;
        }
        catch (...)
        {
            LogHr("Factory::CreateInstance exception", winrt::to_hresult());
            return winrt::to_hresult();
        }
    }

    HRESULT STDMETHODCALLTYPE LockServer(BOOL) override { return S_OK; }
};

extern "C"
{
    STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, void** ppv)
    {
        {
            char msg[128];
            snprintf(msg, sizeof(msg), "DllGetClassObject called clsid=%08lX-%04X", rclsid.Data1, rclsid.Data2);
            Log(msg);
        }
        if (rclsid != CLSID_TwTapSite)
        {
            Log("DllGetClassObject: wrong clsid -> CLASS_E_CLASSNOTAVAILABLE");
            return CLASS_E_CLASSNOTAVAILABLE;
        }
        *ppv = nullptr;
        try
        {
            const HRESULT hr = winrt::make<TwFactory>().as(riid, ppv);
            LogHr("DllGetClassObject: factory as()", hr);
            return hr;
        }
        catch (...)
        {
            LogHr("DllGetClassObject: exception", winrt::to_hresult());
            return winrt::to_hresult();
        }
    }

    STDAPI DllCanUnloadNow() { return S_FALSE; }

    // 注入用的占位钩子：唯一作用是让 Windows 把本 DLL 加载进 explorer
    __declspec(dllexport) LRESULT CALLBACK TwHookProc(int nCode, WPARAM wParam, LPARAM lParam)
    {
        return CallNextHookEx(nullptr, nCode, wParam, lParam);
    }
}

static DWORD WINAPI InstallThread(void*)
{
    const HMODULE wuxDll = LoadLibraryExW(L"Windows.UI.Xaml.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!wuxDll)
    {
        Log("Install: Windows.UI.Xaml.dll not found");
        if (g_readyEvent) SetEvent(g_readyEvent);
        return 1;
    }

    const auto ixde = reinterpret_cast<decltype(&InitializeXamlDiagnosticsEx)>(
        GetProcAddress(wuxDll, "InitializeXamlDiagnosticsEx"));
    if (!ixde)
    {
        Log("Install: no InitializeXamlDiagnosticsEx");
        if (g_readyEvent) SetEvent(g_readyEvent);
        return 2;
    }

    const std::wstring dllPath = ModulePath();
    const DWORD pid = GetCurrentProcessId();

    for (int attempt = 1; attempt <= 60; ++attempt)
    {
        // XAML Diagnostics 每线程只能初始化一次 → 每次换新线程 + 新连接名
        const std::wstring conn = L"VisualDiagConnection" + std::to_wstring(attempt);
        HRESULT hr = E_FAIL;
        std::thread([&hr, ixde, &conn, &dllPath, pid]()
        {
            hr = ixde(conn.c_str(), pid, nullptr, dllPath.c_str(), CLSID_TwTapSite, nullptr);
        }).join();

        char msg[128];
        snprintf(msg, sizeof(msg), "InitializeXamlDiagnosticsEx attempt=%d hr=0x%08X", attempt, static_cast<unsigned>(hr));
        Log(msg);

        if (SUCCEEDED(hr))
        {
            return 0;
        }
        Sleep(500);
    }

    if (g_readyEvent) SetEvent(g_readyEvent);
    return 3;
}

BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_hModule = hinst;
        DisableThreadLibraryCalls(hinst);

        wchar_t exe[MAX_PATH] = { 0 };
        GetModuleFileNameW(nullptr, exe, MAX_PATH);
        const std::wstring full(exe);
        const size_t pos = full.find_last_of(L'\\');
        const std::wstring base = pos == std::wstring::npos ? full : full.substr(pos + 1);

        if (_wcsicmp(base.c_str(), L"explorer.exe") == 0)
        {
            Log("DllMain: attached inside explorer.exe");
            g_readyEvent = CreateEventW(nullptr, TRUE, FALSE, READY_EVENT_NAME);
            HANDLE t = CreateThread(nullptr, 0, InstallThread, nullptr, 0, nullptr);
            if (t)
            {
                CloseHandle(t);
            }
        }
        else
        {
            Log("DllMain: attached outside explorer (ignored)");
        }
    }
    return TRUE;
}
