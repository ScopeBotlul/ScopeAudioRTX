// ONLY used by the local automated tests. No NVIDIA code or inference.
// Simple artificial gain changes make signal routing measurable.
#include <windows.h>
#include <cstring>
#include <string>
struct Fake {std::string mode;bool path=false,profile=false;float gain=1.f;};
#define API extern "C" __declspec(dllexport) int
API NvAFX_CreateEffect(const char* type,Fake** out){
    *out=new Fake{type};return 0;
}
API NvAFX_DestroyEffect(Fake* f){delete f;return 0;}
API NvAFX_SetString(Fake* f,const char* key,const char* value){
    std::string p=value;
    if (!strcmp(key,"mic_profile_model")){
        f->profile=p.find("mic_profile_48k")!=std::string::npos;return f->profile?0:1;
    }
    f->path=!strcmp(key,"model_path")&&p.find(f->mode+"_48k.trtpkg")!=std::string::npos;
    return f->path?0:1;
}
API NvAFX_Load(Fake* f){return f->path?0:1;}
API NvAFX_SetU32(Fake*f,const char*k,unsigned v){
    if(strcmp(k,"mic_profile_id")||!f->profile)return 2;
    f->gain=v==~0u?.9f:v==0?.8f:v==3?.7f:v==5?.6f:0;
    return f->gain?0:1;
}
API NvAFX_GetU32(Fake*f,const char* k,unsigned* v){
    std::string key=k;
    if(key=="input_sample_rate"||key=="output_sample_rate")*v=48000;
    else if(key=="num_samples_per_input_frame"||key=="num_samples_per_output_frame")*v=480;
    else if(key=="num_input_channels"||key=="num_output_channels")*v=1;
    else return 1;
    return 0;
}
API NvAFX_SetFloat(Fake*f,const char*key,float strength){
    if(strcmp(key,"intensity_ratio")||strength<0||strength>1)return 1;
    f->gain=1-strength*.8f;return 0;
}
API NvAFX_Run(Fake*f,const float** in,float**out,unsigned n,unsigned ch){
    if(n!=480||ch!=1)return 4;
    for(unsigned i=0;i<n;i++)out[0][i]=in[0][i]*f->gain;
    return 0;
}

