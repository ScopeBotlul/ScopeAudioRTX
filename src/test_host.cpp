// Headless test host. Tests the exported DLL, not a linked copy of the processor.
#include "v3.h"
#include "updates.h"
#include <iostream>
#include <filesystem>
#include <fstream>
#include <vector>
#include <objbase.h>
#include <gdiplus.h>
#include <cstdlib>
using namespace v3;
namespace fs=std::filesystem;
#define CHECK(test) do{if(!(test)){std::cerr<<"Failed at "<<__LINE__<<": "<<#test<<"\n";std::exit(2);}}while(0)
struct Buffer final: Stream{
    std::vector<char> data;
    i query(id,void**)override{return missing;}
    u retain()override{return 1;} u drop()override{return 1;}
    i read(void*p,i n,i*r)override{*r=std::min(n,(i)data.size());memcpy(p,data.data(),*r);return ok;}
    i write(void*p,i n,i*r)override{data.assign((char*)p,(char*)p+n);*r=n;return ok;}
    i seek(int64_t,i,int64_t*)override{return no;}
    i tell(int64_t*)override{return no;}
};
void capture(HWND ui,const wchar_t* file){
    Gdiplus::Bitmap bmp(560,522,PixelFormat32bppRGB);
    {Gdiplus::Graphics g(&bmp);auto dc=g.GetHDC();
      SendMessageW(ui,WM_PRINTCLIENT,WPARAM(dc),0);g.ReleaseHDC(dc);}
    CLSID codec{};CLSIDFromString(L"{557cf406-1a04-11d3-9a73-0000f81ef32e}",&codec);
    CHECK(bmp.Save(file,&codec)==Gdiplus::Ok);
}
struct Host{
    Component* main=nullptr;Controller* c=nullptr;Processor* p=nullptr;
    Factory* f=nullptr;
    Host(Factory* fact){
        f=fact;Details<w> detail{};CHECK(!f->describeWide(0,&detail));
        CHECK(!f->create(detail.cid,component.ptr(),(void**)&main));
        CHECK(!main->initialize(nullptr));
        CHECK(!main->query(controller.ptr(),(void**)&c));CHECK(!main->query(processor.ptr(),(void**)&p));
        CHECK(c->params()==7);Parameter param{};
        for(int k=0;k<7;k++){CHECK(!c->info(k,param)&&param.code==(u)k);}
    }
    ~Host(){
        p->processing(0);main->active(0);main->terminate();
        p->drop();c->drop();CHECK(main->drop()==0);
    }
    void start(double rate=48000,bits type=stereo){
        Setup s{0,0,2048,rate};
        CHECK(!p->setBuses(&type,1,&type,1));
        CHECK(!p->setup(s));CHECK(!main->active(1));CHECK(!p->processing(1));
    }
    void passthrough(int channels=2){
        float a[2048],b[2048],y[2048]{},z[2048]{};
        for(int t=0;t<2048;t++){a[t]=.45f*std::sin(.051f*t);b[t]=.22f*std::cos(.016f*t);}
        float* in[]={a,b};float* out[]={y,z};
        Audio left{channels,0,in},right{channels,0,out};Block block{};block.inputs=&left;block.outputs=&right;block.ni=block.no=1;
        for(int n:{0,1,16,63,128,255,480,512,1024,2048}){
            block.frames=n;CHECK(!p->process(block));CHECK(!memcmp(a,y,n*4));
            if(channels==2)CHECK(!memcmp(b,z,n*4));
        }
        left.silence=3;CHECK(!p->process(block));for(auto v:y)CHECK(v==0);
    }
    void rendered(float expected){
        constexpr int packets=24;int good=0;
        float a[1024],b[1024];float* in[]={a,b};
        Audio io{2,0,in};Block d{};d.ni=d.no=1;d.inputs=d.outputs=&io;
        for(int k=0;k<packets;k++){
            d.frames=k%2?705:255;
            for(int j=0;j<d.frames;j++)a[j]=b[j]=.5f;
            CHECK(!p->process(d));
            if(k>=8&&std::abs(a[d.frames-1]-.5f*expected)<.0001f)good++;
            CHECK(a[d.frames-1]==b[d.frames-1]);Sleep(k%2?15:6);
        }
        if(good<12)std::cerr<<"wanted "<<.5f*expected<<" got "<<a[d.frames-1]<<" good="<<good<<"\n";
        CHECK(good>=12);
    }
};
int main(){
    using namespace releases;
    CHECK(parse(200,R"({"tag_name":"v0.1.2"})")==number(version));
    CHECK(parse(200,R"({"id":4,"tag_name" : "v0.10.0"})")>number(version));
    CHECK(parse(200,R"({"tag_name":"0.1.1"})")<number(version));
    CHECK(parse(200,R"({"tag_name":"v0.1.2-dev"})")==releases::unknown);
    CHECK(parse(404,"")==unpublished&&parse(403,"")==limited&&parse(500,"")==failed);
    CHECK(parse(200,"{}")==releases::unknown&&display(number(version))==L"0.1.2");
    std::cout<<"PASS release tags, version ordering, HTTP and format errors\n";
    auto lib=LoadLibraryW(fs::absolute(L"ScopeAudioRTX.vst3").c_str());CHECK(lib);
    auto init=reinterpret_cast<bool(*)()>(GetProcAddress(lib,"InitDll"));
    auto exitFunc=reinterpret_cast<bool(*)()>(GetProcAddress(lib,"ExitDll"));
    auto factory=reinterpret_cast<Factory*(*)()>(GetProcAddress(lib,"GetPluginFactory"));
    CHECK(init&&exitFunc&&factory&&init());
    auto f=factory();CHECK(f&&f->count()==1);ClassInfo ci{};CHECK(!f->description(0,&ci));CHECK(!strcmp(ci.category,"Audio Module Class"));
    std::cout<<"PASS VST3 entry points, factory, class "<<ci.name<<"\n";
    SetEnvironmentVariableW(L"AFX_SDK_ROOT",nullptr);
    {
        Host h(f);
        Buffer state;CHECK(!h.c->setValue(1,.273));CHECK(!h.main->getState(&state));
        CHECK(!h.c->setValue(1,1));CHECK(!h.main->setState(&state));CHECK(h.c->value(1)==.273);
        state.data.resize(9);CHECK(h.main->setState(&state)!=ok);
        std::cout<<"PASS seven parameters, state roundtrip, reject truncated state\n";
        h.start(44100,mono);h.passthrough(1);h.main->active(0);
        h.start();Sleep(180);h.passthrough();
        std::cout<<"PASS mono 44.1 kHz and unavailable SDK stereo passthrough, silent buffers\n";
        auto* view=h.c->editor("editor");CHECK(view);
        HWND root=CreateWindowExW(0,L"STATIC",L"",WS_POPUP,0,0,560,522,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
        CHECK(root);CHECK(!view->attach(root,"HWND"));auto ui=GetWindow(root,GW_CHILD);CHECK(ui);
        capture(ui,L"editor.png");
        auto click=[&](int x,int y){SendMessageW(ui,WM_LBUTTONDOWN,MK_LBUTTON,MAKELPARAM(x,y));SendMessageW(ui,WM_LBUTTONUP,0,MAKELPARAM(x,y));};
        click(282,141);CHECK(h.c->value(1)==.5);
        click(490,204);CHECK(h.c->value(2)==1);click(490,310);click(475,355);
        CHECK(h.c->value(4)==1&&h.c->value(5)==1);Sleep(120);capture(ui,L"studio.png");
        CHECK(!view->remove());CHECK(!view->drop());DestroyWindow(root);
        std::cout<<"PASS Win32 editor, slider, toggle, Studio Voice profile, window teardown\n";
    }
    fs::path test=fs::absolute("TestSDK");
    for(auto name:{"denoiser","dereverb","studio_voice_low_latency","mic_profile"}){
        std::ofstream(test/"features"/"models"/"ada"/(std::string(name)+"_48k.trtpkg"))<<"test only";
    }
    SetEnvironmentVariableW(L"AFX_SDK_ROOT",test.c_str());
    {
        Host h(f);h.start();Sleep(150);CHECK(h.p->latency()==3360);h.rendered(.6f);
        {
            auto* view=h.c->editor("editor");CHECK(view);
            HWND root=CreateWindowExW(0,L"STATIC",L"",WS_POPUP,0,0,560,522,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
            CHECK(root);CHECK(!view->attach(root,"HWND"));auto ui=GetWindow(root,GW_CHILD);CHECK(ui);
            capture(ui,L"plugin.png");
            CHECK(!view->remove());CHECK(!view->drop());DestroyWindow(root);
        }
        h.c->setValue(2,1);Sleep(150);h.rendered(.36f);
        h.c->setValue(0,0);Sleep(150);h.rendered(.6f);
        h.c->setValue(4,1);Sleep(150);
        for(int k=0;k<4;k++){h.c->setValue(5,k/3.);h.rendered(.9f-.1f*k);}
        h.c->setValue(6,1);h.passthrough();CHECK(!h.p->latency());Sleep(110);
        h.c->setValue(6,0);Sleep(100);h.rendered(.6f);
        std::cout<<"PASS TEST DOUBLE ONLY: noise, combined, room, all four profile IDs, hard bypass, in-place variable blocks\n";
    }
    f->drop();CHECK(exitFunc());FreeLibrary(lib);
    std::cout<<"No NVIDIA inference or Wave Link integration tested.\n";
}

