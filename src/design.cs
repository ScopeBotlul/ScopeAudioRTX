using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Ink {
    internal static readonly Color bg=C(0x0C1017), card=C(0x141A24), line=C(0x283140), white=C(0xF5F8FD), 
        soft=C(0xABB8CA), dim=C(0x8796A9), aqua=C(0x5FF0D0), sky=C(0x88BCFF), amber=C(0xFFC17A);
    internal static Color C(int rgb){return Color.FromArgb(unchecked((int)0xff000000)|rgb);}
    internal static void Init(Graphics g,float scale){
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    }
    internal static GraphicsPath Box(float x,float y,float w,float h,float r){
        float d=r*2;var path=new GraphicsPath();
        path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
        path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);path.CloseFigure();
        return path;
    }
    internal static void Rect(Graphics g,float x,float y,float w,float h,float r,Color fill,Color? border=null){
        using(var path=Box(x,y,w,h,r)){
            if(fill.A>0)using(var b=new SolidBrush(fill))g.FillPath(b,path);
            if(border.HasValue)using(var pen=new Pen(border.Value,1))g.DrawPath(pen,path);
        }
    }
    internal static void Rule(Graphics g,int x,int y,int w,Color c){
        using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,1);
    }
    internal static Font Face(float size,bool strong=false){
        return new Font("Segoe UI",size,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    internal static void Text(Graphics g,string value,float x,float y,float w,float h,float size,Color c,
                              bool strong=false,StringAlignment align=StringAlignment.Near,bool wrap=false){
        using(var font=Face(size,strong))using(var b=new SolidBrush(c))
        using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone()){
            fmt.Alignment=align;fmt.LineAlignment=StringAlignment.Center;fmt.Trimming=StringTrimming.EllipsisCharacter;
            fmt.FormatFlags=wrap?StringFormatFlags.LineLimit:StringFormatFlags.NoWrap;
            g.DrawString(value,font,b,new RectangleF(x,y,w,h),fmt);
        }
    }
    internal static float Width(Graphics g,string s,float size,bool strong){
        using(var font=Face(size,strong))return g.MeasureString(s,font,2000,StringFormat.GenericTypographic).Width;
    }
    internal static void Path(Graphics g,Pen pen,params float[] xy){
        PointF[] v=new PointF[xy.Length/2];
        for(int i=0;i<v.Length;i++)v[i]=new PointF(xy[2*i],xy[2*i+1]);
        g.DrawLines(pen,v);
    }
    internal static void Glyph(Graphics g,string id,float x,float y,float side,Color c){
        var state=g.Save();
        g.TranslateTransform(x,y);g.ScaleTransform(side/24,side/24);
        using(var p=new Pen(c,1.8f)){
            p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
            switch(id){
            case "mark":
                p.Width=2.7f;
                Path(g,p,2,10,2,14);Path(g,p,7,5,7,19);Path(g,p,12,2,12,22);
                Path(g,p,17,7,17,17);Path(g,p,22,10,22,14);break;
            case "wave":
                Path(g,p,1,12,5,12,8,4,12,20,16,7,19,12,23,12);break;
            case "chip":
                using(var r=Box(5,5,14,14,3))g.DrawPath(p,r);
                using(var r=Box(9,9,6,6,1))g.DrawPath(p,r);
                for(int i=8;i<17;i+=4){Path(g,p,i,2,i,5);Path(g,p,i,19,i,22);Path(g,p,2,i,5,i);Path(g,p,19,i,22,i);}break;
            case "plug":
                Path(g,p,8,2,8,8);Path(g,p,16,2,16,8);Path(g,p,4,8,20,8);
                Path(g,p,6,8,6,12);Path(g,p,18,8,18,12);g.DrawArc(p,6,6,12,12,0,180);Path(g,p,12,18,12,22);break;
            case "download":
                Path(g,p,12,2,12,15);Path(g,p,7,10,12,15,17,10);Path(g,p,3,15,3,20,21,20,21,15);break;
            case "arrow":
                Path(g,p,9,5,16,12,9,19);break;
            case "down":
                Path(g,p,6,9,12,15,18,9);break;
            case "user":
                g.DrawEllipse(p,8,3,8,8);g.DrawArc(p,4,14,16,13,180,180);break;
            case "refresh":
                g.DrawArc(p,3,3,18,18,204,120);g.DrawArc(p,3,3,18,18,24,120);
                Path(g,p,20,2,20,8,14,8);Path(g,p,4,22,4,16,10,16);break;
            case "guide":
                using(var book=Box(5,3,14,18,2))g.DrawPath(p,book);
                Path(g,p,5,17,19,17);Path(g,p,9,8,15,8);Path(g,p,9,12,13,12);break;
            case "info":case "warn":
                g.DrawEllipse(p,2,2,20,20);p.Width=2.4f;
                if(id=="info"){Path(g,p,12,7,12,7.2f);Path(g,p,12,11,12,17);}
                else {Path(g,p,12,7,12,13);Path(g,p,12,17,12,17.1f);}break;
            case "ok":
                p.Width=2.5f;Path(g,p,4,12,10,18,20,6);break;
            case "close":
                Path(g,p,5,5,19,19);Path(g,p,5,19,19,5);break;
            case "test":
                Path(g,p,6,4,19,12,6,20,6,4);break;
            case "link":
                Path(g,p,11,4,20,4,20,13);Path(g,p,8,16,20,4);Path(g,p,7,5,4,5,4,20,19,20,19,17);break;
            case "key":
                g.DrawEllipse(p,12,2,10,10);Path(g,p,13,11,3,21,3,17,7,17,7,13,11,13);break;
            }
        }
        g.Restore(state);
    }
}
internal enum Tone { Solid, Secondary, Bare, Link }
internal class StudioButton:Button {
    internal float scale=1;
    internal Tone tone;
    internal string glyph="",trailing="";
    bool hot,down;
    public StudioButton(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
        SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        Cursor=Cursors.Hand;BackColor=Color.Transparent;UseMnemonic=false;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=down=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;var state=g.Save();Ink.Init(g,scale);
        float w=Width/scale,h=Height/scale;
        bool primary=tone==Tone.Solid,secondary=tone==Tone.Secondary;
        Color fg=primary?Ink.bg:secondary?Ink.white:tone==Tone.Link?Ink.aqua:Ink.soft;
        if(!Enabled)fg=Ink.dim;
        else if(hot&&!primary)fg=tone==Tone.Link?Ink.aqua:Ink.white;
        Color fill=primary?(down?Ink.C(0x45CBB1):hot?Ink.C(0x89FFE4):Ink.aqua):
            secondary?(hot?Ink.C(0x263344):Ink.C(0x1B2431)):hot&&Enabled?Ink.C(0x1B2431):Color.Transparent;
        if(!Enabled&&(primary||secondary))fill=Ink.C(0x17202B);
        Ink.Rect(g,1,1,w-2,h-2,9,fill,secondary?(Color?)Ink.C(0x354152):null);
        float size=h>=40?14:13;
        bool bold=primary||secondary||tone==Tone.Link;
        float tw=Ink.Width(g,Text,size,bold),left=glyph.Length>0?25:0,right=trailing.Length>0?21:0;
        float start=Math.Max(4,(w-(tw+left+right))/2);
        if(left>0)Ink.Glyph(g,glyph,start,(h-18)/2,18,fg);
        Ink.Text(g,Text,start+left,0,w-start-left,h,size,fg,bold);
        if(right>0)Ink.Glyph(g,trailing,start+left+tw+6,(h-15)/2,15,fg);
        if(Focused&&ShowFocusCues)Ink.Rect(g,4,4,w-8,h-8,6,Color.Transparent,primary?Ink.bg:Ink.aqua);
        g.Restore(state);
    }
}
internal class Toggle:CheckBox {
    internal float scale=1;
    internal Toggle(){
        SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        BackColor=Color.Transparent;Cursor=Cursors.Hand;UseMnemonic=false;
    }
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;var state=g.Save();Ink.Init(g,scale);
        float h=Height/scale,w=Width/scale,y=h/2-9;
        Ink.Rect(g,1,y,33,18,9,Checked?Ink.aqua:Ink.C(0x3D4859));
        using(var brush=new SolidBrush(Checked?Ink.bg:Ink.white))g.FillEllipse(brush,Checked?18:4,y+3,12,12);
        Ink.Text(g,Text,45,0,w-45,h,13,Ink.soft);
        if(Focused&&ShowFocusCues)Ink.Rect(g,0,1,w-1,h-2,5,Color.Transparent,Ink.aqua);
        g.Restore(state);
    }
}
internal class StudioWindow:Form {
    internal float zoom=1;
    internal Action<Graphics> scene;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int id,ref int value,int length);
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);int on=1;
        if(DwmSetWindowAttribute(Handle,20,ref on,4)!=0)DwmSetWindowAttribute(Handle,19,ref on,4);
        int color=0x17100C;DwmSetWindowAttribute(Handle,35,ref color,4);
    }
    internal int Unit(float v){return (int)Math.Round(v*zoom);}
    internal Rectangle Area(int x,int y,int w,int h){return new Rectangle(Unit(x),Unit(y),Unit(w),Unit(h));}
    internal void LayoutWindow(string title,int width,int height,float requested=0){
        Text=title;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;BackColor=Ink.bg;ForeColor=Ink.white;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))zoom=requested>0?requested:g.DpiX/96f;
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        zoom=Math.Max(0.75f,Math.Min(zoom,Math.Min((screen.Width-32f)/width,(screen.Height-72f)/height)));
        ClientSize=new Size(Unit(width),Unit(height));Font=Ink.Face(14*zoom);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);if(scene==null)return;
        var st=e.Graphics.Save();Ink.Init(e.Graphics,zoom);scene(e.Graphics);e.Graphics.Restore(st);
    }
    internal StudioButton ButtonAt(int x,int y,int w,int h,string text,Action act,Tone tone=Tone.Secondary,string glyph="",string trailing=""){
        var b=new StudioButton{Text=text,tone=tone,glyph=glyph,trailing=trailing,scale=zoom,Bounds=Area(x,y,w,h),TabIndex=Controls.Count};
        b.Click+=delegate{
            try{act();}
            catch(Exception){MessageBox.Show(this,"Aktion fehlgeschlagen. Prüfe den Dateipfad und die Zugriffsrechte.","Scope Audio RTX");}
        };
        Controls.Add(b);return b;
    }
    internal Toggle ToggleAt(int x,int y,int w,string caption){
        var b=new Toggle{Text=caption,Bounds=Area(x,y,w,34),scale=zoom,TabIndex=Controls.Count};
        Controls.Add(b);return b;
    }
}
