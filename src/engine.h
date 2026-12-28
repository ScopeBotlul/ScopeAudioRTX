#pragma once
#include "afx.h"
#include <thread>
#include <memory>
namespace scope {
enum Param : unsigned { Noise, NoiseStrength, Room, RoomStrength, Studio, Profile, Bypass, Count };
struct Spec {const wchar_t* name; int steps; double def;};
constexpr Spec spec[]={
    {L"Geräuschunterdrückung",1,1},{L"Geräuschstärke",0,0.5},
    {L"Raumechoentfernung",1,0},{L"Hallreduktion",0,0.5},
    {L"Studio Voice",1,0},{L"Mikrofonprofil",3,0},{L"Bypass",1,0}};
constexpr const wchar_t* profiles[]={L"Default",L"Bright",L"Full",L"Warm"};
struct Parameters {
    std::atomic<double> data[Count];
    Parameters(){for(unsigned i=0;i<Count;i++)data[i]=spec[i].def;}
    double get(unsigned p)const{return p<Count?data[p].load(std::memory_order_relaxed):0;}
    void set(unsigned p,double n){
        if(p>=Count||!std::isfinite(n))return;
        int steps=spec[p].steps;n=std::clamp(n,0.,1.);
        data[p].store(steps?std::round(n*steps)/steps:n,std::memory_order_relaxed);
    }
    int profile()const{return int(std::lround(3*get(Profile)));}
    int mode(bool honorBypass=true)const{
        if(honorBypass&&get(Bypass))return 0;
        if(get(Studio))return 4;
        return (get(Noise)&&get(NoiseStrength)>0?1:0)|(get(Room)&&get(RoomStrength)>0?2:0);
    }
};
// 10 ms packets, with timestamp and generation so stale results cannot reappear.
constexpr unsigned N=480;
struct Packet {uint64_t time=0;unsigned generation=0;float mono[N];};
#pragma warning(push)
#pragma warning(disable:4324) // Intentional padding between producer and consumer counters.
struct Ring {
    Packet q[64]{};
    alignas(64) std::atomic<unsigned> write{0};
    alignas(64) std::atomic<unsigned> read{0};
    Packet* spare(){unsigned i=write.load(std::memory_order_relaxed);return i-read.load(std::memory_order_acquire)<64?&q[i%64]:nullptr;}
    void send(){write.fetch_add(1,std::memory_order_release);}
    Packet* front(){unsigned i=read.load(std::memory_order_relaxed);return i==write.load(std::memory_order_acquire)?nullptr:&q[i%64];}
    void pop(){read.fetch_add(1,std::memory_order_release);}
};
#pragma warning(pop)
struct Engine {
    unsigned bufferPadding=2;
    Parameters params;
    std::atomic<Stage> stage{Stage::notActive};
    std::atomic<int> error{0},live{0};
    std::atomic<unsigned> latencyPackets{3},misses{0},refresh{0},epoch{0};
    std::atomic<float> peak{0};
    HANDLE wake=CreateEventW(nullptr,FALSE,FALSE,nullptr);
    std::atomic<bool> stop{false};
    std::thread thread;
    Ring input,output;
    float incoming[N]{},wet[N]{};
    float original[32][2][N]{};
    uint64_t stamp=0;
    unsigned offset=0,localEpoch=0;
    bool useWet=false,validRate=false;
    float blend=0;
    ~Engine(){halt();if(wake)CloseHandle(wake);}
    void halt(){
        stop=true; if(wake)SetEvent(wake);
        if(thread.joinable())thread.join();live=0;stage=Stage::notActive;
    }
    void restartAudio(){offset=0;stamp=0;blend=0;useWet=false;localEpoch=++epoch;}
    void begin(){
        if(thread.joinable())return;
        restartAudio();
        if(!validRate){stage=Stage::rate;return;}
        if(!wake){stage=Stage::exception;return;}
        stop=false;
        try{thread=std::thread([this]{loop();});}catch(...){stage=Stage::exception;}
    }
    void reload(){++refresh;if(wake)SetEvent(wake);}
    void loop()noexcept{
        std::unique_ptr<Pipeline> proc;
        int previous=-1,previousProfile=-1;
        unsigned version=0,captured=0,ticks=0;
        uint64_t from=0;
        std::array<float,9600> in{},out{};
        auto fail=[&](Issue e){live=0;error=e.detail;stage=e.kind;proc.reset();};
        while(!stop.load()){
            int m=params.mode(false),pr=params.profile();
            if(params.get(Bypass)){
                if(proc){live=0;stage=Stage::off;ticks=0;while(input.front())input.pop();}
                else {stage=Stage::off;previous=-1;}
                WaitForSingleObject(wake,60);continue;
            }
            if(proc && m==previous && !live.load() && stage==Stage::off){
                ++epoch; live=m;stage=Stage::ready;
            }
            try{
                unsigned revision=refresh.load();
                if(previous!=m||revision!=version||(!proc&&m==4&&pr!=previousProfile)){
                    live=0;error=0;stage=m?Stage::loading:Stage::off;
                    previous=m;previousProfile=pr;version=revision;
                    proc.reset();ticks=0;
                    while(input.front())input.pop();
                    if(m){
                        proc=std::make_unique<Pipeline>(m,pr);
                        if(m==4)proc->a.adjust(pr);
                        if(stop.load())break;
                        misses=0;latencyPackets=proc->frames/N+bufferPadding;
                        ++epoch; live=m;stage=Stage::ready;
                    }
                }
                if(!proc){WaitForSingleObject(wake,80);continue;}
                auto* packet=input.front();
                if(!packet){WaitForSingleObject(wake,20);continue;}
                if(packet->generation!=epoch.load()){input.pop();continue;}
                if(packet->generation!=captured||packet->time!=from+ticks)ticks=0;
                if(!ticks){from=packet->time;captured=packet->generation;}
                std::copy_n(packet->mono,N,in.data()+ticks*N);
                input.pop();++ticks;
                if(ticks*N<proc->frames)continue;
                ticks=0;
                previousProfile=pr;
                proc->apply(in.data(),out.data(),int(std::lround(params.get(NoiseStrength)*1000)),
                        int(std::lround(params.get(RoomStrength)*1000)),pr);
                for(unsigned pos=0;pos<proc->frames;pos+=N){
                    auto* dest=output.spare();if(!dest)break;
                    dest->time=from+pos/N;dest->generation=captured;
                    std::copy_n(out.data()+pos,N,dest->mono);output.send();
                }
            }catch(Issue e){fail(e);}catch(...){fail({Stage::exception});}
        }
    }
    void choose(unsigned delay){
        useWet=false;
        auto version=epoch.load();
        if(localEpoch!=version){localEpoch=version;blend=0;stamp=0;}
        while(auto *p=output.front()){
            if(p->generation!=localEpoch){output.pop();continue;}
            if(stamp<delay||p->time>stamp-delay)break;
            if(p->time==stamp-delay){
                std::copy_n(p->mono,N,wet);useWet=true;output.pop();break;
            }
            output.pop();
        }
        if(!useWet && stamp>=delay)++misses;
    }
    void process(float** ins,float** outs,int channels,int n,uint64_t silence)noexcept{
        const int mode=params.mode();
        bool enabled=mode && live.load()==mode && stage.load()==Stage::ready;
        const auto delay=latencyPackets.load();
        if(!enabled){
            if(stamp||offset||blend){restartAudio();}
            float top=0;
            for(int c=0;c<channels;c++){
                if(!outs[c])continue;
                if(!ins||!ins[c]||(silence&(1ull<<c)))std::fill_n(outs[c],n,0.f);
                else if(outs[c]!=ins[c])std::copy_n(ins[c],n,outs[c]);
                for(int j=0;j<n;j++)top=std::max(top,std::abs(outs[c][j]));
            }
            peak=top;return;
        }
        float top=0;
        for(int j=0;j<n;j++){
            if(!offset)choose(delay);
            const auto idx=stamp%32,prev=(stamp+32-delay)%32;
            float left=(ins&&ins[0]&&!(silence&1))?ins[0][j]:0;
            float right=channels==2?((ins&&ins[1]&&!(silence&2))?ins[1][j]:0):left;
            original[idx][0][offset]=left;original[idx][1][offset]=right;
            incoming[offset]=(left+right)*.5f;
            if(useWet)blend=std::min(1.f,blend+1.f/96.f);else blend=0;
            for(int c=0;c<channels;c++){
                const float source=stamp>=delay?original[prev][c][offset]:0.f;
                const float v=useWet?source+(wet[offset]-source)*blend:source;
                if(outs[c])outs[c][j]=v;top=std::max(top,std::abs(v));
            }
            if(++offset==N){
                if(auto p=input.spare()){
                    p->generation=localEpoch;p->time=stamp;
                    std::copy_n(incoming,N,p->mono);input.send();SetEvent(wake);
                }
                offset=0;++stamp;
            }
        }
        peak=top;
    }
};
}

