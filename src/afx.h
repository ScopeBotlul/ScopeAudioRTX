#pragma once
#include "v3.h"
#include <filesystem>
#include <vector>
#include <set>
#include <stdexcept>
#include <cwctype>
#include <cstdlib>

namespace scope {
namespace fs=std::filesystem;
using std::wstring;
enum class Stage : int { off, loading, ready, noSdk, noModel, loadDll, noApi, create,
    path, load, format, control, run, missingProfile, rate, exception, notActive };
struct Issue {Stage kind; int detail=0;};
inline wstring message(Stage status,int code) {
    wstring s;
    switch(status){
    case Stage::off: return L"Bypass  ·  Originalsignal";
    case Stage::loading: return L"Modell wird geladen  ·  Originalsignal";
    case Stage::ready:return L"KI aktiv";
    case Stage::noSdk:return L"NVIDIA Audio Effects SDK fehlt";
    case Stage::noModel:return L"48-kHz-Modell fehlt";
    case Stage::loadDll:s=L"NVIDIA DLL oder Abhängigkeit fehlt";break;
    case Stage::noApi:return L"Nicht kompatible NVIDIA-Version";
    case Stage::create:s=L"NVIDIA-Effekt nicht verfügbar";break;
    case Stage::path:s=L"Modellpfad ungültig";break;
    case Stage::load:s=L"GPU-Modell konnte nicht laden";break;
    case Stage::format:s=L"Modellformat passt nicht";break;
    case Stage::control:s=L"Regler vom SDK abgelehnt";break;
    case Stage::run:s=L"Fehler in der Audioverarbeitung";break;
    case Stage::missingProfile:return L"Studio-Voice-Profilmodell fehlt";
    case Stage::rate:return L"Bitte 48 kHz in Wave Link wählen";
    case Stage::notActive:return L"Warte auf Wave Link";
    default:return L"Laufzeitfehler";
    }
    return s+L" ("+std::to_wstring(code)+L")";
}
inline std::wstring lower(wstring s){for(auto&c:s)c=(wchar_t)towlower(c);return s;}
inline bool has(const wstring &s,const wchar_t *part){return s.find(part)!=wstring::npos;}
inline fs::path env(const wchar_t* name){
    wchar_t value[32768]{};auto n=GetEnvironmentVariableW(name,value,32768);
    return n && n<32768?fs::path(value):fs::path();
}
inline fs::path selectedRoot(){
    wchar_t value[32768]{}; DWORD n=sizeof(value);
    if(RegGetValueW(HKEY_CURRENT_USER,L"Software\\Scope Audio\\RTX",L"SdkRoot",
          RRF_RT_REG_SZ,nullptr,value,&n)==ERROR_SUCCESS)return fs::path(value);
    return {};
}
inline fs::path locate(){
#ifdef SCOPE_DIAGNOSTICS
    if(!env(L"SCOPE_DIAG_SDK").empty()){
        auto root=env(L"SCOPE_DIAG_SDK");
        if(root.filename()==L"bin" && fs::is_regular_file(root/L"NVAudioEffects.dll"))root=root.parent_path();
        if(fs::is_regular_file(root/L"bin"/L"NVAudioEffects.dll")||fs::is_regular_file(root/L"NVAudioEffects.dll"))return root;
        throw Issue{Stage::noSdk};
    }
#endif
    auto pf=env(L"ProgramFiles")/L"NVIDIA Corporation";
    for(auto root:{selectedRoot(),env(L"AFX_SDK_ROOT"),env(L"NVAFX_SDK_PATH"),
                pf/L"NVIDIA Audio Effects SDK",pf/L"NVIDIA Audio Effects",pf/L"Audio Effects SDK"}){
        if(!root.is_absolute()||root==root.root_path())continue;
        if(root.filename()==L"bin" && fs::is_regular_file(root/L"NVAudioEffects.dll"))root=root.parent_path();
        if(fs::is_regular_file(root/L"bin"/L"NVAudioEffects.dll")||fs::is_regular_file(root/L"NVAudioEffects.dll"))return root;
    }
    throw Issue{Stage::noSdk};
}
// Search only the selected SDK's payloads. Prefer 48 kHz Ada files for RTX 4080.
struct Catalog {
    fs::path root=locate(), core;
    std::set<fs::path> bins;
    std::vector<fs::path> models, features;
    Catalog(){
        core=root/L"bin"/L"NVAudioEffects.dll";
        if(!fs::is_regular_file(core))core=root/L"NVAudioEffects.dll";
        bins.insert(core.parent_path());
        for(auto sub:{L"bin",L"external",L"features",L"models"}){
            auto dir=root/sub;
            if(!fs::is_directory(dir))continue;
            for(fs::recursive_directory_iterator it(dir,fs::directory_options::skip_permission_denied),end;it!=end;++it){
                if(it.depth()>8){it.disable_recursion_pending();continue;}
                if(!it->is_regular_file())continue;
                auto p=it->path();auto f=lower(p.filename().wstring());
                if(lower(p.extension().wstring())==L".dll"){
                    bins.insert(p.parent_path());
                    if(f.rfind(L"nvafx",0)==0)features.push_back(p);
                } else if(lower(p.extension().wstring())==L".trtpkg")models.push_back(p);
            }
        }
    }
    fs::path model(int mode)const{
        int best=-1;fs::path result;
        for(auto &p:models){
            wstring f=lower(p.stem().wstring()),s=lower(p.lexically_relative(root).wstring());
            if(has(s,L"16k")||has(s,L"16000")||has(s,L"8k_to")||has(s,L"turing")||
                has(s,L"ampere")||has(s,L"blackwell")||has(s,L"superres")||has(s,L"ena_vad"))continue;
            bool profile=has(s,L"profile"),voice=has(s,L"studio"),d=has(s,L"denois"),r=has(s,L"dereverb");
            if(mode==1 && (!d||r||profile||voice))continue;
            if(mode==2 && (d||!r||profile||voice))continue;
            if(mode==3 && (!d||!r||voice||profile))continue;
            if(mode==4 && (!voice||profile||has(s,L"quality")||has(s,L"_hq")))continue;
            if(mode==5 && !profile)continue;
            int match=has(s,L"48k")||has(s,L"48000")?8:0;
            if(has(s,L"ada")||has(s,L"sm_89"))match+=5;
            if(has(f,L"48k"))match+=2;
            if(has(f,L"v2"))match--;
            if(match>best){result=p;best=match;}
        }
        return result;
    }
};
using H=void*;
struct Api {
    HMODULE dll=nullptr;
    std::vector<DLL_DIRECTORY_COOKIE> dirs;
    std::vector<HMODULE> featureModules;
    int (*create)(const char*,H*)=nullptr;
    int (*setString)(H,const char*,const char*)=nullptr;
    int (*setInt)(H,const char*,unsigned)=nullptr;
    int (*getInt)(H,const char*,unsigned*)=nullptr;
    int (*setFloat)(H,const char*,float)=nullptr;
    int (*setList)(H,const char*,float*,unsigned)=nullptr;
    int (*load)(H)=nullptr;
    int (*run)(H,const float**,float**,unsigned,unsigned)=nullptr;
    int (*destroy)(H)=nullptr;
    template<class T> void symbol(T& f,const char* s,bool required=true){
        f=reinterpret_cast<T>(GetProcAddress(dll,s));if(required&&!f)throw Issue{Stage::noApi};}
    static HMODULE open(const fs::path&p){
        return LoadLibraryExW(p.c_str(),nullptr,LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR|LOAD_LIBRARY_SEARCH_USER_DIRS|LOAD_LIBRARY_SEARCH_SYSTEM32);
    }
    void bind(const Catalog &c,int mask){
        for(const auto& p:c.bins)if(auto cookie=AddDllDirectory(p.c_str()))dirs.push_back(cookie);
        dll=open(c.core);
        if(!dll)throw Issue{Stage::loadDll,int(GetLastError())};
        symbol(create,"NvAFX_CreateEffect");symbol(setString,"NvAFX_SetString");
        symbol(setInt,"NvAFX_SetU32");symbol(getInt,"NvAFX_GetU32");
        symbol(setFloat,"NvAFX_SetFloat",false);symbol(setList,"NvAFX_SetFloatList",false);
        symbol(load,"NvAFX_Load");symbol(run,"NvAFX_Run");symbol(destroy,"NvAFX_DestroyEffect");
        for(const auto& p:c.features){
            auto f=lower(p.filename().wstring());
            const bool wanted = (mask==4 && has(f,L"studio")&&!has(f,L"high")) ||
                (mask<4 && (((mask&1)&&has(f,L"denois")) || ((mask&2)&&has(f,L"dereverb"))));
            if(wanted)if(auto m=open(p))featureModules.push_back(m);
        }
    }
    ~Api(){
        if(dll)FreeLibrary(dll);
        for(auto m:featureModules)FreeLibrary(m);
        for(auto c:dirs)RemoveDllDirectory(c);
    }
};
inline void check(int e, Stage s){if(e!=0)throw Issue{s,e};}
struct Model {
    Api& api; H h=nullptr;
    int kind=0,last=-1; unsigned length=0; bool profiles=false;
    explicit Model(Api& a):api(a){}
    ~Model(){if(h)api.destroy(h);}
    Model(const Model&)=delete;
    void start(const Catalog& files,int mode,int profile){
        const char* names[]={"","denoiser","dereverb","dereverb_denoiser","studio_voice_low_latency"};
        kind=mode;
        auto model=files.model(mode);
        if(model.empty())throw Issue{Stage::noModel,mode};
        check(api.create(names[mode],&h),Stage::create);
        // Some Windows releases infer these from the model, others use explicit rates.
        // Validate the effective rates after loading, regardless of optional setter support.
        api.setInt(h,"input_sample_rate",48000);
        api.setInt(h,"output_sample_rate",48000);
        check(api.setString(h,"model_path",model.u8string().c_str()),Stage::path);
        if(mode==4){
            auto mic=files.model(5);
            if(!mic.empty())profiles=(api.setString(h,"mic_profile_model",mic.u8string().c_str())==0);
            if(profile && !profiles)throw Issue{Stage::missingProfile};
        }
        check(api.load(h),Stage::load);
        auto get=[this](const char* name,const char* old=nullptr,const char* fallback=nullptr){
            unsigned x=0;int err=api.getInt(h,name,&x);
            if(err && old)err=api.getInt(h,old,&x);
            if(err && fallback)err=api.getInt(h,fallback,&x);
            check(err,Stage::format);return x;};
        auto in=get("input_sample_rate","sample_rate");
        auto out=get("output_sample_rate","sample_rate");
        auto channels=get("num_input_channels","num_channels");
        auto results=get("num_output_channels","num_channels");
        length=get("num_samples_per_input_frame","num_input_samples_per_frame","num_samples_per_frame");
        auto n=get("num_samples_per_output_frame","num_output_samples_per_frame","num_samples_per_frame");
        if(in!=48000||out!=48000||channels!=1||results!=1||!length||length!=n||
             length>9600||(length%480!=0&&480%length!=0))throw Issue{Stage::format,int(length)};
    }
    void adjust(int amount){
        if(last==amount)return;
        if(kind==4){
            if(!profiles&&amount)throw Issue{Stage::missingProfile};
            constexpr unsigned ids[]={~0u,0,3,5};
            if(profiles)check(api.setInt(h,"mic_profile_id",ids[std::clamp(amount,0,3)]),Stage::control);
        } else {
            float strength=amount*.001f;
            int e=api.setFloat?api.setFloat(h,"intensity_ratio",strength):-1;
            if(e && api.setList)e=api.setList(h,"intensity_ratio",&strength,1);
            if(e && (amount!=1000||last!=-1))throw Issue{Stage::control,e};
        }
        last=amount;
    }
    void apply(const float *in,float *out){
        check(api.run(h,&in,&out,length,1),Stage::run);
    }
};
// Keep independent strength controls even when both filters are active.
struct Pipeline {
    Catalog files; Api api; Model a{api},b{api}; int mask=0; unsigned frames=0;
    float middle[9600]{};
    Pipeline(int m,int profile):mask(m){
        api.bind(files,m);
        a.start(files,m==3?1:m,profile);
        if(m==3)b.start(files,2,0);
        frames=std::max(480u,std::max(a.length,b.length));
        if(frames%a.length||(b.length&&frames%b.length))throw Issue{Stage::format};
    }
    void apply(const float* in,float* out,int denoise,int room,int profile){
        a.adjust(mask==4?profile:mask==2?room:denoise);
        for(unsigned j=0;j<frames;j+=a.length)a.apply(in+j,(b.h?middle:out)+j);
        if(b.h){
            b.adjust(room);
            for(unsigned j=0;j<frames;j+=b.length)b.apply(middle+j,out+j);
        }
        for(unsigned j=0;j<frames;j++)if(!std::isfinite(out[j]))throw Issue{Stage::run,-1};
    }
};
}


