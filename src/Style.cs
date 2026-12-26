using System;
using System.Drawing;
using System.Globalization;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

internal enum Appearance { Light, Dark, Contrast }

internal sealed class Style : IDisposable {
    internal readonly Color Paper, Panel, Ink, Muted, Line, Hover, Down, Focus, Positive, Warning;
    internal readonly Font Heading, Body, Title, Small, Key;
    internal readonly bool Contrast;
    internal readonly float Scale;
    internal int Px(float n) => (int)Math.Round(n*Scale);
    internal static Style Desktop() {
        bool dark=false;
        try { dark=Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1),0); }
        catch(System.Security.SecurityException) { }
        using(var g=Graphics.FromHwnd(IntPtr.Zero)) {
            float dpi=g.DpiX/96f;
            float text=Math.Max(1,SystemFonts.MessageBoxFont.SizeInPoints/9f);
            return new Style(SystemInformation.HighContrast?Appearance.Contrast:dark?Appearance.Dark:Appearance.Light,dpi,text);
        }
    }
    internal readonly bool Dark;
    internal Style(Appearance mode,float scale=1,float text=1) {
        Dark=mode==Appearance.Dark; Contrast=mode==Appearance.Contrast;
        Scale=scale;
        Color tone(string day,string night,Color system) =>
            Contrast?system:ColorTranslator.FromHtml("#"+(Dark?night:day));
        Paper=tone("EEF2FF","11162C",SystemColors.Window);
        Panel=tone("FFFFFF","1C2544",SystemColors.Window);
        Ink=tone("121D39","F7F9FF",SystemColors.WindowText);
        Muted=tone("435475","C1CCE6",SystemColors.WindowText);
        Line=tone("DBDFE6","3C404B",SystemColors.WindowText);
        Hover=tone("EFF3FC","2C3242",SystemColors.Highlight);
        Down=tone("E1E9F8","353F54",SystemColors.Highlight);
        Focus=tone("294CC8","A7C6FF",SystemColors.WindowText);
        Positive=tone("006554","6AF2CA",SystemColors.WindowText);
        Warning=tone("94500B","FFD18B",SystemColors.WindowText);
        Font face(float px,bool bold=false) => new Font(bold?"Segoe UI Semibold":"Segoe UI",scale*px*text,GraphicsUnit.Pixel);
        Heading=face(29,true); Title=face(17,true); Body=face(15); Small=face(14,true); Key=face(13);
    }
    public void Dispose() {
        foreach(var font in new[]{Heading,Body,Title,Small,Key})font.Dispose();
    }
    internal const TextFormatFlags Single=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
    internal int Length(string text,Font font) =>
        TextRenderer.MeasureText(text,font,new Size(int.MaxValue,int.MaxValue),Single).Width;
    internal static void Surface(Graphics g,Rectangle r,int radius,Color fill,Color edge,float stroke=1) {
        var box=new RectangleF(r.X+stroke/2,r.Y+stroke/2,r.Width-stroke,r.Height-stroke);
        using(var p=Artwork.Round(box,radius))
        using(var b=new SolidBrush(fill))
        using(var pen=new Pen(edge,stroke)) {
            g.FillPath(b,p); g.DrawPath(pen,p);
        }
    }
}

// ButtonBase may skip the background pass during WM_PAINT. Every owner-drawn
// button paints its entire buffer, including the glass, before any foreground.
internal sealed class Choice : Button {
    readonly Style ui;
    readonly Bitmap artwork;
    readonly string key;
    readonly ProfileStatus status;
    bool hover, pressed, space;
    internal bool Summary {get;private set;}
    internal static Choice ProfileSummary(Style ui,Profile p){
        return new Choice(ui,p.Name,"",0,DialogResult.None,p){
            Summary=true,TabStop=false,Cursor=Cursors.Default,AccessibleName=p.Name,AccessibleRole=AccessibleRole.StaticText
        };
    }
    internal bool Archived {get;set;}
    internal string TemplateState {get;set;}
    internal Choice(Style style,string label,string hint,int order,DialogResult result,Profile profile=null,
        ProfileStatus status=ProfileStatus.Running,bool requiresRunning=false) {
        ui=style;
        key=hint;
        Text=label;
        AccessibleName=label;
        AccessibleDescription=hint;
        UseMnemonic=false;
        TabIndex=order;
        DialogResult=result;
        FlatStyle=FlatStyle.Flat;
        Font=profile!=null?ui.Title:ui.Small;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|
            ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        IsProfile=profile!=null;
        if(IsProfile) {
            this.status=status;
            Enabled=status==ProfileStatus.Running || (status==ProfileStatus.Closed && !requiresRunning);
            AccessibleName=label+", "+status;
            if(!Enabled)AccessibleDescription=status==ProfileStatus.Closed?"This connection needs a running profile.":"Profile unavailable.";
            if(!style.Contrast)artwork=Integration.Avatar(profile.Icon,profile.Accent,ui.Px(46));
        }
        Cursor=Enabled?Cursors.Hand:Cursors.Default;
        Height=IsProfile?Math.Max(ui.Px(82),Font.Height+ui.Small.Height+ui.Px(24)):Math.Max(ui.Px(46),Font.Height+ui.Px(22));
    }
    internal bool Primary {get;set;}
    internal bool IsProfile {get;}
    protected override void Dispose(bool disposing) { if(disposing)artwork?.Dispose(); base.Dispose(disposing); }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=e.Button==MouseButtons.Left;Invalidate();}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)pressed=false;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;base.OnMouseUp(e);Invalidate();}
    protected override void OnKeyDown(KeyEventArgs e){space=e.KeyCode==Keys.Space;Invalidate();base.OnKeyDown(e);}
    protected override void OnKeyUp(KeyEventArgs e){space=false;Invalidate();base.OnKeyUp(e);}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);space=false;Invalidate();}
    protected override void OnClick(EventArgs e){
        // A wheel or thumb drag can leave keyboard focus above the visible rows.
        // Reveal that target first so an unseen profile never gets a callback.
        if(Parent is FrostPanel list && (Top<0 || Bottom>list.ClientSize.Height)){
            list.Reveal(this);
            Focus();
            return;
        }
        base.OnClick(e);
    }
    internal Symbol Icon {get;set;}
    internal bool IconOnly {get;set;}
    internal bool Danger {get;set;}
    internal bool Managed {get;set;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        Glass.Behind(g,this,ui);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        bool hot=Enabled && !Summary && (hover||space);
        bool down=hot && (pressed||space);
        bool overGlass=Parent is FrostPanel;
        int radius=ui.Px(IsProfile?18:23);
        var fg=!Enabled?ui.Muted:ui.Contrast && hot?SystemColors.HighlightText:ui.Ink;
        if(overGlass){
            if(hot){
                var r=ClientRectangle;
                r.Inflate(-ui.Px(6),-ui.Px(6));
                if(Icon==Symbol.More){
                    int d=ui.Px(36);
                    r=new Rectangle((Width-d)/2,(Height-d)/2,d,d);
                }
                Style.Surface(g,r,radius,ui.Contrast?ui.Hover:Glass.Tint(ui.Ink,down?38:21),Color.Transparent);
            }
        }else if(Primary && Enabled && !ui.Contrast){
            Color a=ui.Dark?Color.FromArgb(161,207,255):Color.FromArgb(55,91,221);
            Color b=ui.Dark?Color.FromArgb(185,177,255):Color.FromArgb(84,76,218);
            Glass.Plate(g,ClientRectangle,radius,a,b,Glass.Tint(Color.White,155),Glass.Tint(Color.White,49),ui.Scale);
            if(hot)Style.Surface(g,ClientRectangle,radius,Glass.Tint(down?Color.Black:Color.White,down || ui.Dark?35:16),Color.Transparent);
            fg=ui.Dark?Color.FromArgb(13,25,59):Color.White;
        }else {
            Glass.Pane(g,ClientRectangle,ui,radius,hot);
            if(down && !ui.Contrast)Style.Surface(g,ClientRectangle,radius,Glass.Tint(ui.Ink,22),Color.Transparent);
        }
        if(Focused){
            // The primary fill is close to the accent. Its text color contrasts
            // with the button, including when Windows paints a highlighted face.
            var ring=!overGlass && (Primary || ui.Contrast)?fg:ui.Focus;
            Glass.Focus(g,ClientRectangle,ui,radius-ui.Px(3),ring);
        }
        if(IsProfile)DrawProfile(g,fg);
        else DrawAction(g,fg);
    }
    void DrawAction(Graphics g,Color fg){
        if(Danger && !ui.Contrast)fg=ui.Dark?Color.FromArgb(255,171,184):Color.FromArgb(170,27,58);
        int size=ui.Px(IconOnly?22:20);
        if(IconOnly){
            Glyph.Draw(g,Icon,Width/2,Height/2,size,fg);
            return;
        }
        int room=Width-ui.Px(18);
        int symbol=Icon==Symbol.None?0:size+ui.Px(8);
        int label=ui.Length(Text,Font);
        if(label+symbol>room)symbol=0;
        int w=Math.Min(room,label+2+symbol);
        int x=(Width-w)/2;
        bool trailing=Icon==Symbol.Next;
        if(symbol>0)Glyph.Draw(g,Icon,trailing?x+w-size/2:x+size/2,Height/2,size,fg);
        Glass.Text(g,Text,Font,new Rectangle(trailing?x:x+symbol,0,w-symbol,Height),fg,true);
    }
    // A suffix may be the only distinction between two account names. Reserve
    // enough height before laying out the list, including for a single long word.
    static List<string> Wrap(Style ui,string name,int width,out Font face){
        var lines=new List<string>();
        face=ui.Title;
        if(ui.Length(name,face)+2<=width){lines.Add(name);return lines;}
        face=ui.Small;
        var elements=StringInfo.GetTextElementEnumerator(name);
        string line="";
        while(elements.MoveNext()){
            string next=elements.GetTextElement();
            if(line.Length>0 && ui.Length(line+next,face)+2>width){
                int space=line.LastIndexOf(' ');
                int end=space>line.Length/2?space+1:line.Length;
                lines.Add(line.Substring(0,end));
                line=line.Substring(end);
            }
            line+=next;
        }
        if(line.Length>0)lines.Add(line);
        return lines;
    }
    internal static int RowHeight(Style ui,string name,int width,bool managed,bool summary=false){
        int reserve=ui.Px(ui.Contrast?20:82);
        reserve+=summary?ui.Px(18):ui.Px(managed?39:51)+ui.Length("Unavailable",ui.Small);
        var lines=Wrap(ui,name,width-reserve-ui.Px(4),out var face);
        return Math.Max(ui.Px(82),lines.Count*face.Height+ui.Px(18));
    }
    void DrawName(Graphics g,Color fg,int left,int width){
        var lines=Wrap(ui,Text,width,out var face);
        int top=(Height-lines.Count*face.Height)/2;
        foreach(var line in lines){
            Glass.Text(g,line,face,new Rectangle(left,top,width,face.Height),fg);
            top+=face.Height;
        }
    }
    void DrawProfile(Graphics g,Color fg){
        int left=ui.Px(20),mid=Height/2;
        if(artwork!=null){
            Glass.Avatar(g,artwork,left,mid-artwork.Height/2,ui,!Enabled);
            left+=artwork.Width+ui.Px(16);
        }
        if(TemplateState!=null){
            int end=Width-ui.Px(22),stateWidth=ui.Length("Archived",ui.Small)+ui.Px(6);
            int start=end-stateWidth-ui.Px(25);
            DrawName(g,fg,left,start-left-ui.Px(10));
            Glyph.Draw(g,Enabled?Symbol.Add:Symbol.Check,start+ui.Px(9),mid,ui.Px(17),fg);
            Glass.Text(g,TemplateState,ui.Small,new Rectangle(end-stateWidth,0,stateWidth,Height),fg);
            return;
        }
        if(Summary){
            DrawName(g,fg,left,Width-left-ui.Px(18));
            return;
        }
        bool running=status==ProfileStatus.Running;
        bool blocked=status==ProfileStatus.Unavailable;
        var accent=ui.Contrast?fg:running?ui.Positive:blocked?ui.Warning:ui.Muted;
        string state=Archived?"Restore":status.ToString();
        int space=ui.Px(8),dot=ui.Px(7),right=Width-ui.Px(Managed?8:20);
        int label=ui.Length("Unavailable",ui.Small);
        if(Archived)label=ui.Length("Restore",ui.Small);
        int sx=right-label-dot-space-ui.Px(4);
        int titleEnd=sx-ui.Px(12);
        if(Enabled && !string.IsNullOrEmpty(key)){
            int w=ui.Length(key,ui.Key)+ui.Px(16),h=ui.Key.Height+ui.Px(7);
            if(titleEnd-w-left>ui.Length(Text,Font)+ui.Px(18)){
                var box=new Rectangle(titleEnd-w-ui.Px(8),mid-h/2,w,h);
                Style.Surface(g,box,ui.Px(8),ui.Contrast?Color.Transparent:Glass.Tint(ui.Paper,108),ui.Contrast?fg:Glass.Tint(ui.Ink,31));
                Glass.Text(g,key,ui.Key,box,ui.Contrast?fg:ui.Muted,true);
                titleEnd=box.Left-ui.Px(10);
            }
        }
        DrawName(g,fg,left,titleEnd-left);
        int y=mid-dot/2;
        if(Archived)Glyph.Draw(g,Symbol.Restore,sx+dot/2,mid,ui.Px(16),accent);
        else{
            if(running && !ui.Contrast){
                int spread=ui.Px(4);
                using(var glow=new SolidBrush(Glass.Tint(accent,31)))
                    g.FillEllipse(glow,sx-spread,y-spread,dot+spread*2,dot+spread*2);
            }
            using(var marker=new SolidBrush(!running&&!blocked&&!ui.Contrast?Glass.Tint(accent,162):accent))
                g.FillEllipse(marker,sx,y,dot,dot);
        }
        int tx=sx+dot+space;
        Glass.Text(g,state,ui.Small,new Rectangle(tx,0,right-tx,Height),accent);
    }
}
