using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using Timer=System.Windows.Forms.Timer;

internal static class ManagerApp {
    [STAThread] public static int Main(){
        Application.EnableVisualStyles();
        try {
#if NATIVE
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Envesko");
            using var maintenance=Catalog.UseInstallation(root);
#else
            var root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PreviewData");
#endif
            return ShowManager(new Profiles(root));
        }catch(InvalidOperationException ex){ProfileUI.Explain("Could not open profiles",ex.Message);return 1;}
        catch(Exception){ProfileUI.Explain("Could not open profiles","Check the profile folder and its settings file. Existing data was kept.");return 1;}
    }
    internal static bool Import(Profiles profiles,IWin32Window parent,string only=null) {
        var found=profiles.Store.DetectLegacy();
        if(only!=null)found.RemoveAll(p=>p.Id!=only);
        if(found.Count==0)return only==null;
        using(var setup=new Registration(found,Style.Desktop())){
            var response=setup.ShowDialog(parent);
            if(response==DialogResult.Cancel)return false;
            if(response==DialogResult.OK)foreach(var p in setup.Selected)profiles.Import(p);
            return true;
        }
    }
    internal static int ShowManager(Profiles profiles){
        // Multiple independent preview copies can run, but only one editor per catalog.
        string scope=profiles.BaseDir.ToUpperInvariant();
        using(var mutex=new Mutex(false,@"Local\ChatProfileManager_"+scope.Replace('\\','_'))){
            bool acquired;
            try {acquired=mutex.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
            if(!acquired){ProfileUI.Explain("Profiles already open","Use the existing profile manager window.");return 0;}
            try {return Run(profiles);}finally{mutex.ReleaseMutex();}
        }
    }
    static int Run(Profiles profiles){
#if !NATIVE
        Profiles.Examples(profiles.BaseDir);
#endif
        bool guide=false;
        if(!profiles.Store.Configured){
            guide=profiles.Store.DetectLegacy().Count==0;
            if(!Import(profiles,null))return 0;
            profiles.Store.Initialize();
        }
        using(var manager=new ManagerWindow(profiles,Style.Desktop())){
            if(guide)manager.Shown+=(s,e)=>manager.ShowGuide();
            Application.Run(manager);
        }
        return 0;
    }
}

internal sealed class Preferences : ProfileWindow {
    readonly CheckBox login;
    internal bool Startup=>login.Checked;
    internal Preferences(Profiles profiles,Style style):this(profiles,style,profiles.Store.StartWithManager){}
    internal Preferences(Profiles profiles,Style style,bool startup):base(style,"Settings"){
        next+=ui.Px(12);
        Copy("Windows sign-in",ui.Small,ui.Ink);
        next+=ui.Px(8);
        login=Check(Group(OptionHeight,1,0),"Open the manager at sign-in",startup,0);
        next+=ui.Px(8);
        Copy("To open a profile at sign-in, use its three-dot menu.",ui.Body,ui.Muted);
        next+=ui.Px(20);
        var guide=new Choice(ui,"Setup guide","",1,DialogResult.None){Icon=Symbol.Next,
            AccessibleDescription="Create profiles and check ChatGPT compatibility and Thread Guard"};
        guide.Click+=(s,e)=>DialogResult=DialogResult.Yes;
        Place(guide);
        var legacy=profiles.Store.DetectLegacy();
        if(legacy.Count>0){
            next+=ui.Px(10);
            var button=new Choice(ui,"Import existing profiles","",2,DialogResult.None);
            button.Click+=(s,e)=>DialogResult=DialogResult.Retry;
            Place(button);
        }
#if !NATIVE
        next+=ui.Px(10);
        var sample=new Choice(ui,"Preview update recovery","",3,DialogResult.None){Icon=Symbol.Retry};
        sample.Click+=(s,e)=>RecoveryDemo(profiles);
        Place(sample);
        next+=ui.Px(18);
        Copy("Offline preview",ui.Small,ui.Ink);
        Copy("Windows startup and shortcuts are simulated.",ui.Body,ui.Muted);
#endif
        var cancel=Footer("Cancel",DialogResult.Cancel,5);
        ActionButton("Save settings",cancel,4,(s,e)=>DialogResult=DialogResult.OK);
        ActiveControl=login;
        Fit();
    }
#if !NATIVE
    // A timer steps through sample progress without changing even the simulated running state.
    void RecoveryDemo(Profiles profiles){
        var names=profiles.Rows().Where(r=>r.State.Status==ProfileStatus.Running).Select(r=>r.Profile.Name).ToArray();
        if(names.Length==0){
            ProfileUI.Explain("No open samples","Select a profile in the main window, then try again.");
            return;
        }
        using(var progress=new RecoveryWindow(names,Style.Desktop()))
        using(var timer=new Timer{Interval=630}){
            progress.SetCaption("Offline Recovery Preview");
            int stage=0;
            progress.Report(0,Step.Updating);
            progress.StopRequested+=()=>{
                timer.Stop();
                progress.BeginInvoke(new Action(()=>progress.Complete(false)));
            };
            timer.Tick+=(s,e)=>{
                int index=stage/3+1;
                if(index>names.Length){timer.Stop();progress.Complete(true);return;}
                if(stage==0)progress.Report(0,Step.Ready);
                progress.Report(index,stage%3==0?Step.Checking:stage%3==1?Step.Opening:Step.Ready);
                stage++;
            };
            timer.Start();
            progress.ShowDialog(this);
        }
    }
#endif

}

internal sealed class ManagerWindow : ProfileWindow {
    readonly Profiles profiles;
    readonly FrostPanel list;
    readonly Choice add,archive,settings;
    readonly Label subtitle;
    readonly int listTop;
    readonly Func<int> workAreaHeight;
    bool archived;
    readonly ToolTip tips=new ToolTip();
    protected override void Dispose(bool disposing){if(disposing)tips.Dispose();base.Dispose(disposing);}
    internal ManagerWindow(Profiles profiles,Style style)
        :this(profiles,style,()=>Screen.FromPoint(Cursor.Position).WorkingArea.Height){}
    internal ManagerWindow(Profiles profiles,Style style,Func<int> workAreaHeight):base(style,"Profiles"){
        this.profiles=profiles;
        this.workAreaHeight=workAreaHeight;
        settings=new Choice(ui,"Settings","",4,DialogResult.None){Icon=Symbol.Gear,IconOnly=true};
        settings.Click+=(s,e)=>Execute(Settings);
        tips.SetToolTip(settings,"Settings");
        archive=new Choice(ui,"Archived","",3,DialogResult.None){Icon=Symbol.Archive,IconOnly=true};
        archive.Click+=(s,e)=>Execute(()=>{archived=true;return "";});
        Controls.AddRange(new Control[]{settings,archive});
        subtitle=Copy("Choose a profile.",ui.Body,ui.Muted);
        subtitle.AutoEllipsis=true;
        int size=ui.Px(44),right=pad+contentWidth;
        int top=heading.Top+(subtitle.Bottom-heading.Top-size)/2+ui.Px(3);
        settings.SetBounds(right-size,top,size,size);
        archive.SetBounds(right-2*size-ui.Px(10),top,size,size);
        next+=ui.Px(22);
        listTop=next;
        list=new FrostPanel(ui){TabIndex=0,AccessibleName="Profiles",Height=1,Width=contentWidth};
        Place(list);
        add=new Choice(ui,"Add profile","",2,DialogResult.None){Primary=true,Icon=Symbol.Add};
        add.Click+=(s,e)=>Execute(()=>{if(archived){archived=false;return "";}return Edit(null);});
        Controls.Add(add);
#if !NATIVE
        var simulate=new Choice(ui,"Try reconnecting","",1,DialogResult.None){Name="simulate",Icon=Symbol.Callback};
        simulate.Click+=(s,e)=>Execute(Callback);
        Controls.Add(simulate);
#endif
        RefreshList();
    }
    internal void ShowGuide()=>Execute(Guide);
    string Guide(){
        using(var guide=new SetupGuide(profiles,Style.Desktop(),(owner,draft)=>Edit(null,draft,owner)))
            guide.ShowDialog(this);
        return "";
    }
    string Settings(){
        // Import is independent. Only Save settings commits a pending sign-in change.
        bool startup=profiles.Store.StartWithManager;
        while(true)using(var panel=new Preferences(profiles,Style.Desktop(),startup)){
            var result=panel.ShowDialog(this);
            if(result==DialogResult.Yes){
                startup=panel.Startup;
                Guide();
                continue;
            }
            if(result==DialogResult.Retry){
                startup=panel.Startup;
                ManagerApp.Import(profiles,this);
                continue;
            }
            if(result!=DialogResult.OK)return "";
            if(panel.Startup!=profiles.Store.StartWithManager)profiles.SetStartup(panel.Startup);
            return "Settings saved.";
        }
    }
    string Edit(Profile existing,Profile preset=null,IWin32Window owner=null){
        var draft=existing?.Copy()??preset??new Profile{Icon="leaf",Accent="#457B32",Desktop=true,StartMenu=true};
        bool open=true;
        for(;;) {
            using(var editor=new Editor(profiles,draft,Style.Desktop()))
                if(editor.ShowDialog(owner??this)!=DialogResult.OK)return "";
            using(var prefs=new Options(draft,open,Style.Desktop())){
                var result=prefs.ShowDialog(owner??this);
                open=prefs.OpenAfter;
                if(result==DialogResult.Retry)continue;
                if(result!=DialogResult.OK)return "";
            }
            if(existing!=null){profiles.Save(draft);return "Profile updated.";}
            var added=profiles.Add(draft);
            if(!open)return "Profile created.";
            if(owner is SetupGuide)return profiles.Open(added)?"Profile created.":"Created. Check the shortcut before opening.";
            return Open(added);
        }
    }
    string Open(Profile p){
        if(!profiles.Open(p))return "Couldn’t open this profile. Try repairing its shortcuts.";
#if NATIVE
        return "Press F5 to refresh profile status.";
#else
        return "";
#endif
    }
#if !NATIVE
    internal const string ExampleReturn="codex://connector/oauth_callback/example?state=sample";
    string Callback(){
        using(var picker=new Chooser(Links.Read(ExampleReturn),Style.Desktop(),profiles.Rows())){
            picker.SetCaption("Sample Connection");
            if(picker.ShowDialog(this)!=DialogResult.OK)return "";
            return profiles.Send(ExampleReturn,picker.Selected)==Outcome.CallbackSent?
                "Simulated reconnect to "+picker.Selected.Profile.Name+".":"Profile changed. Try again.";
        }
    }
#endif
    string Archive(Profile p){
        var change=p.Copy();
        change.Archived=!p.Archived;
        profiles.Save(change);
        if(p.Archived)archived=false;
        return p.Archived?"Profile restored.":"Profile archived.";
    }
    string Remove(Profile p,bool forget=false){
        using(var confirm=new Removal(p,Style.Desktop(),forget)){
            if(confirm.ShowDialog(this)!=DialogResult.OK)return "";
            if(forget){
                profiles.Forget(p);
                return "Profile forgotten. Remaining files kept.";
            }
            profiles.Remove(p);
            return "Profile removed. Folder kept.";
        }
    }
    void Execute(Func<string> action){
        try{RefreshList(action());}
        catch(Exception ex){
            var detail=(ex is InvalidOperationException || ex is ArgumentException)?ex.Message:
                "Check the profile folders and shortcuts for a conflict. Your sign-in data was kept.";
            ProfileUI.Explain("Couldn’t finish that change",detail);
            try{RefreshList();}catch(Exception){Close();}
        }
    }
    ContextMenuStrip MenuFor(Profile p,ProfileStatus status){
        var menu=ProfileMenu.Create(ui,p.Name+" actions");
        void Item(string label,Func<string> fn,bool enabled=true){
            var item=menu.Items.Add(label);
            item.Enabled=enabled;
            item.Click+=(s,e)=>BeginInvoke(new Action(()=>Execute(fn)));
        }
        if(status==ProfileStatus.Unavailable && profiles.Store.CanForget(p)){
            Item("Forget profile...",()=>Remove(p,true));
            return menu;
        }
        bool closed=status==ProfileStatus.Closed;
        if(!p.Archived){
            Item("Edit profile...",()=>Edit(p));
            if(p.Desktop || p.StartMenu || p.Startup)
                Item("Repair shortcuts",()=>{profiles.Repair(p);return "Managed shortcuts repaired.";});
            else
                Item("Create shortcuts...",()=>Edit(p));
            Item(p.Startup?"Turn off Windows startup":"Open at Windows sign-in",()=>{
                var update=p.Copy();update.Startup=!p.Startup;profiles.Save(update);
                return update.Startup?"Profile startup enabled.":"Profile startup disabled.";
            });
#if !NATIVE
            if(status==ProfileStatus.Running)Item("Close sample",()=>{profiles.StopSample(p);return "Sample closed.";});
#endif
            menu.Items.Add(new ToolStripSeparator());
        }
        Item(p.Archived?"Restore":closed?"Archive":"Archive (close profile first)",()=>Archive(p),closed);
        Item("Remove from list...",()=>Remove(p),closed);
        return menu;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.F5){Execute(()=>"");return true;}
        if(key==Keys.Escape){if(archived){archived=false;RefreshList();}else Close();return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    internal void RefreshList(string feedback=""){
        var all=profiles.Store.All;
        int count=all.Count(x=>x.Archived);
        if(count==0)archived=false;
        var items=all.Where(x=>x.Archived==archived).ToList();
        // Replacing the controls must not move a keyboard user to a different account.
        var focused=ActiveControl as Choice;
        string activeId=focused?.Parent==list?focused.Tag as string:null;
        bool onMenu=focused?.Icon==Symbol.More;
        Choice restoreFocus=null;
        SuspendLayout();
        list.SuspendLayout();
        try{
            list.AutoScrollPosition=Point.Empty;
            while(list.Controls.Count>0){
                var previous=list.Controls[0];
                tips.SetToolTip(previous,null);
                previous.Dispose();
            }
            heading.Text=archived?"Archived":"Profiles";
            bool showArchive=count>0 && !archived;
            archive.Visible=showArchive;
            archive.Text="Archived ("+count+")";archive.AccessibleName=archive.Text;
            tips.SetToolTip(archive,archive.Text);
            heading.Width=subtitle.Width=(showArchive?archive:settings).Left-pad-ui.Px(12);
            int size=ui.Px(62),y=0,order=0,running=0;
            int max=Math.Max(ui.Px(90),Math.Min(ui.Px(420),workAreaHeight()-listTop-ui.Px(161)));
            int pitch=ui.Px(82);
            int measure=contentWidth-size-Math.Max(ui.Px(14),SystemInformation.VerticalScrollBarWidth);
            foreach(var item in items)pitch=Math.Max(pitch,Choice.RowHeight(ui,item.Name,measure,true));
            int fit=items.Count==0?ui.Px(104):Math.Min(items.Count,Math.Max(1,max/pitch))*pitch;
            list.SetBounds(pad,listTop,contentWidth,fit);
            int width=contentWidth-list.ConfigureRows(pitch,items.Count);
            foreach(var p in items){
                var status=archived && profiles.Store.ValidateStorage(p)?ProfileStatus.Closed:profiles.Status(p).Status;
                if(status==ProfileStatus.Running)running++;
                bool restore=archived && status==ProfileStatus.Closed;
                var card=new Choice(ui,p.Name,"",order++,DialogResult.None,p,status){Archived=restore,Managed=true,Tag=p.Id};
                if(card.Enabled)card.AccessibleDescription=(archived?"Restore ":status==ProfileStatus.Running?"Switch to ":"Open ")+p.Name;
                if(restore)card.AccessibleName="Restore "+p.Name;
                card.SetBounds(0,y,width-size,pitch);
                card.Click+=(s,e)=>Execute(()=>p.Archived?Archive(p):Open(p));
                var more=new Choice(ui,"Manage "+p.Name,"",order++,DialogResult.None){Icon=Symbol.More,IconOnly=true,Tag=p.Id};
                if(p.Id==activeId)restoreFocus=onMenu || !card.Enabled?more:card;
                more.SetBounds(width-size,y,size,pitch);
                tips.SetToolTip(more,more.Text);
                var menu=MenuFor(p,status);
                more.Click+=(s,e)=>menu.Show(more,new Point(0,more.Height/2+ui.Px(15)));
                more.Disposed+=(s,e)=>menu.Dispose();
                card.ContextMenuStrip=menu;
                list.Controls.AddRange(new Control[]{card,more});
                y+=pitch;
            }
            if(items.Count==0){
                string message=count>0?"Open Archived to restore a profile.":
                    profiles.Store.DetectLegacy().Count>0?"Import profiles in Settings or add a new one.":
                    "Each profile has its own sign-in and settings.";
                var empty=new Caption(ui){Text=message,Font=ui.Body,Width=width,
                    Height=fit,TextAlign=ContentAlignment.MiddleCenter,ForeColor=ui.Ink};
                list.Controls.Add(empty);
            }
            string info=archived?"Select a profile to restore it.":running+" of "+items.Count+" running";
            if(items.Count==0)info=count>0?"All profiles archived":"No profiles yet";
#if !NATIVE
            info="Offline preview   ·   "+info;
#endif
            subtitle.Text=feedback.Length>0?feedback:info;
            tips.SetToolTip(subtitle,ui.Length(subtitle.Text,subtitle.Font)>subtitle.Width?subtitle.Text:null);
            int line=list.Bottom+ui.Px(20),left=pad;
#if !NATIVE
            var demo=Controls["simulate"];
            demo.Visible=!archived && items.Count>0;
            if(!archived && items.Count>0){
                int gap=ui.Px(12),half=(contentWidth-gap)/2;
                demo.SetBounds(pad,line,half,add.Height);
                left=demo.Right+gap;
            }
#endif
            add.Icon=archived?Symbol.Back:Symbol.Add;
            add.Text=archived?"Back to profiles":"Add profile";add.AccessibleName=add.Text;
            add.SetBounds(left,line,contentWidth+pad-left,add.Height);
            ClientSize=new Size(contentWidth+2*pad,add.Bottom+ui.Px(28));
            Fit();
        }finally{list.ResumeLayout(true);ResumeLayout(true);}
        if(activeId!=null)ActiveControl=restoreFocus??add;
    }
}
