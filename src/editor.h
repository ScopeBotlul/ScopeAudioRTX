// This header is private to plugin.cpp.
namespace gp=Gdiplus;
struct Panel final : View {
    static constexpr int W=560,H=522;
    releases::Result update=std::make_shared<std::atomic<int>>(releases::idle);
    const int installed=releases::number(releases::version);
    std::atomic<u> refs{1};Effect& e; HWND hwnd=nullptr;
    int drag=-1,focusItem=-1;unsigned lastLatency=0;
    float level=0;ULONG_PTR token=0; Unknown* frame=nullptr;
    wchar_t cls[72]{};
    explicit Panel(Effect& owner):e(owner){e.retain();swprintf_s(cls,L"ScopeAudioRTX_%p",this);}
    ~Panel(){remove();setFrame(nullptr);e.drop();}
    i query(id x,void**p)override{
        if(!p)return invalid;*p=nullptr;
        if(!unknown.is(x)&&!plugview.is(x))return missing;
        *p=this;retain();return ok;
    }
    u retain()override{return ++refs;}
    u drop()override{auto n=--refs;if(!n)delete this;return n;}
    i platform(id t)override{return t&&!strcmp(t,"HWND")?ok:no;}
    i attach(void* parent,id type)override{
        if(hwnd||!parent||platform(type)!=ok)return no;
        gp::GdiplusStartupInput config;
        if(gp::GdiplusStartup(&token,&config,nullptr)!=gp::Ok)return no;
        WNDCLASSW wc{};wc.hInstance=module;wc.lpfnWndProc=dispatch;wc.lpszClassName=cls;
        wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);
        if(!RegisterClassW(&wc)){remove();return no;}
        hwnd=CreateWindowExW(0,cls,L"Scope Audio RTX",WS_CHILD|WS_VISIBLE|WS_TABSTOP,
            0,0,W,H,static_cast<HWND>(parent),nullptr,module,this);
        if(!hwnd){remove();return no;}
        SetTimer(hwnd,1,50,nullptr);lastLatency=e.latency();return ok;
    }
    i remove()override{
        if(hwnd){KillTimer(hwnd,1);DestroyWindow(hwnd);hwnd=nullptr;}
        if(token){UnregisterClassW(cls,module);gp::GdiplusShutdown(token);token=0;}return ok;
    }
    i wheel(float)override{return no;}
    i down(w,int16_t,int16_t)override{return no;}
    i up(w,int16_t,int16_t)override{return no;}
    i size(Rect*r)override{if(!r)return invalid;*r={0,0,W,H};return ok;}
    i resize(Rect*r)override{if(!r)return invalid;if(hwnd)SetWindowPos(hwnd,nullptr,0,0,W,H,SWP_NOZORDER|SWP_NOMOVE|SWP_NOACTIVATE);return ok;}
    i focus(uint8_t)override{return ok;}
    i setFrame(Unknown*f)override{if(f)f->retain();auto old=frame;frame=f;if(old)old->drop();return ok;}
    i canResize()override{return no;}
    i constrain(Rect*r)override{return size(r);}
    static constexpr u baseColor=0xff12161c,panel=0xff1d242e,primary=0xffecf3fa,soft=0xffa4b4c6,
        mute=0xff738296,accent=0xff63e1c4,track=0xff36414f,ink=0xff102323,amber=0xffffbf78;
    static void box(gp::Graphics& g,int x,int y,int width,int h,int radius,u color){
        if(width<=0||h<=0)return;gp::SolidBrush b{gp::Color(color)};
        int d=std::min({width,h,radius*2});
        if(d<=1){g.FillRectangle(&b,x,y,width,h);return;}
        gp::GraphicsPath path;
        path.AddArc(x,y,d,d,180,90);path.AddArc(x+width-d,y,d,d,270,90);
        path.AddArc(x+width-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
        path.CloseFigure();g.FillPath(&b,&path);
    }
    static void label(gp::Graphics& g,int x,int y,int width,int h,const wstring& s,int px,u color,bool bold=false,int align=0){
        gp::Font font(L"Segoe UI",float(px),bold?gp::FontStyleBold:gp::FontStyleRegular,gp::UnitPixel);
        gp::StringFormat fmt;fmt.SetAlignment(gp::StringAlignment(align));fmt.SetLineAlignment(gp::StringAlignmentCenter);
        fmt.SetFormatFlags(gp::StringFormatFlagsNoWrap);fmt.SetTrimming(gp::StringTrimmingEllipsisCharacter);
        gp::SolidBrush brush{gp::Color(color)};
        g.DrawString(s.c_str(),-1,&font,gp::RectF(float(x),float(y),float(width),float(h)),&fmt,&brush);
    }
    void paint(HDC target){
        gp::Bitmap image(W,H,PixelFormat32bppPARGB);
        gp::Graphics g(&image);g.SetSmoothingMode(gp::SmoothingModeAntiAlias);
        g.SetTextRenderingHint(gp::TextRenderingHintAntiAliasGridFit);g.Clear(gp::Color(baseColor));
        bool bypass=e.value(Bypass)>.5,studio=e.value(Studio)>.5;
        int bars[]={10,20,30,16,24,12};
        for(int k=0;k<6;k++)box(g,23+k*6,33-bars[k]/2,4,bars[k],2,accent);
        label(g,67,13,178,38,L"Scope Audio",22,primary,true);
        box(g,210,21,41,23,6,0xff253b3c);label(g,210,20,41,24,L"RTX",12,accent,true,1);
        box(g,434,16,104,34,8,bypass?amber:track);
        label(g,434,15,104,34,bypass?L"Bypass an":L"Bypass",14,bypass?ink:primary,true,1);
        box(g,23,64,514,4,2,track);
        float db=20.f*std::log10(std::max(.0001f,level));
        int extent=int(514.f*std::clamp((db+60.f)/60.f,0.f,1.f));
        if(extent)box(g,23,64,extent,4,2,db>-1?amber:accent);
        auto toggle=[&](int y,bool on,bool dim){
            box(g,472,y,44,24,12,on&&!dim?accent:track);
            box(g,476+(on?20:0),y+4,16,16,8,on&&!dim?ink:soft);
        };
        for(int row=0;row<2;row++){
            unsigned p=row?Room:Noise;int y=84+row*100;
            bool on=e.value(p)>.5;
            box(g,20,y,520,90,12,panel);
            label(g,37,y+10,416,28,spec[p].name,17,studio?mute:primary,true);
            toggle(y+12,on,studio);
            auto v=e.value(p+1);int width=int(v*344);
            label(g,37,y+44,72,29,L"Stärke",13,studio?mute:soft);
            box(g,110,y+57,344,5,3,track);
            u color=on&&!studio?accent:mute;
            box(g,110,y+57,width,5,3,color);box(g,102+width,y+51,16,16,8,color);
            label(g,462,y+44,55,29,std::to_wstring(std::lround(100*v))+L" %",14,color,true,2);
        }
        box(g,20,284,520,109,12,panel);
        label(g,37,294,173,29,L"Studio Voice",17,primary,true);toggle(296,studio,false);
        label(g,171,295,280,28,L"48 kHz   /   Low Latency",13,soft);
        for(int k=0;k<4;k++){
            bool sel=e.fx.params.profile()==k;int x=40+k*121;
            box(g,x,339,114,36,7,sel?(studio?accent:track):baseColor);
            label(g,x,338,114,36,profiles[k],14,sel?(studio?ink:primary):soft,sel,1);
        }
        Stage status=e.fx.stage.load();bool issue=status>=Stage::noSdk&&status!=Stage::notActive;
        u tint=issue?amber:status==Stage::ready?accent:soft;
        box(g,24,416,9,9,5,tint);
        label(g,40,405,360,29,message(status,e.fx.error.load()),14,tint,true);
        wstring sub=issue?L"Bypass aktiv  ·  SDK-Ordner prüfen":studio?L"Studio Voice ersetzt beide Filter.":L"48 kHz   /   Sprache   /   Windows x64";
        if(status==Stage::ready&&e.fx.misses.load()>0)
            sub=L"Verspätete Blöcke: "+std::to_wstring(e.fx.misses.load());
        const int checked=update->load();
        const bool available=checked>installed;
        if(checked!=releases::idle)sub=releases::summary(checked,installed);
        label(g,40,430,404,24,sub,13,checked<releases::busy?amber:checked>=0?accent:soft);
        label(g,430,406,105,30,L"v"+releases::display(installed),13,soft,false,2);
        box(g,20,464,252,40,8,track);
        label(g,20,463,252,40,L"SDK-Ordner …",13,primary,true,1);
        box(g,284,464,256,40,8,available?accent:0xff253b3c);
        label(g,284,463,256,40,available?L"Release auf GitHub öffnen":checked==releases::busy?L"Prüfung läuft …":L"Auf Updates prüfen",13,available?ink:accent,true,1);
        if(focusItem>=0){
            int xy[][4]={{431,13,110,40},{467,92,54,32},{99,131,366,25},{467,192,54,32},
                {99,231,366,25},{467,292,54,32},{36,335,485,44},{16,460,260,48},{280,460,264,48}};
            auto r=xy[focusItem];gp::Pen p(gp::Color(soft),1.f);g.DrawRectangle(&p,r[0],r[1],r[2],r[3]);
        }
        gp::Graphics dest(target);dest.DrawImage(&image,0,0,W,H);
    }
    void checkUpdates(){
        if(update->load()>installed){
            if(reinterpret_cast<INT_PTR>(ShellExecuteW(hwnd,L"open",releases::page,nullptr,nullptr,SW_SHOWNORMAL))<=32)
                MessageBoxW(hwnd,releases::page,L"Bitte im Browser öffnen",MB_OK|MB_ICONINFORMATION);
        }else releases::start(update,module);
    }
    void selectSDK(){
        IFileOpenDialog* fd=nullptr;HRESULT init=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED);
        if(SUCCEEDED(CoCreateInstance(CLSID_FileOpenDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&fd)))){
            DWORD opts=0;fd->GetOptions(&opts);fd->SetOptions(opts|FOS_PICKFOLDERS|FOS_FORCEFILESYSTEM|FOS_DONTADDTORECENT);
            fd->SetTitle(L"Vertrauenswürdigen NVIDIA-Ordner mit bin, features und external auswählen");
            IShellItem* item=nullptr;
            if(SUCCEEDED(fd->Show(hwnd))&&SUCCEEDED(fd->GetResult(&item))){
                PWSTR path=nullptr;
                if(SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH,&path))){
                    fs::path root(path);CoTaskMemFree(path);
                    std::error_code ec;
                    if(root.is_absolute()&&root!=root.root_path()&&
                         (fs::exists(root/L"bin"/L"NVAudioEffects.dll",ec)||fs::exists(root/L"NVAudioEffects.dll",ec))){
                        auto code=RegSetKeyValueW(HKEY_CURRENT_USER,L"Software\\Scope Audio\\RTX",L"SdkRoot",REG_SZ,
                            root.c_str(),DWORD((root.native().size()+1)*sizeof(wchar_t)));
                        if(code==ERROR_SUCCESS)e.fx.reload();
                        else MessageBoxW(hwnd,L"Der Pfad konnte nicht gespeichert werden.",L"Scope Audio RTX",MB_OK|MB_ICONERROR);
                    }else MessageBoxW(hwnd,L"NVAudioEffects.dll fehlt im gewählten Ordner oder in dessen bin-Ordner.",L"Scope Audio RTX",MB_OK|MB_ICONWARNING);
                }
                item->Release();
            }
            fd->Release();
        }
        if(SUCCEEDED(init))CoUninitialize();
    }
    void slider(int x){if(drag>=0)e.change(drag,std::clamp((x-110)/344.,0.,1.));}
    void toggle(u p){if(p==Noise||p==Room){if(e.value(Studio))e.change(Studio,0.);}e.change(p,1.-e.value(p));}
    void click(int x,int y){
        SetFocus(hwnd);focusItem=-1;
        if(y>=16&&y<=50&&x>=434&&x<=538)toggle(Bypass);
        for(int row=0;row<2;row++){
            int y0=84+row*100;
            if(y>=y0+6&&y<y0+42&&x>=35&&x<=520){
                if(e.value(Studio)){e.change(Studio,0);e.change(row?Room:Noise,1);}
                else toggle(row?Room:Noise);
            }
            if(y>=y0+43&&y<=y0+80&&x>=96&&x<=467&&!e.value(Studio)){
                drag=row?RoomStrength:NoiseStrength;SetCapture(hwnd);slider(x);
            }
        }
        if(y>=289&&y<=325&&x>=35&&x<=520)toggle(Studio);
        if(y>=339&&y<=375&&x>=40&&x<524)e.change(Profile,((x-40)/121)/3.);
        if(y>=464&&y<=504){
            if(x>=20&&x<=272)selectSDK();
            if(x>=284&&x<=540)checkUpdates();
        }
    }
    bool key(WPARAM k){
        if(k==VK_TAB){const bool rev=GetKeyState(VK_SHIFT)<0;
            focusItem=focusItem<0?(rev?8:0):(focusItem+(rev?8:1))%9;InvalidateRect(hwnd,nullptr,FALSE);return true;}
        if(focusItem<0)return false;
        int order[]={Bypass,Noise,NoiseStrength,Room,RoomStrength,Studio,Profile,-1,-2};int p=order[focusItem];
        if(k==VK_SPACE||k==VK_RETURN){
            if(p==-2)checkUpdates();
            else if(p==-1)selectSDK();
            else if(p==Profile)e.change(p,((e.fx.params.profile()+1)%4)/3.);
            else if(spec[p].steps==1)toggle(p);return true;
        }
        if((k==VK_LEFT||k==VK_RIGHT)&&p>=0){
            auto step=spec[p].steps?1./spec[p].steps:.01;e.change(p,e.value(p)+(k==VK_LEFT?-step:step));return true;
        }
        return false;
    }
    static LRESULT CALLBACK dispatch(HWND h,UINT msg,WPARAM wp,LPARAM lp)noexcept{
        auto self=reinterpret_cast<Panel*>(GetWindowLongPtrW(h,GWLP_USERDATA));
        if(msg==WM_NCCREATE){
            self=static_cast<Panel*>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams);
            SetWindowLongPtrW(h,GWLP_USERDATA,LONG_PTR(self));self->hwnd=h;
        }
        if(self)try{
            switch(msg){
                case WM_NCDESTROY:self->hwnd=nullptr;SetWindowLongPtrW(h,GWLP_USERDATA,0);break;
                case WM_ERASEBKGND:return 1;
                case WM_PAINT:{PAINTSTRUCT ps;auto dc=BeginPaint(h,&ps);self->paint(dc);EndPaint(h,&ps);return 0;}
                case WM_PRINTCLIENT:self->paint((HDC)wp);return 0;
                case WM_TIMER:{
                    self->level=std::max(self->level*.80f,self->e.fx.peak.load());
                    const auto n=self->e.latency();
                    if(n!=self->lastLatency){self->lastLatency=n;if(self->e.handler)self->e.handler->restart(1<<3);}
                    InvalidateRect(h,nullptr,FALSE);return 0;}
                case WM_LBUTTONDOWN:self->click(GET_X_LPARAM(lp),GET_Y_LPARAM(lp));InvalidateRect(h,nullptr,FALSE);return 0;
                case WM_MOUSEMOVE:if(self->drag>=0&&(wp&MK_LBUTTON))self->slider(GET_X_LPARAM(lp));return 0;
                case WM_LBUTTONUP:if(self->drag>=0){self->drag=-1;ReleaseCapture();}return 0;
                case WM_CAPTURECHANGED:self->drag=-1;return 0;
                case WM_GETDLGCODE:return DLGC_WANTARROWS|DLGC_WANTTAB;
                case WM_KEYDOWN:if(self->key(wp))return 0;break;
                case WM_KILLFOCUS:self->focusItem=-1;break;
            }
        }catch(...){return 0;}
        return DefWindowProcW(h,msg,wp,lp);
    }
};


