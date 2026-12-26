using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal enum Intent { Open, Browser, Reconnect, Connections, Account, Plugin, Dot, Automations, Settings, McpApp }
internal enum ProfileStatus { Running, Closed, Unavailable }

internal class ProfileWindow : Form {
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int size);

    protected readonly Style ui;
    protected readonly int pad, contentWidth;
    protected int next;
    protected readonly Label heading;
    internal void SetCaption(string title) {
        Text=AccessibleName=title;
    }
#if NATIVE
    const string DefaultCaption="Chat Account Switcher";
#else
    const string DefaultCaption="Chat Account Switcher Preview";
#endif
    protected ProfileWindow(Style style,string headline,string title=DefaultCaption) {
        ui=style;
        SetCaption(title);
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=ShowIcon=false;
        BackColor=style.Paper;
        ForeColor=style.Ink;
        Font=style.Body;
        DoubleBuffered=ResizeRedraw=true;
        pad=ui.Px(28);
        contentWidth=Math.Max(ui.Px(444),ui.Length("Complete app connection",ui.Heading)+ui.Px(16));
        next=ui.Px(24);
        heading=Copy(headline,ui.Heading,ui.Ink);
        AccessibleDescription=headline;
        heading.TextChanged+=(s,e)=>AccessibleDescription=heading.Text;
        next+=ui.Px(3);
    }
    protected override void OnPaintBackground(PaintEventArgs e)=>Glass.Behind(e.Graphics,this,ui);
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int dark=ui.Dark?1:0;
        try {
            DwmSetWindowAttribute(Handle,20,ref dark,4);
            if(!ui.Contrast && TopLevel){
                int caption=ColorTranslator.ToWin32(ui.Paper);
                DwmSetWindowAttribute(Handle,35,ref caption,4);
            }
        }
        catch(EntryPointNotFoundException) { }
    }
    protected override void Dispose(bool disposing) {
        base.Dispose(disposing);
        if(disposing && !released) { released=true;ui.Dispose(); }
    }
    bool released;
    protected Label Copy(string text,Font face,Color color) {
        var l=new Caption(ui){UseMnemonic=false,Text=text,Font=face,ForeColor=color,AutoSize=false,Width=contentWidth};
        l.Height=l.GetPreferredSize(new Size(contentWidth,0)).Height;
        Place(l);
        return l;
    }
    protected void Place(Control control) {
        if(control is Choice preview && preview.Summary)
            control.Height=Choice.RowHeight(ui,preview.Text,contentWidth,false,true);
        control.SetBounds(pad,next,contentWidth,control.Height);
        Controls.Add(control);
        next+=control.Height;
    }
    protected Label Footnote { get; private set; }
    protected Choice Footer(string title,DialogResult result,int order,string note=null) {
        next+=ui.Px(22);
        var action=new Choice(ui,title,result==DialogResult.Cancel?"Esc":"",order,result);
        action.Width=Math.Max(ui.Px(108),ui.Length(title,action.Font)+ui.Px(44));
        if(note!=null) {
            var info=new Caption(ui){Text=note,UseMnemonic=false,Font=ui.Body,ForeColor=ui.Muted,
                Left=pad,Top=next,Width=contentWidth-action.Width-ui.Px(14),TextAlign=ContentAlignment.MiddleLeft};
            info.Height=Math.Max(action.Height,info.GetPreferredSize(new Size(info.Width,0)).Height+2);
            Footnote=info;
            Controls.Add(info);
            next+=(info.Height-action.Height)/2;
        }
        action.Location=new Point(pad+contentWidth-action.Width,next);
        Controls.Add(action);
        CancelButton=action;
        ActiveControl=action;
        SizeToContent(Math.Max(next+action.Height,BottomOfControls()));
        return action;
    }
    protected Choice ActionButton(string title,Choice beside,int order,EventHandler handler){
        var b=new Choice(ui,title,"",order,DialogResult.None){Primary=true};
        int gap=ui.Px(12),width=(contentWidth-gap)/2;
        beside.SetBounds(pad,beside.Top,width,beside.Height);
        b.SetBounds(pad+width+gap,beside.Top,contentWidth-width-gap,beside.Height);
        b.Icon=title=="Next"?Symbol.Next:title=="Create profile"?Symbol.Add:Symbol.Check;
        if(beside.Text=="Back")beside.Icon=Symbol.Back;
        b.Click+=handler;
        Controls.Add(b);
        return b;
    }
    protected FrostPanel Group(int pitch,int count,int order){
        var deck=new FrostPanel(ui){Height=pitch*count,Pitch=pitch,TabIndex=order};
        Place(deck);
        return deck;
    }
    protected CheckBox Check(FrostPanel deck,string label,bool value,int index,Profile profile=null){
        var c=new Setting(ui,label,value,index,profile);
        c.SetBounds(0,deck.Controls.Count*deck.Pitch,contentWidth,deck.Pitch);
        deck.Controls.Add(c);
        return c;
    }
    protected Label DetailRow(FrostPanel deck,string title,string id,int row){
        int inset=ui.Px(18),left=ui.Length(title,ui.Body)+inset+ui.Px(12);
        var label=new Caption(ui){Text=title,Font=ui.Body,ForeColor=ui.Muted,TextAlign=ContentAlignment.MiddleLeft};
        label.SetBounds(inset,row*deck.Pitch,left-inset,deck.Pitch);
        var value=new Caption(ui){Name=id,Font=ui.Small,ForeColor=ui.Ink,TextAlign=ContentAlignment.MiddleRight};
        value.TextChanged+=(s,e)=>value.AccessibleName=title+", "+value.Text;
        value.SetBounds(left,row*deck.Pitch,contentWidth-left-inset,deck.Pitch);
        deck.Controls.AddRange(new Control[]{label,value});
        return value;
    }
    protected int OptionHeight=>Math.Max(ui.Px(50),ui.Body.Height+ui.Px(22));
    protected void Progress(int page,string detail){
        Copy(detail,ui.Body,ui.Muted);
        int gap=ui.Px(6),w=(contentWidth-gap)/2;
        var bar=new Panel{Height=ui.Px(4),TabStop=false,AccessibleName="Step "+page+" of 2"};
        bar.Paint+=(s,e)=>{
            Glass.Behind(e.Graphics,bar,ui);
            for(int i=0;i<2;i++){
                var color=i<page?ui.Focus:Glass.Tint(ui.Muted,64);
                Style.Surface(e.Graphics,new Rectangle(i*(w+gap),0,w,bar.Height),ui.Px(2),color,color);
            }
        };
        next+=ui.Px(14);
        Place(bar);
        next+=ui.Px(18);
    }
    // Windows can cap a top-level window before Fit reads back ClientSize.
    // Keep the requested dimensions for the offscreen galleries.
    internal Size LayoutSize {get;private set;}
    protected void SizeToContent(int bottom){
        LayoutSize=new Size(contentWidth+2*pad,bottom+pad);
        ClientSize=LayoutSize;
    }
    protected void Fit(){
        var desired=ClientSize;
        int limit=Screen.FromPoint(Cursor.Position).WorkingArea.Height-SystemInformation.CaptionHeight-ui.Px(48);
        if(desired.Height<=limit){
            if(AutoScroll){AutoScrollMinSize=Size.Empty;AutoScroll=false;}
            return;
        }
        AutoScroll=true;
        AutoScrollMinSize=desired;
        ClientSize=new Size(desired.Width+SystemInformation.VerticalScrollBarWidth,Math.Max(120,limit));
    }
    int BottomOfControls() {
        int bottom=0;
        foreach(Control c in Controls) bottom=Math.Max(bottom,c.Bottom);
        return bottom;
    }
}

internal sealed class Chooser : ProfileWindow {
    internal Row Selected {get;private set;}
    readonly Dictionary<Keys,Choice> hotkeys=new Dictionary<Keys,Choice>();
    static string Headline(Intent intent) {
        switch(intent) {
            case Intent.Open: return "Choose a profile";
            case Intent.Browser: return "Open ChatGPT";
            case Intent.Reconnect: return "Finish connecting";
            case Intent.Connections: return "Return to Connections";
            case Intent.Account: return "Open account settings";
            case Intent.Plugin: return "Open plugin";
            case Intent.Dot: return "Open Dot";
            case Intent.Automations: return "Open automations";
            case Intent.Settings: return "Open settings";
            case Intent.McpApp: return "View plugin details";
            default: throw new ArgumentOutOfRangeException(nameof(intent));
        }
    }
    static string Help(Intent intent,string service) {
        switch(intent) {
            case Intent.Open: return "Open ChatGPT or switch to an existing window.";
            case Intent.Browser: return "Choose a profile to open. The browser link will stay in your browser.";
            case Intent.Reconnect: return "Choose the profile where you started this connection.";
            case Intent.Connections: return "Choose the running profile where you started connecting your device.";
            case Intent.Account: return "Which profile’s account settings do you want to view?";
            case Intent.Plugin: return "Choose a profile to view "+(string.IsNullOrWhiteSpace(service)?"this plugin":service)+".";
            case Intent.Dot: return "Which profile do you want to use with Dot?";
            case Intent.Automations: return "Choose a profile to view its automations.";
            case Intent.Settings: return "Which profile’s settings do you want to view?";
            case Intent.McpApp: return "View "+(service??"the plugin")+" without running the requested tool.";
            default: throw new ArgumentOutOfRangeException(nameof(intent));
        }
    }
    // A local package symbol identifies the destination without trusting link artwork.
    void AddPluginSymbol() {
        int space=ui.Px(36);
        if(ui.Length(heading.Text,heading.Font)+space+ui.Px(12)>contentWidth)return;
        heading.SetBounds(pad+space,heading.Top,contentWidth-space,heading.Height);
        Paint+=(s,e)=>{
            var g=e.Graphics;
            var saved=g.Save();
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TranslateTransform(pad+ui.Px(2),heading.Top+heading.Height/2f-ui.Px(12));
            g.ScaleTransform(ui.Scale,ui.Scale);
            using(var pen=new Pen(ui.Contrast?ui.Ink:ui.Focus,1.8f)){
                pen.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;
                g.DrawPolygon(pen,new[]{new Point(12,1),new Point(22,6),new Point(22,17),
                    new Point(12,23),new Point(2,17),new Point(2,6)});
                g.DrawLines(pen,new[]{new Point(2,6),new Point(12,12),new Point(22,6)});
                g.DrawLine(pen,12,12,12,23);
                g.DrawLine(pen,7,4,17,9);
            }
            g.Restore(saved);
        };
    }
    internal Chooser(Handoff link,Style style,List<Row> rows):base(style,Headline(link.Intent)) {
        if(link.Intent==Intent.Plugin || link.Intent==Intent.McpApp)AddPluginSymbol();
        bool none=!rows.Any(r=>r.State.CanChoose(link));
        string help=Help(link.Intent,link.Service);
        if(rows.Count==0){
            help=link.RequiresRunning?"No profiles are listed. Add or restore a profile in the manager, then start a new connection.":
                "Open the profile manager to add or restore a profile.";
        }else if(none){
#if NATIVE
            help=link.RequiresRunning?"Open the original profile and start the connection again.":
                "No profiles are available. Check your profiles in the manager.";
#else
            help="Open a sample in the main window, then try reconnecting.";
#endif
        }
#if NATIVE
        if(!none && link.RequiresRunning)help+=" Keep it open. If it closes during the handoff, Desktop may reopen it.";
#endif
        Copy(help,ui.Body,ui.Muted);
        AccessibleDescription=heading.Text+". "+help;
        next+=ui.Px(16);
        var list=new FrostPanel(ui){Height=1,TabIndex=0,AccessibleName="Profiles"};
        int index=0;
        foreach(var row in rows) {
            var p=row.Profile;
            var key=p.Id=="Personal"?Keys.P:p.Id=="Business"?Keys.B:Keys.None;
            var control=new Choice(ui,p.Name,key==Keys.None?"":"Alt + "+key,index++,DialogResult.None,p,row.State.Status,link.RequiresRunning);
            if(link.RequiresRunning && control.Enabled)
                control.AccessibleDescription=("Return this connection to "+p.Name+". "+control.AccessibleDescription).TrimEnd();
            control.Click+=(s,e)=>{if(control.Enabled){Selected=row;DialogResult=DialogResult.OK;}};
            if(key!=Keys.None)hotkeys[key]=control;
            list.Controls.Add(control);
        }
        if(list.Controls.Count>0){
            int measure=contentWidth-Math.Max(ui.Px(14),SystemInformation.VerticalScrollBarWidth);
            int pitch=rows.Max(row=>Choice.RowHeight(ui,row.Profile.Name,measure,false));
            int y=0;
            foreach(Control c in list.Controls){c.SetBounds(0,y,contentWidth,pitch);y+=pitch;}
            list.Height=Math.Min(y,Math.Max(1,ui.Px(360)/pitch)*pitch);
            int reserve=list.ConfigureRows(pitch,list.Controls.Count);
            foreach(Control c in list.Controls)c.Width-=reserve;
            Place(list);
        }else list.Dispose();
        Footer(none?"Close":"Cancel",DialogResult.Cancel,1,!none && link.RequiresRunning?"Cancel if you didn’t start this connection.":null);
        Fit();
        if(link.RequiresRunning){TopMost=true;Deactivate+=(s,e)=>TopMost=false;}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        if((keyData & Keys.Modifiers)==Keys.Alt && hotkeys.TryGetValue(keyData & Keys.KeyCode,out var button)){
            if(button.Enabled)button.PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }
}

internal sealed class Notice : ProfileWindow {
    internal Notice(string title,string detail,Style style,bool continuing=false)
        :base(style,title) {
        Copy(detail,ui.Body,ui.Muted);
        Footer(continuing?"Continue":"Close",DialogResult.Cancel,0);
        Fit();
    }
}

internal static class ProfileUI {
    internal static void Explain(string title,string detail,bool continuing=false) {
        using(var notice=new Notice(title,detail,Style.Desktop(),continuing)) notice.ShowDialog();
    }
    internal const string ConflictHelp="Another copy of ChatGPT is running. If the default app is open, quit it from the system tray and try the profile shortcut again. Leave your other profiles open.";
    internal static string DeliveryHelp(string profile) =>
        "Check the connection in "+profile+". If it’s still disconnected, open "+profile+" from its shortcut and select Reconnect again.";
    internal static string OpenHelp(string profile) =>
        "Try the ChatGPT "+profile+" shortcut. If that also fails, check that the profile launcher is installed.";
}
