#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <unknwn.h>
#include <ocidl.h>
#include <objbase.h>
#include <windows.ui.xaml.h>
#include <xamlom.h>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Shapes.h>
#include <atomic>
#include <map>
#include <mutex>
#include <memory>
#include <vector>
#include <string>
#include <chrono>
#include "TaskbarProtocol.h"

namespace Xaml=winrt::Windows::UI::Xaml;
namespace Controls=winrt::Windows::UI::Xaml::Controls;
namespace Media=winrt::Windows::UI::Xaml::Media;
namespace Shapes=winrt::Windows::UI::Xaml::Shapes;
namespace Foundation=winrt::Windows::Foundation;

static constexpr winrt::Windows::UI::Color Black{255,11,11,11};
static constexpr winrt::Windows::UI::Color Stroke{255,49,49,49};
static constexpr winrt::Windows::UI::Color White{255,240,240,240};
static Media::SolidColorBrush Brush(winrt::Windows::UI::Color color){return Media::SolidColorBrush(color);}

struct Signals {
    EventHandle ready,enabled,applied,restored;
    std::mutex countGuard;
    unsigned changed=0;
    Signals():
        ready(OpenEventW(EVENT_MODIFY_STATE|SYNCHRONIZE,FALSE,EventName(GetCurrentProcessId(),L"ready").c_str())),
        enabled(OpenEventW(EVENT_MODIFY_STATE|SYNCHRONIZE,FALSE,EventName(GetCurrentProcessId(),L"enabled").c_str())),
        applied(OpenEventW(EVENT_MODIFY_STATE|SYNCHRONIZE,FALSE,EventName(GetCurrentProcessId(),L"applied").c_str())),
        restored(OpenEventW(EVENT_MODIFY_STATE|SYNCHRONIZE,FALSE,EventName(GetCurrentProcessId(),L"restored").c_str())) {}
    bool valid()const{return ready&&enabled&&applied&&restored;}
    void OnChanged() {std::lock_guard<std::mutex> lock(countGuard); ++changed;ResetEvent(restored.value);}
    void OnRestored() {std::lock_guard<std::mutex> lock(countGuard);if(changed&&!--changed){ResetEvent(applied.value);SetEvent(restored.value);}}
};
enum class Role {None,BackgroundGrid,BackgroundFill,BackgroundStroke,AppBorder,RunningIndicator};
struct SavedProperty {
    Xaml::DependencyProperty property{nullptr};
    Foundation::IInspectable old{nullptr};
};
struct Target {
    winrt::weak_ref<Xaml::DependencyObject> element;
    Role role=Role::None;
    std::vector<SavedProperty> saved;
    bool removed=false;
};

static std::wstring TypeName(Xaml::DependencyObject const& e) {
    return e?std::wstring(winrt::get_class_name(e).c_str()):L"";
}
static Xaml::DependencyObject Parent(Xaml::DependencyObject const& e) {
    return e?Media::VisualTreeHelper::GetParent(e):nullptr;
}
static bool HasAncestor(Xaml::DependencyObject e,const wchar_t* name) {
    for(int i=0;e&&i<16;i++,e=Parent(e)) if(TypeName(e)==name)return true;
    return false;
}
static Role FindRole(Xaml::DependencyObject const& e) {
    auto f=e.try_as<Xaml::FrameworkElement>();
    if(!f)return Role::None;
    std::wstring name(f.Name().c_str());
    auto parent=Parent(e);
    // Only named or narrowly scoped real taskbar controls, never File Explorer views.
    if(e.try_as<Controls::Grid>()&&TypeName(parent)==L"Taskbar.TaskbarBackground"&&
        HasAncestor(parent,L"Taskbar.TaskbarFrame"))return Role::BackgroundGrid;
    if(!HasAncestor(e,L"Taskbar.TaskbarFrame"))return Role::None;
    if(e.try_as<Shapes::Rectangle>()&&HasAncestor(parent,L"Taskbar.TaskbarBackground")) {
        if(name==L"BackgroundFill")return Role::BackgroundFill;
        if(name==L"BackgroundStroke")return Role::BackgroundStroke;
    }
    if(e.try_as<Controls::Border>()&&name==L"BackgroundElement"&&
        (HasAncestor(parent,L"Taskbar.TaskListButtonPanel")||HasAncestor(parent,L"Taskbar.TaskListLabeledButtonPanel")||
        HasAncestor(parent,L"Taskbar.TaskListButton")))return Role::AppBorder;
    if(e.try_as<Shapes::Rectangle>()&&name==L"RunningIndicator")return Role::RunningIndicator;
    return Role::None;
}
static bool Set(Target& target,Xaml::DependencyObject const& element,
    Xaml::DependencyProperty const& property,Foundation::IInspectable const& value) {
    try {
        target.saved.push_back({property,element.ReadLocalValue(property)});
        try {element.SetValue(property,value);}
        catch(...) {target.saved.pop_back();return false;}
        return true;
    } catch(...) {return false;}
}
static bool ParentBackgroundIsBlack(Xaml::DependencyObject const& element) {
    try {
        auto grid=Parent(element).try_as<Controls::Grid>();
        if(!grid)return false;
        auto brush=grid.Background().try_as<Media::SolidColorBrush>();
        if(!brush)return false;
        auto color=brush.Color();return color.A==Black.A&&color.R==Black.R&&color.G==Black.G&&color.B==Black.B;
    }catch(...){return false;}
}

struct UiState:std::enable_shared_from_this<UiState> {
    std::shared_ptr<Signals> signals;
    std::map<InstanceHandle,Target> targets;
    struct Mutation {InstanceHandle handle;Target target;bool remove;};
    std::vector<Mutation> pending;
    Xaml::DispatcherTimer timer{nullptr};
    explicit UiState(std::shared_ptr<Signals> const& s):signals(s){}
    void Start() {
        timer=Xaml::DispatcherTimer();
        timer.Interval(std::chrono::milliseconds(600));
        std::weak_ptr<UiState> weak=shared_from_this();
        timer.Tick([weak](auto const&,auto const&){
            if(auto self=weak.lock())try {self->Tick();}catch(...){}
        });
        timer.Start();
    }
    void Apply(Target& t) {
        if(t.removed||!t.saved.empty()||!signals->enabled.signaled())return;
        auto element=t.element.get();if(!element)return;
        bool background=false;
        try {
            switch(t.role) {
                case Role::BackgroundGrid:
                    background=Set(t,element,Controls::Panel::BackgroundProperty(),Brush(Black));
                    if(background) {
                        Set(t,element,Controls::Grid::CornerRadiusProperty(),winrt::box_value(Xaml::CornerRadius{14,14,14,14}));
                        Set(t,element,Controls::Grid::BorderBrushProperty(),Brush(Stroke));
                        Set(t,element,Controls::Grid::BorderThicknessProperty(),winrt::box_value(Xaml::Thickness{1,1,1,1}));
                        Set(t,element,Xaml::FrameworkElement::MarginProperty(),winrt::box_value(Xaml::Thickness{6,2,6,2}));
                    }
                    break;
                case Role::BackgroundFill:
                    if(ParentBackgroundIsBlack(element))Set(t,element,Shapes::Shape::FillProperty(),Brush({0,0,0,0}));
                    break;
                case Role::BackgroundStroke:
                    if(ParentBackgroundIsBlack(element))Set(t,element,Xaml::UIElement::VisibilityProperty(),winrt::box_value(Xaml::Visibility::Collapsed));
                    break;
                case Role::AppBorder:
                    Set(t,element,Controls::Border::CornerRadiusProperty(),winrt::box_value(Xaml::CornerRadius{10,10,10,10}));
                    break;
                case Role::RunningIndicator:
                    Set(t,element,Shapes::Shape::FillProperty(),Brush(White));
                    Set(t,element,Xaml::FrameworkElement::HeightProperty(),winrt::box_value(2.0));
                    break;
                default:break;
            }
        }catch(...){}
        if(!t.saved.empty())signals->OnChanged();
        if(background)SetEvent(signals->applied.value);
    }
    bool Restore(Target& t) {
        if(t.saved.empty())return true;
        auto element=t.element.get();
        bool success=true;
        if(element) {
            // Restore only the properties we changed, in reverse order.
            for(auto i=t.saved.rbegin();i!=t.saved.rend();++i) {
                try {
                    if(i->old==Xaml::DependencyProperty::UnsetValue())element.ClearValue(i->property);
                    else element.SetValue(i->property,i->old);
                }catch(...){success=false;}
            }
        }
        if(success){t.saved.clear();signals->OnRestored();}
        return success;
    }
    void Tick() {
        // Property setters can synchronously emit tree events. Never let a callback
        // erase a target while its properties or the target map are being traversed.
        std::vector<Mutation> changes;changes.swap(pending);
        for(auto& mutation:changes) {
            auto it=targets.find(mutation.handle);
            if(mutation.remove) {
                if(it!=targets.end())it->second.removed=true;
            } else if(it==targets.end() && targets.size()<2048) {
                targets.emplace(mutation.handle,std::move(mutation.target));
            }
        }
        bool enabled=signals->enabled.signaled();
        if(enabled) {
            for(auto& pair:targets)if(pair.second.role==Role::BackgroundGrid)Apply(pair.second);
            for(auto& pair:targets)if(pair.second.role!=Role::BackgroundGrid)Apply(pair.second);
        }
        for(auto it=targets.begin();it!=targets.end();) {
            bool expired=!it->second.element.get();
            if(!enabled||expired||it->second.removed) {
                bool restored=Restore(it->second);
                if(restored&&(expired||it->second.removed)){it=targets.erase(it);continue;}
            }
            ++it;
        }
    }
    void Add(InstanceHandle handle,Xaml::DependencyObject const& element,Role role) {
        if(pending.size()<4096)pending.push_back({handle,Target{winrt::make_weak(element),role,{},false},false});
    }
    void Remove(InstanceHandle handle) {
        if(pending.size()<4096)pending.push_back({handle,Target{},true});
    }
};

class Tap final:public IObjectWithSite,public IVisualTreeServiceCallback {
    std::atomic<ULONG> refs{1};
    winrt::com_ptr<IUnknown> site;
    winrt::com_ptr<IXamlDiagnostics> diagnostics;
    winrt::com_ptr<IVisualTreeService> service;
    std::shared_ptr<Signals> signals;
    std::mutex guard;
    std::map<DWORD,std::shared_ptr<UiState>> threads;
    std::shared_ptr<UiState> State(bool create) {
        std::lock_guard<std::mutex> lock(guard);
        DWORD id=GetCurrentThreadId();
        auto it=threads.find(id);
        if(it!=threads.end())return it->second;
        if(!create||!signals||threads.size()>=8)return {};
        auto state=std::make_shared<UiState>(signals);
        state->Start();threads.emplace(id,state);return state;
    }
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id,void** out) override {
        if(!out)return E_POINTER;*out=nullptr;
        if(id==__uuidof(IUnknown)||id==__uuidof(IObjectWithSite))*out=static_cast<IObjectWithSite*>(this);
        else if(id==__uuidof(IVisualTreeServiceCallback))*out=static_cast<IVisualTreeServiceCallback*>(this);
        else return E_NOINTERFACE;
        AddRef();return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override{return ++refs;}
    ULONG STDMETHODCALLTYPE Release() override {ULONG n=--refs;if(!n)delete this;return n;}
    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* value) override {
        try {
            if(!value) {
                if(signals)ResetEvent(signals->enabled.value);
                // The session intentionally stays resident for this Explorer lifetime;
                // restore is done by the XAML UI timers, not from a foreign thread.
                return S_OK;
            }
            if(site)return E_UNEXPECTED;
            signals=std::make_shared<Signals>();
            if(!signals->valid())return E_ACCESSDENIED;
            site.copy_from(value);
            diagnostics=site.as<IXamlDiagnostics>();
            service=site.as<IVisualTreeService>();
            HRESULT hr=service->AdviseVisualTreeChange(static_cast<IVisualTreeServiceCallback*>(this));
            if(SUCCEEDED(hr)) {
                // Keep this bounded session alive so enable/disable can restore
                // without unloading native code from Explorer mid-callback.
                AddRef();
                SetEvent(signals->ready.value);
            }
            return hr;
        } catch(...){return winrt::to_hresult();}
    }
    HRESULT STDMETHODCALLTYPE GetSite(REFIID id,void** out) override {
        if(!out)return E_POINTER;*out=nullptr;
        return site?site->QueryInterface(id,out):E_FAIL;
    }
    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation,VisualElement element,VisualMutationType mutation) override {
        try {
            if(mutation==VisualMutationType::Remove) {
                if(auto state=State(false))state->Remove(element.Handle);
                return S_OK;
            }
            if(mutation!=VisualMutationType::Add||!diagnostics)return S_OK;
            Foundation::IInspectable object{nullptr};
            if(FAILED(diagnostics->GetIInspectableFromHandle(element.Handle,
                reinterpret_cast<::IInspectable**>(winrt::put_abi(object)))))return S_OK;
            auto dependency=object.try_as<Xaml::DependencyObject>();
            if(!dependency||!dependency.Dispatcher().HasThreadAccess())return S_OK;
            Role role=FindRole(dependency);
            if(role!=Role::None)if(auto state=State(true))state->Add(element.Handle,dependency,role);
        }catch(...){}
        return S_OK;
    }
};
class Factory final:public IClassFactory {
    std::atomic<ULONG> refs{1};
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id,void** out) override {
        if(!out)return E_POINTER;*out=nullptr;
        if(id!=__uuidof(IUnknown)&&id!=__uuidof(IClassFactory))return E_NOINTERFACE;
        *out=static_cast<IClassFactory*>(this);AddRef();return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override{return ++refs;}
    ULONG STDMETHODCALLTYPE Release() override{ULONG n=--refs;if(!n)delete this;return n;}
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer,REFIID id,void** out) override {
        if(!out)return E_POINTER;*out=nullptr;if(outer)return CLASS_E_NOAGGREGATION;
        try {auto tap=new Tap();HRESULT hr=tap->QueryInterface(id,out);tap->Release();return hr;}
        catch(...){return E_OUTOFMEMORY;}
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL) override{return S_OK;}
};
extern "C" __declspec(dllexport) HRESULT __stdcall DllGetClassObject(REFCLSID clsid,REFIID id,void** out) {
    if(!out)return E_POINTER;*out=nullptr;
    if(clsid!=TaskbarTapId)return CLASS_E_CLASSNOTAVAILABLE;
    try {auto f=new Factory();HRESULT hr=f->QueryInterface(id,out);f->Release();return hr;}
    catch(...){return E_OUTOFMEMORY;}
}
// No forced unload while Explorer still has registered diagnostic callbacks.
extern "C" __declspec(dllexport) HRESULT __stdcall DllCanUnloadNow(){return S_FALSE;}
