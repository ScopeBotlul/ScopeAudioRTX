#pragma once
// Minimal Windows x64 declarations for the public binary VST 3 interfaces.
// No SDK or CRT DLL dependencies in the plug-in.
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdint>
#include <cstring>
#include <cwchar>
#include <algorithm>
#include <atomic>
#include <array>
#include <cmath>
#include <string>
namespace v3 {
using i=int32_t; using u=uint32_t; using bits=uint64_t; using norm=double;
using w=wchar_t; using str=w[128]; using id=const char*;
constexpr i ok=0,no=1,na=E_NOTIMPL,invalid=E_INVALIDARG,missing=E_NOINTERFACE;
struct UUID {
    GUID value;
    constexpr UUID(u a,u b,u c,u d) : value{a,WORD(b>>16),WORD(b),
        {BYTE(c>>24),BYTE(c>>16),BYTE(c>>8),BYTE(c),BYTE(d>>24),BYTE(d>>16),BYTE(d>>8),BYTE(d)}} {}
    bool is(id p)const{return p && !std::memcmp(p,&value,16);}
    void copy(char *p)const{memcpy(p,&value,16);}
    id ptr()const{return reinterpret_cast<id>(&value);}
};
constexpr UUID unknown(0,0,0xc0000000,0x46),
 base(0x22888ddb,0x156e45ae,0x8358b348,0x08190625),
 fac(0x7a4d811c,0x52114a1f,0xaed9d2ee,0x0b43bf9f),
 fac2(0x0007b650,0xf24b4c0b,0xa464edb9,0xf00b2abb),
 fac3(0x4555a2ab,0xc1234e57,0x9b122910,0x36878931),
 component(0xe831ff31,0xf2d54301,0x928ebbee,0x25697802),
 processor(0x42043f99,0xb7da453c,0xa569e79d,0x9aaec33d),
 controller(0xdcd7bbe3,0x7742448d,0xa874aacc,0x979c759e),
 plugview(0x5bc32507,0xd06049ea,0xa6151b52,0x2b755b29),
 classID(0x0f574a99,0x0c95453a,0x97e7ed1f,0x592c9a14);
constexpr bits mono=1ull<<19,stereo=3;
struct Unknown {
    virtual i query(id,void**)=0;
    virtual u retain()=0;
    virtual u drop()=0;
};
struct Stream : Unknown {
    virtual i read(void*,i,i*)=0; virtual i write(void*,i,i*)=0;
    virtual i seek(int64_t,i,int64_t*)=0; virtual i tell(int64_t*)=0;
};
struct Base : Unknown {virtual i initialize(Unknown*)=0; virtual i terminate()=0;};
struct Bus {i medium,direction,count; str name; i type; u flags;};
struct Route {i medium,bus,channel;};
struct Component : Base {
    virtual i controllerId(char*)=0; virtual i ioMode(i)=0;
    virtual i busCount(i,i)=0; virtual i busInfo(i,i,i,Bus&)=0;
    virtual i route(Route&,Route&)=0; virtual i activate(i,i,i,uint8_t)=0;
    virtual i active(uint8_t)=0; virtual i setState(Stream*)=0; virtual i getState(Stream*)=0;
};
struct Setup { i mode,format,maxFrames; double rate; };
struct Audio { i channels; bits silence; float** data; };
struct Queue : Unknown {
    virtual u param()=0; virtual i count()=0; virtual i get(i,i&,norm&)=0; virtual i add(i,norm,i&)=0;
};
struct Changes : Unknown {
    virtual i count()=0; virtual Queue* at(i)=0; virtual Queue* add(const u&,i&)=0;
};
struct Block {
    i mode,format,frames,ni,no;
    Audio *inputs,*outputs;
    Changes *changes,*outChanges;
    void *events,*outEvents,*context;
};
struct Processor : Unknown {
    virtual i setBuses(bits*,i,bits*,i)=0; virtual i arrangement(i,i,bits&)=0;
    virtual i canProcess(i)=0; virtual u latency()=0; virtual i setup(Setup&)=0;
    virtual i processing(uint8_t)=0; virtual i process(Block&)=0; virtual u tail()=0;
};
struct Parameter {u code; str name,shortName,unit; i steps; norm initial; i group,flags;};
struct Handler : Unknown {
    virtual i begin(u)=0; virtual i edit(u,norm)=0; virtual i end(u)=0; virtual i restart(i)=0;
};
struct Rect {i l,t,r,b;};
struct View : Unknown {
    virtual i platform(id)=0; virtual i attach(void*,id)=0; virtual i remove()=0;
    virtual i wheel(float)=0; virtual i down(w,int16_t,int16_t)=0; virtual i up(w,int16_t,int16_t)=0;
    virtual i size(Rect*)=0; virtual i resize(Rect*)=0; virtual i focus(uint8_t)=0;
    virtual i setFrame(Unknown*)=0; virtual i canResize()=0; virtual i constrain(Rect*)=0;
};
struct Controller : Base {
    virtual i componentState(Stream*)=0; virtual i setState(Stream*)=0; virtual i getState(Stream*)=0;
    virtual i params()=0; virtual i info(i,Parameter&)=0;
    virtual i format(u,norm,w*)=0; virtual i parse(u,w*,norm&)=0;
    virtual norm plain(u,norm)=0; virtual norm normalized(u,norm)=0;
    virtual norm value(u)=0; virtual i setValue(u,norm)=0;
    virtual i setHandler(Handler*)=0; virtual View* editor(id)=0;
};
struct FactoryInfo {char vendor[64],url[256],email[128];i flags;};
struct ClassInfo {char cid[16];i cardinality;char category[32],name[64];};
template<typename T> struct Details {
    char cid[16]; i cardinality; char category[32]; T name[64];
    u flags; char tags[128]; T vendor[64],version[64],sdk[64];
};
struct Factory : Unknown {
    virtual i info(FactoryInfo*)=0; virtual i count()=0; virtual i description(i,ClassInfo*)=0;
    virtual i create(id,id,void**)=0; virtual i describe(i,Details<char>*)=0;
    virtual i describeWide(i,Details<w>*)=0; virtual i context(Unknown*)=0;
};
static_assert(sizeof(void*)==8 && sizeof(Bus)==276 && sizeof(Block)==80 && sizeof(Audio)==24);
static_assert(sizeof(Parameter)==792 && sizeof(Details<w>)==696 && sizeof(Details<char>)==440);
}

