#pragma once
#include <windows.h>
#include <string>

// One fixed CLSID and a process-scoped session; not an arbitrary DLL loader.
inline constexpr GUID TaskbarTapId =
    {0x5fd4c8ae,0xdbb4,0x48ef,{0x95,0x5e,0x91,0x42,0x90,0xa1,0x7c,0x29}};
inline std::wstring EventName(DWORD pid,const wchar_t* suffix) {
    return L"Local\\UpyayTaskbar-" + std::to_wstring(pid) + L"-" + suffix;
}
struct EventHandle {
    HANDLE value{};
    EventHandle()=default;
    explicit EventHandle(HANDLE h):value(h){}
    ~EventHandle(){if(value)CloseHandle(value);}
    EventHandle(EventHandle const&)=delete;
    EventHandle& operator=(EventHandle const&)=delete;
    bool signaled() const {return value&&WaitForSingleObject(value,0)==WAIT_OBJECT_0;}
    explicit operator bool() const {return value!=nullptr;}
};
