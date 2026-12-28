#include "engine.h"
#include <new>
#include "updates.h"
#include <objidl.h>
#include <shobjidl.h>
#include <gdiplus.h>
#include <windowsx.h>
using namespace v3;
using namespace scope;
namespace {
HINSTANCE module=nullptr;
struct Effect final : Component,Processor,Controller {
    std::atomic<u> refs{1};
    Engine fx;
    bits layout=stereo;
    Handler* handler=nullptr;
    bool enabled=true;
    ~Effect(){setHandler(nullptr);}
    i query(id x,void**p)override{
        if(!p)return invalid; *p=nullptr;
        if(unknown.is(x)||base.is(x)||component.is(x))*p=static_cast<Component*>(this);
        else if(controller.is(x))*p=static_cast<Controller*>(this);
        else if(processor.is(x))*p=static_cast<Processor*>(this);
        else return missing;
        retain();return ok;
    }
    u retain()override{return ++refs;}
    u drop()override{u count=--refs;if(!count)delete this;return count;}
    i initialize(Unknown*)override{return ok;}
    i terminate()override{fx.halt();return setHandler(nullptr);}
    i controllerId(char*c)override{if(c)memset(c,0,16);return no;}
    i ioMode(i)override{return ok;}
    i busCount(i media,i dir)override{return media==0&&(dir==0||dir==1)?1:0;}
    i busInfo(i media,i dir,i index,Bus& bus)override{
        if(index||!busCount(media,dir))return invalid;
        bus={};bus.direction=dir;bus.count=layout==stereo?2:1;
        wcscpy_s(bus.name,dir?L"Output":L"Input");bus.flags=1;return ok;
    }
    i route(Route& in,Route& out)override{if(in.medium||in.bus)return no;out=in;return ok;}
    i activate(i media,i dir,i index,uint8_t state)override{
        if(index||!busCount(media,dir))return no;
        if(!dir)enabled=!!state;return ok;
    }
    i active(uint8_t on)override{if(on)fx.begin();else fx.halt();return ok;}
    struct Save {u magic=0x31584353u;u version=1;double v[Count]{};};
    i setState(Stream*s)override{
        if(!s)return invalid;Save b{};i got=0;
        if(s->read(&b,sizeof(b),&got)!=ok||got!=sizeof(b)||b.magic!=Save{}.magic||b.version!=1)return no;
        for(auto n:b.v)if(!std::isfinite(n)||n<0||n>1)return no;
        for(unsigned j=0;j<Count;j++)fx.params.set(j,b.v[j]);return ok;
    }
    i componentState(Stream*s)override{return setState(s);}
    i getState(Stream*s)override{
        if(!s)return invalid;Save b{};i written=0;
        for(unsigned j=0;j<Count;j++)b.v[j]=value(j);
        return s->write(&b,sizeof(b),&written)==ok&&written==sizeof(b)?ok:no;
    }
    i setBuses(bits* in,i n,bits* out,i k)override{
        if(!in||!out||n!=1||k!=1||*in!=*out||(*in!=stereo&&*in!=mono))return no;
        layout=*in;return ok;
    }
    i arrangement(i d,i index,bits& b)override{if(index||d<0||d>1)return invalid;b=layout;return ok;}
    i canProcess(i format)override{return format==0?ok:no;}
    u latency()override{return fx.live.load()==fx.params.mode()&&fx.live.load()?fx.latencyPackets.load()*N:0;}
    i setup(Setup&s)override{
        if(s.format||s.maxFrames<0||!std::isfinite(s.rate)||s.rate<=0)return no;
        fx.validRate=std::abs(s.rate-48000)<.01;
        fx.bufferPadding=std::clamp((unsigned(s.maxFrames)+N-1)/N+1,2u,10u);
        return ok;
    }
    i processing(uint8_t on)override{if(on)fx.restartAudio();return ok;}
    i process(Block& b)override{
        if(b.changes){
            for(i j=0;j<b.changes->count();j++){
                auto* q=b.changes->at(j);if(!q||!q->count())continue;
                double n=0;i t=0;
                if(q->get(q->count()-1,t,n)==ok)fx.params.set(q->param(),n);
            }
        }
        if(!b.no||!b.frames)return ok;
        if(b.format||b.frames<0||!b.outputs)return no;
        Audio& out=b.outputs[0];
        Audio* in=b.ni>0&&enabled?b.inputs:nullptr;
        if(!out.data||out.channels<1||out.channels>2)return no;
        auto flags=in?in->silence:~bits(0);
        out.silence=0;
        if(!in||in->channels!=out.channels||!in->data){
            for(int j=0;j<out.channels;j++)if(out.data[j])std::fill_n(out.data[j],b.frames,0.f);
            out.silence=(1ull<<out.channels)-1;return ok;
        }
        fx.process(in->data,out.data,out.channels,b.frames,flags);return ok;
    }
    u tail()override{return latency();}
    i params()override{return Count;}
    i info(i j,Parameter& p)override{
        if(j<0||j>=Count)return invalid;
        p={};p.code=j;wcscpy_s(p.name,spec[j].name);wcscpy_s(p.shortName,p.name);
        p.steps=spec[j].steps;p.initial=spec[j].def;p.flags=1;
        if(j==Bypass)p.flags|=1<<16;
        if(j==Profile)p.flags|=8;
        if(!p.steps)wcscpy_s(p.unit,L"%");return ok;
    }
    i format(u j,norm n,w*s)override{
        if(j>=Count||!s||!std::isfinite(n))return invalid;
        n=std::clamp(n,0.,1.);
        if(j==Profile)wcscpy_s(s,128,profiles[int(std::lround(3*n))]);
        else if(spec[j].steps)wcscpy_s(s,128,n>=.5?L"An":L"Aus");
        else swprintf_s(s,128,L"%.1f",n*100.);
        return ok;
    }
    i parse(u j,w*s,norm& n)override{
        if(j>=Count||!s)return invalid;
        if(j==Profile)for(int a=0;a<4;a++)if(!_wcsicmp(s,profiles[a])){n=a/3.;return ok;}
        if(!_wcsicmp(s,L"An")){n=1;return ok;}if(!_wcsicmp(s,L"Aus")){n=0;return ok;}
        w* end=nullptr;double d=wcstod(s,&end);if(end==s||!std::isfinite(d))return no;
        n=normalized(j,d);return ok;
    }
    norm plain(u j,norm n)override{return j>=Count?0:spec[j].steps?std::round(n*spec[j].steps):100*n;}
    norm normalized(u j,norm x)override{return j>=Count?0:std::clamp(x/(spec[j].steps?spec[j].steps:100),0.,1.);}
    norm value(u j)override{return fx.params.get(j);}
    i setValue(u j,norm n)override{if(j>=Count||!std::isfinite(n))return invalid;fx.params.set(j,n);return ok;}
    i setHandler(Handler*h)override{if(h)h->retain();auto old=handler;handler=h;if(old)old->drop();return ok;}
    void change(u j,norm n){
        if(handler)handler->begin(j); setValue(j,n);
        if(handler){handler->edit(j,value(j));handler->end(j);}
    }
    View* editor(id type)override;
};
#include "editor.h"
View* Effect::editor(id type){return type&&!strcmp(type,"editor")?new(std::nothrow) Panel(*this):nullptr;}
struct Maker final : Factory {
    std::atomic<u> refs{1};
    i query(id x,void**p)override{
        if(!p)return invalid;*p=nullptr;
        if(!unknown.is(x)&&!fac.is(x)&&!fac2.is(x)&&!fac3.is(x))return missing;
        *p=this;retain();return ok;
    }
    u retain()override{return ++refs;}
    u drop()override{return --refs;}
    i info(FactoryInfo*f)override{if(!f)return invalid;*f={};strcpy_s(f->vendor,"Scope Audio");f->flags=16;return ok;}
    i count()override{return 1;}
    template<class T> void common(T* c){
        *c={};classID.copy(c->cid);c->cardinality=INT_MAX;
        strcpy_s(c->category,"Audio Module Class");
    }
    i description(i index,ClassInfo*c)override{
        if(index||!c)return invalid;common(c);strcpy_s(c->name,"Scope Audio RTX");return ok;
    }
    i create(id key,id iface,void**p)override{
        if(!p)return invalid;*p=nullptr;if(!classID.is(key))return no;
        auto* e=new(std::nothrow) Effect;if(!e)return E_OUTOFMEMORY;
        auto result=e->query(iface,p);e->drop();return result;
    }
    i describe(i index,Details<char>*c)override{
        if(index||!c)return invalid;common(c);
        strcpy_s(c->name,"Scope Audio RTX");strcpy_s(c->tags,"Fx|Restoration");
        strcpy_s(c->vendor,"Scope Audio");strcpy_s(c->version,releases::version);strcpy_s(c->sdk,"VST 3.7");return ok;
    }
    i describeWide(i index,Details<w>*c)override{
        if(index||!c)return invalid;common(c);
        wcscpy_s(c->name,L"Scope Audio RTX");strcpy_s(c->tags,"Fx|Restoration");
        wcscpy_s(c->vendor,L"Scope Audio");wcscpy_s(c->version,L"0.1.2");wcscpy_s(c->sdk,L"VST 3.7");return ok;
    }
    i context(Unknown*)override{return ok;}
};
Maker maker;
}
extern "C" __declspec(dllexport) Factory* GetPluginFactory(){maker.retain();return &maker;}
extern "C" __declspec(dllexport) bool InitDll(){return true;}
extern "C" __declspec(dllexport) bool ExitDll(){return true;}
BOOL WINAPI DllMain(HINSTANCE dll,DWORD reason,LPVOID){if(reason==DLL_PROCESS_ATTACH)module=dll;return TRUE;}


