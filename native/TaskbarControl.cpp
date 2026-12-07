#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <objbase.h>
#include <windows.ui.xaml.h>
#include <xamlom.h>
#include <iostream>
#include <cwchar>
#include <iterator>
#include "TaskbarProtocol.h"

static DWORD ExplorerTaskbarPid() {
    HWND tray=FindWindowW(L"Shell_TrayWnd",nullptr);
    HWND shell=GetShellWindow();
    DWORD pid=0, shellPid=0;
    if(tray) GetWindowThreadProcessId(tray,&pid);
    if(shell) GetWindowThreadProcessId(shell,&shellPid);
    if(!pid || pid!=shellPid) return 0;
    EventHandle process(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid));
    if(!process) return 0;
    wchar_t image[32768], windows[MAX_PATH];
    DWORD length=static_cast<DWORD>(std::size(image));
    if(!QueryFullProcessImageNameW(process.value,0,image,&length)) return 0;
    UINT n=GetWindowsDirectoryW(windows,MAX_PATH);
    if(!n || n>=MAX_PATH) return 0;
    std::wstring expected=std::wstring(windows)+L"\\explorer.exe";
    return _wcsicmp(image,expected.c_str())==0?pid:0;
}
static std::wstring PluginPath() {
    wchar_t path[32768];
    DWORD size=GetModuleFileNameW(nullptr,path,static_cast<DWORD>(std::size(path)));
    if(!size || size>=std::size(path)) return L"";
    std::wstring value(path,size);
    auto slash=value.find_last_of(L"\\/");
    return slash==std::wstring::npos?L"":value.substr(0,slash+1)+L"TaskbarTap.dll";
}
static bool WaitFor(HANDLE handle,DWORD duration) {
    return handle && WaitForSingleObject(handle,duration)==WAIT_OBJECT_0;
}
int wmain(int argc,wchar_t** argv) {
    if(argc!=2 || (wcscmp(argv[1],L"enable") && wcscmp(argv[1],L"disable") && wcscmp(argv[1],L"status"))) {
        std::wcout<<L"Usage: TaskbarControl.exe enable | disable | status\n"; return 2;
    }
    HRESULT com=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    if(FAILED(com)) {std::wcerr<<L"COM initialization failed.\n";return 14;}
    struct ComScope {~ComScope(){CoUninitialize();}} comScope;
    const DWORD pid=ExplorerTaskbarPid();
    if(!pid) {std::wcerr<<L"No matching Windows Explorer taskbar was found. Nothing changed.\n";return 3;}
    auto event=[&](const wchar_t* name){return EventName(pid,name);};
    EventHandle lock(CreateMutexW(nullptr,FALSE,event(L"control").c_str()));
    DWORD acquired=lock?WaitForSingleObject(lock.value,0):WAIT_FAILED;
    if(acquired!=WAIT_OBJECT_0&&acquired!=WAIT_ABANDONED) {
        std::wcerr<<L"Another taskbar operation is in progress.\n";return 4;
    }
    struct Unlock {HANDLE h;~Unlock(){ReleaseMutex(h);}} unlock{lock.value};
    EventHandle existing(OpenEventW(SYNCHRONIZE|EVENT_MODIFY_STATE,FALSE,event(L"ready").c_str()));
    bool attached=existing.signaled();
    const bool enable=wcscmp(argv[1],L"enable")==0;
    const bool disable=wcscmp(argv[1],L"disable")==0;
    if(!enable && !existing) {
        std::wcout<<L"Native taskbar engine is not attached.\n";return 0;
    }
    if(enable && existing && !attached) {
        std::wcerr<<L"A prior connection has not finished. Do not attach again. Restart Explorer manually if needed.\n";return 5;
    }
    EventHandle ready(CreateEventW(nullptr,TRUE,FALSE,event(L"ready").c_str()));
    EventHandle enabled(CreateEventW(nullptr,TRUE,FALSE,event(L"enabled").c_str()));
    EventHandle applied(CreateEventW(nullptr,TRUE,FALSE,event(L"applied").c_str()));
    EventHandle restored(CreateEventW(nullptr,TRUE,TRUE,event(L"restored").c_str()));
    if(!ready||!enabled||!applied||!restored) {std::wcerr<<L"Cannot open taskbar session.\n";return 6;}
    if(disable) {
        ResetEvent(enabled.value);
        if(WaitFor(restored.value,5000)) {std::wcout<<L"Taskbar style restored. The diagnostic session can remain loaded until Explorer exits.\n";return 0;}
        std::wcerr<<L"Restore was requested, but not confirmed. Save your work and restart Explorer manually if necessary.\n";return 7;
    }
    if(!enable) {
        std::wcout<<L"Explorer PID: "<<pid<<L"\nEnabled: "<<enabled.signaled()<<L"\nBackground match applied: "<<applied.signaled()<<L"\nRestored: "<<restored.signaled()<<L"\n";return 0;
    }
    if(!attached) {
        auto path=PluginPath();
        if(path.empty() || GetFileAttributesW(path.c_str())==INVALID_FILE_ATTRIBUTES) {
            std::wcerr<<L"Missing TaskbarTap.dll. Run Build-Taskbar.cmd first.\n";return 8;
        }
        HMODULE xaml=LoadLibraryExW(L"Windows.UI.Xaml.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
        if(!xaml) {std::wcerr<<L"Windows XAML is unavailable.\n";return 9;}
        auto initialize=reinterpret_cast<decltype(&InitializeXamlDiagnosticsEx)>(GetProcAddress(xaml,"InitializeXamlDiagnosticsEx"));
        if(!initialize) {FreeLibrary(xaml);std::wcerr<<L"XAML Diagnostics is unavailable.\n";return 10;}
        SetEvent(enabled.value);
        std::wcout<<L"Connecting to the actual Windows taskbar (Explorer PID "<<pid<<L")...\n";
        HRESULT hr=initialize(L"VisualDiagConnection1",pid,nullptr,path.c_str(),TaskbarTapId,nullptr);
        FreeLibrary(xaml);
        if(FAILED(hr)) {
            ResetEvent(enabled.value);
            std::wcerr<<L"XAML Diagnostics refused the connection: 0x"<<std::hex<<static_cast<unsigned long>(hr)<<L"\n";
            return 11;
        }
        if(!WaitFor(ready.value,6000)) {
            ResetEvent(enabled.value);
            std::wcerr<<L"The native session did not report readiness. Nothing will be intentionally left enabled.\n";return 12;
        }
    }
    if(!enabled.signaled()) {ResetEvent(applied.value);SetEvent(enabled.value);}
    if(WaitFor(applied.value,6000)) {std::wcout<<L"Native taskbar background matched and styled successfully.\n";return 0;}
    ResetEvent(enabled.value);
    WaitFor(restored.value,3000);
    std::wcerr<<L"No supported taskbar background was found on this build. The style has been disabled.\n";
    return 13;
}
