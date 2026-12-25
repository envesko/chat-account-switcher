using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

// The guide only supplies drafts. The normal editor, confirmation and storage
// checks still own creation, so backing out never provisions a second account.
internal sealed class SetupGuide : ProfileWindow {
    readonly Profiles profiles;
    readonly Choice personal,business;
    readonly Label feedback;
    internal SetupGuide(Profiles profiles,Style style,Func<IWin32Window,Profile,string> edit)
        :base(style,"Set up Chat Account Switcher"){
        this.profiles=profiles;
#if NATIVE
        Copy("Keep two ChatGPT windows open with separate sign-ins and settings. Each new profile starts empty.",ui.Body,ui.Muted);
#else
        Copy("Try separate profiles with sample data. Sign-ins, Windows shortcuts and connections are simulated.",ui.Body,ui.Muted);
#endif
        next+=ui.Px(20);
        Copy("Choose a starting point",ui.Title,ui.Ink);
        next+=ui.Px(4);
        Copy("Review the name, icon and shortcuts before creating a profile.",ui.Body,ui.Muted);
        next+=ui.Px(10);
        int pitch=Math.Max(ui.Px(64),ui.Title.Height+ui.Small.Height+ui.Px(18));
        var group=Group(pitch,2,0);
        Choice Preset(string name,string icon,string color,int index){
            var draft=new Profile{Name=name,Icon=icon,Accent=color,Desktop=true,StartMenu=true};
            var choice=new Choice(ui,name,"",index,DialogResult.None,draft,ProfileStatus.Closed){
                AccessibleName=name,AccessibleDescription="Review a new "+name+" profile"
            };
            choice.SetBounds(0,index*pitch,contentWidth,pitch);
            choice.Click+=(s,e)=>Create(draft.Copy(),choice.Tag as string);
            group.Controls.Add(choice);
            return choice;
        }
        personal=Preset("Personal","coast","#008375",0);
        business=Preset("Business","city","#6554CB",1);
        next+=ui.Px(8);
        var custom=new Choice(ui,"Use another name","",1,DialogResult.None){Icon=Symbol.Add};
        custom.Click+=(s,e)=>Create(null);
        Place(custom);
        next+=ui.Px(8);
        feedback=Copy(" ",ui.Small,ui.Positive);
        feedback.AutoEllipsis=true;
        feedback.AccessibleRole=AccessibleRole.StatusBar;
        next+=ui.Px(12);
        Copy("Open the right window",ui.Title,ui.Ink);
        next+=ui.Px(4);
        Copy("Pin a profile or open Chat Account Switcher in Start. The ChatGPT shortcut opens the default account.",ui.Body,ui.Muted);
        next+=ui.Px(10);
        Copy("For browser reconnects, check Thread Guard and choose the profile that started the request.",ui.Body,ui.Muted);
        var done=Footer("Done",DialogResult.Cancel,3);
        ActionButton("Connection check",done,2,(s,e)=>{
            using(var check=new ConnectionCheck(profiles,Style.Desktop()))check.ShowDialog(this);
        }).Icon=Symbol.Callback;
        void Create(Profile draft,string importId=null){
            try{
                if(importId!=null){
                    ManagerApp.Import(profiles,this,importId);
                    feedback.Text=profiles.Current(importId)!=null?"Profile imported.":"";
                }else feedback.Text=edit(this,draft);
                UpdateChoices();
            }catch(Exception ex){
                ProfileUI.Explain("Couldn’t finish setup",ex is InvalidOperationException || ex is ArgumentException?
                    ex.Message:"Check your profile list and shortcuts before trying again.");
            }
        }
        UpdateChoices();
        ActiveControl=personal.Enabled?personal:business.Enabled?business:custom;
        Fit();
    }
    internal void UpdateChoices(){
        var all=profiles.Store.All;
        var available=profiles.Store.DetectLegacy();
        foreach(var button in new[]{personal,business}){
            var existing=all.FirstOrDefault(p=>string.Equals(p.Name,button.Text,StringComparison.OrdinalIgnoreCase));
            var earlier=available.FirstOrDefault(p=>p.Name==button.Text);
            button.Tag=earlier?.Id;
            button.Enabled=existing==null;
            button.TemplateState=existing!=null?(existing.Archived?"Archived":"Added"):earlier!=null?"Import":"Set up";
            button.AccessibleDescription=button.TemplateState+" "+button.Text;
            button.Cursor=button.Enabled?Cursors.Hand:Cursors.Default;
            button.Invalidate();
        }
    }
}

internal sealed class ConnectionCheck : ProfileWindow {
    readonly Profiles profiles;
    readonly Label package,version,guard,recovery,help;
    readonly Choice refresh,report;
    Health snapshot;
    internal ConnectionCheck(Profiles profiles,Style style,Health sample=null)
        :base(style,"Connection check"){
        this.profiles=profiles;
#if NATIVE
        Copy("Check this PC without opening ChatGPT or sending a browser link.",ui.Body,ui.Muted);
#else
        Copy("This demo uses sample results. It leaves your apps and link settings alone.",ui.Body,ui.Muted);
#endif
        next+=ui.Px(18);
        int pitch=Math.Max(ui.Px(44),ui.Body.Height+ui.Px(14));
        var deck=Group(pitch,4,0);
        package=DetailRow(deck,"Store package","packageStatus",0);
        version=DetailRow(deck,"ChatGPT version","packageVersion",1);
        guard=DetailRow(deck,"Thread Guard","guardStatus",2);
        recovery=DetailRow(deck,"Reopen on update","recoveryStatus",3);
        next+=ui.Px(18);
        Copy("Browser links",ui.Title,ui.Ink);
        next+=ui.Px(5);
        help=Copy(" ",ui.Body,ui.Muted);
        help.AccessibleRole=AccessibleRole.StatusBar;
        // Reserve the measured height before checking so actions stay still on refresh.
        int height=help.Height;
        foreach(Health.Guard state in Enum.GetValues(typeof(Health.Guard))){
            help.Text=Advice(Health.Package.Incompatible,state);
            height=Math.Max(height,help.GetPreferredSize(new Size(contentWidth,0)).Height);
        }
        next+=height-help.Height;
        help.Height=height;
        next+=ui.Px(8);
#if NATIVE
        var defaults=new Choice(ui,"Open Default apps","",1,DialogResult.None){Icon=Symbol.Next};
        defaults.Click+=(s,e)=>{
            try{using(Process.Start(new ProcessStartInfo("ms-settings:defaultapps"){UseShellExecute=true})){}}
            catch(SystemException){ProfileUI.Explain("Open Windows Settings","Go to Apps, then Default apps. Search for codex.");}
        };
        Place(defaults);
        next+=ui.Px(10);
#endif
        refresh=new Choice(ui,"Check again","",2,DialogResult.None){Icon=Symbol.Retry};
        refresh.Click+=(s,e)=>CheckNow();
        Place(refresh);
        var close=Footer("Close",DialogResult.Cancel,4);
        report=ActionButton("View report",close,3,(s,e)=>{
            using(var preview=new ReportPage(snapshot,Style.Desktop()))preview.ShowDialog(this);
        });
        report.Icon=Symbol.Next;
        Busy();
        if(sample!=null)ShowResult(sample);
        else Shown+=(s,e)=>CheckNow();
        Fit();
    }
    void Busy(){
        refresh.Enabled=report.Enabled=false;
        package.Text="Checking…";
        version.Text=guard.Text=recovery.Text="Pending";
        package.ForeColor=guard.ForeColor=ui.Ink;
        help.Text="Looking for the Store app and the current handler for Codex links.";
    }
    async void CheckNow(){
        Busy();
        try{
            Health result=await Task.Run(()=>Health.Read(profiles.BaseDir,profiles.Store.Active.Count));
            if(!IsDisposed && !Disposing && Visible)ShowResult(result);
        }catch(Exception){
            if(IsDisposed || Disposing || !Visible)return;
            package.Text=version.Text=guard.Text=recovery.Text="Unavailable";
            help.Text="Close any open setup window and check again. If the problem continues, close Chat Account Switcher and choose Repair in setup.";
            refresh.Enabled=true;
        }
    }
    static string Advice(Health.Package desktop,Health.Guard state){
        string intro=desktop==Health.Package.Compatible?"":desktop==Health.Package.Missing?
            "Install ChatGPT from the Microsoft Store. ":"Check the Store and finish any pending ChatGPT update. ";
        switch(state){
            case Health.Guard.Default:
                return intro+"Thread Guard blocks browser links to individual threads. For a reconnect, choose the running profile that started it.";
            case Health.Guard.Registered:
                return intro+"In Default apps, search for codex and choose the Thread Guard entry. This blocks direct thread links.";
            case Health.Guard.Unregistered:
                return intro+"Close Chat Account Switcher. In setup, choose Repair and enable Thread Guard for Codex links. Then check again.";
            case Health.Guard.WrongTarget:
                return intro+"The handler is incomplete or points elsewhere. Check your original installation before changing the default.";
            default:
                return intro+"Windows could not confirm the link handler. Check the default app for codex and try again.";
        }
    }
    void ShowResult(Health data){
        snapshot=data;
        package.Text=data.Desktop==Health.Package.Unknown?"Unavailable":data.Desktop.ToString();
        version.Text=string.IsNullOrEmpty(data.StoreVersion)?"Unavailable":data.StoreVersion;
        package.ForeColor=data.Desktop==Health.Package.Compatible?ui.Positive:ui.Warning;
        recovery.Text=data.Reopen.ToString();
        switch(data.ThreadGuard){
            case Health.Guard.Default:
                guard.Text="Default for Codex";guard.ForeColor=ui.Positive;break;
            case Health.Guard.Registered:guard.Text="Ready to select";break;
            case Health.Guard.Unregistered:guard.Text="Not registered";break;
            case Health.Guard.WrongTarget:
                guard.Text="Check registration";guard.ForeColor=ui.Warning;break;
            default:guard.Text="Unavailable";break;
        }
        help.Text=Advice(data.Desktop,data.ThreadGuard);
        report.Enabled=refresh.Enabled=true;
    }
}

internal sealed class ReportPage : ProfileWindow {
    internal ReportPage(Health data,Style style):base(style,"Diagnostic report"){
        Copy(data.Sample?"Sample only. No report is saved in the demo.":
            "Review the full report. Save it outside sync folders to keep it on this PC.",ui.Body,ui.Muted);
        next+=ui.Px(16);
        var entries=data.Fields();
        int pitch=Math.Max(ui.Px(50),2*ui.Small.Height+ui.Px(10));
        var panel=Group(pitch,entries.Length,0);
        panel.AccessibleName=data.ReportTitle;
        for(int i=0;i<entries.Length;i++)
            DetailRow(panel,entries[i].Name,"detail"+i,i).Text=entries[i].Value;
        next+=ui.Px(18);
        Copy("Excludes account names, paths, sign-in details, browser links and logs.",ui.Small,ui.Muted);
        var close=Footer("Close",DialogResult.Cancel,1);
#if NATIVE
        if(!data.Sample)ActionButton("Save report",close,0,(s,e)=>{
            using(var save=new SaveFileDialog{FileName="ChatAccountSwitcher-report.txt",Filter="Text files (*.txt)|*.txt",
                AddExtension=true,DefaultExt="txt",RestoreDirectory=true,OverwritePrompt=false}){
                if(save.ShowDialog(this)!=DialogResult.OK)return;
                try{
                    SaveNew(save.FileName,data.Report());
                    DialogResult=DialogResult.OK;
                }catch(SystemException){
                    ProfileUI.Explain("Couldn’t save the report","Choose an unused file name in a writable folder.");
                }
            }
        });
#endif
        Fit();
    }
#if NATIVE || GUIDE_TESTS
    internal static void SaveNew(string file,string text){
        using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))writer.Write(text);
    }
#endif
}
