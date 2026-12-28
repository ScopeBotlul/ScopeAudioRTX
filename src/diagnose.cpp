// Real runtime smoke test. No mic, network or filesystem writes.
#include "afx.h"
#include <iostream>
#include <chrono>
#include <memory>
#include <cstdlib>
using namespace scope;
std::string utf(const std::wstring &s) {
    auto n=WideCharToMultiByte(CP_UTF8,0,s.data(),int(s.size()),nullptr,0,nullptr,nullptr);
    std::string r(n,' ');WideCharToMultiByte(CP_UTF8,0,s.data(),int(s.size()),r.data(),n,nullptr,nullptr);return r;
}
int wmain(int argc,wchar_t**argv){
    SetConsoleOutputCP(CP_UTF8);
    if(argc>1){
        if(!fs::path(argv[1]).is_absolute()){std::cerr<<"Bitte vollständigen SDK-Pfad angeben.\n";return 1;}
        SetEnvironmentVariableW(L"SCOPE_DIAG_SDK",argv[1]);
    }
    std::cout<<"Scope Audio RTX   /   NVIDIA AFX   /   48 kHz\n";
    try{
        Catalog index;
        std::cout<<"Core: "<<index.core.u8string()<<"\n";
        for(int i:{1,2,4,5})std::cout<<"  "<<(index.model(i).empty()?"Modell fehlt":index.model(i).filename().u8string())<<"\n";
    }catch(Issue x){std::cout<<utf(message(x.kind,x.detail))<<"\n";return 1;}
    catch(...){std::cout<<"SDK-Ordner konnte nicht gelesen werden.\n";return 1;}
    int failed=0;
    for(int mode=1;mode<=4;mode++){
        const char* labels[]={"","Geräuschunterdrückung","Raumecho","Beide Filter","Studio Voice"};
        std::cout<<labels[mode]<<": "<<std::flush;
        try{
            auto p=std::make_unique<Pipeline>(mode,0);
            std::vector<float> dry(p->frames),wet(p->frames);
            for(int profile=0;profile<(mode==4?4:1);profile++){
                const char* names[]={"Default","Bright","Full","Warm"};
                if(mode==4)std::cout<<names[profile]<<" "<<std::flush;
                int total=0;double worst=0;
                for(int k=0;k<32;k++){
                    for(auto &x:dry){x=.08f*std::sin(.025f*total)+.03f*std::sin(.05f*total);++total;}
                    auto t=std::chrono::steady_clock::now();
                    p->apply(dry.data(),wet.data(),500,500,profile);
                    if(k>2)worst=std::max(worst,std::chrono::duration<double,std::milli>(std::chrono::steady_clock::now()-t).count());
                }
                std::cout<<"OK ("<<p->frames<<" Samples, max. "<<int(std::ceil(worst))<<" ms) ";
            }
            std::cout<<"\n";
        }catch(Issue x){++failed;std::cout<<utf(message(x.kind,x.detail))<<"\n";}
        catch(...){++failed;std::cout<<"Laufzeitfehler\n";}
    }
    std::cout<<"API-Test mit Testsignal, keine Beurteilung der Klangqualität.\n";
    return failed?2:0;
}

