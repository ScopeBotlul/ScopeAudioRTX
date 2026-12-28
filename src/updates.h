#pragma once
#include <windows.h>
#include <winhttp.h>
#include <shellapi.h>
#include <memory>
#include <atomic>
#include <string>
#pragma comment(lib,"winhttp.lib")

namespace releases {
constexpr char version[]="0.1.2";
constexpr wchar_t page[]=L"https://github.com/ScopeBotlul/ScopeAudioRTX/releases/latest";
constexpr wchar_t api[]=L"/repos/ScopeBotlul/ScopeAudioRTX/releases/latest";
enum { idle=-1,busy=-2,failed=-3,unpublished=-4,limited=-5,unknown=-6 };
// Public stable release tags use vMAJOR.MINOR.PATCH with each field in 0..999.
inline int number(const std::string& tag){
    size_t i=tag.size()&&tag[0]=='v'?1:0;int result=0;
    for(int k=0;k<3;k++){
        size_t start=i;int n=0;
        while(i<tag.size()&&tag[i]>='0'&&tag[i]<='9'){
            if(i-start>=3)return unknown;
            n=n*10+(tag[i++]-'0');
        }
        if(i==start)return unknown;
        result=result*1000+n;
        if(k!=2&&(i>=tag.size()||tag[i++]!='.'))return unknown;
    }
    return i==tag.size()?result:unknown;
}
inline int parse(DWORD status,const std::string& body){
    if(status==404)return unpublished;
    if(status==403||status==429)return limited;
    if(status!=200)return failed;
    auto i=body.find("\"tag_name\"");
    if(i==std::string::npos)return unknown;
    i=body.find_first_not_of(" \n\r\t",i+10);
    if(i==std::string::npos||body[i]!=':')return unknown;
    i=body.find_first_not_of(" \n\r\t",i+1);
    if(i==std::string::npos||body[i]!='"')return unknown;
    auto end=body.find('"',i+1);
    if(end==std::string::npos||end-i>13)return unknown;
    return number(body.substr(i+1,end-i-1));
}
inline std::wstring display(int v){
    return std::to_wstring(v/1000000)+L"."+std::to_wstring(v/1000%1000)+L"."+std::to_wstring(v%1000);
}
struct Handle {
    HINTERNET p;
    ~Handle(){if(p)WinHttpCloseHandle(p);}
};
inline int check(){
    Handle session{WinHttpOpen(L"ScopeAudioRTX-Update",WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY,nullptr,nullptr,0)};
    if(!session.p||!WinHttpSetTimeouts(session.p,4000,4000,5000,7000))return failed;
    Handle connection{WinHttpConnect(session.p,L"api.github.com",INTERNET_DEFAULT_HTTPS_PORT,0)};
    if(!connection.p)return failed;
    Handle req{WinHttpOpenRequest(connection.p,L"GET",api,nullptr,nullptr,nullptr,WINHTTP_FLAG_SECURE)};
    DWORD opts=WINHTTP_DISABLE_REDIRECTS|WINHTTP_DISABLE_COOKIES|WINHTTP_DISABLE_AUTHENTICATION;
    if(!req.p||!WinHttpSetOption(req.p,WINHTTP_OPTION_DISABLE_FEATURE,&opts,sizeof(opts)))return failed;
    if(!WinHttpSendRequest(req.p,L"Accept: application/vnd.github+json\r\n",DWORD(-1),nullptr,0,0,0)
        ||!WinHttpReceiveResponse(req.p,nullptr))return failed;
    DWORD status=0,size=sizeof(status);
    if(!WinHttpQueryHeaders(req.p,WINHTTP_QUERY_STATUS_CODE|WINHTTP_QUERY_FLAG_NUMBER,nullptr,&status,&size,nullptr))return failed;
    if(status!=200)return parse(status,"");
    std::string body;
    ULONGLONG start=GetTickCount64();
    while(body.size()<256*1024&&GetTickCount64()-start<12000){
        char b[4096];DWORD count=0;
        if(!WinHttpReadData(req.p,b,sizeof(b),&count))return failed;
        if(!count)return parse(status,body);
        body.append(b,count);
    }
    return failed;
}
// No pointer to the editor, host or processor crosses into the network worker.
// Keep the DLL resident even if Wave Link releases the view while a request runs.
using Result=std::shared_ptr<std::atomic<int>>;
struct Context { HMODULE dll;Result result; };
inline DWORD WINAPI worker(LPVOID data)noexcept{
    auto ctx=static_cast<Context*>(data);auto dll=ctx->dll;
    try{ctx->result->store(check());}catch(...){ctx->result->store(failed);}
    delete ctx;
    FreeLibraryAndExitThread(dll,0);
}
inline void start(const Result& result,HMODULE module){
    if(result->load()==busy)return;
    auto job=new(std::nothrow) Context{nullptr,result};
    if(!job||!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,reinterpret_cast<LPCWSTR>(module),&job->dll)){
        delete job;result->store(failed);return;
    }
    result->store(busy);
    HANDLE thread=CreateThread(nullptr,0,worker,job,0,nullptr);
    if(thread)CloseHandle(thread);
    else{FreeLibrary(job->dll);delete job;result->store(failed);}
}
inline std::wstring summary(int v,int installed){
    switch(v){
    case busy:return L"Suche auf GitHub …";
    case unpublished:return L"Kein öffentliches Release gefunden";
    case limited:return L"GitHub-Limit erreicht. Später erneut versuchen.";
    case unknown:return L"Unbekanntes Versionsformat";
    case failed:return L"GitHub ist nicht erreichbar";
    default:return v>installed?L"Version "+display(v)+L" ist verfügbar":L"Plugin ist aktuell";
    }
}
}

