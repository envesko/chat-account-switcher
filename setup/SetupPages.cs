using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class SetupPage : ProfileWindow {
    internal SetupAction Selected {get;private set;}
    internal SetupOptions Options {get;private set;}
    internal static string CaptionFor(SetupInfo info)=>info.Preview?"Chat Account Switcher Setup Preview":"Chat Account Switcher Setup";
    static string Headline(SetupInfo info){
        if(info.Interrupted)return "Finish recovery";
        if(info.Downgrade)return "A newer version is installed";
        if(info.Migrate)return "Migrate Chat Account Switcher";
        if(!info.Installed)return "Install Chat Account Switcher";
        return info.Upgrade?"Upgrade Chat Account Switcher":"Repair Chat Account Switcher";
    }
    internal SetupPage(SetupInfo info,Style style):base(style,Headline(info),CaptionFor(info)){
        var saved=info.Options??new SetupOptions();
        Options=new SetupOptions{Desktop=saved.Desktop,Recovery=saved.Recovery,Guard=saved.Guard};
        if(info.Interrupted){
            Copy("Setup stopped before it finished. Restore the previous files and settings before trying again.",ui.Body,ui.Muted);
            var cancelRecovery=Footer("Cancel",DialogResult.Cancel,1);
            ActionButton("Recover",cancelRecovery,0,(s,e)=>SelectAction(SetupAction.Recover)).Icon=Symbol.Restore;
            Fit();
            return;
        }
        if(info.Downgrade){
            Copy("This installer is version "+info.Version+". Use setup for version "+info.Previous+" or later.",ui.Body,ui.Muted);
            Footer("Close",DialogResult.Cancel,0);
            Fit();
            return;
        }

        var action=info.Migrate?SetupAction.Migrate:!info.Installed?SetupAction.Install:
            info.Upgrade?SetupAction.Upgrade:SetupAction.Repair;
        string version=info.Migrate||info.Upgrade?"From "+info.Previous+" to "+info.Version:"Version "+info.Version;
        if(info.Installed && !info.Migrate){
            var remove=new Choice(ui,"Uninstall...","",3,DialogResult.None){Icon=Symbol.Remove};
            remove.Width=ui.Length(remove.Text,remove.Font)+ui.Px(62);
            remove.Height=ui.Px(38);
            remove.Click+=(s,e)=>SelectAction(SetupAction.Remove);
            var detail=new Caption(ui){Text=version,Font=ui.Body,ForeColor=ui.Muted,
                Width=contentWidth-remove.Width-ui.Px(14),Left=pad,Top=next,TextAlign=ContentAlignment.MiddleLeft};
            detail.Height=Math.Max(remove.Height,detail.GetPreferredSize(new Size(detail.Width,0)).Height);
            remove.Location=new Point(pad+contentWidth-remove.Width,next+(detail.Height-remove.Height)/2);
            Controls.AddRange(new Control[]{detail,remove});
            next=detail.Bottom;
        }else Copy(version,ui.Body,ui.Muted);
        next+=ui.Px(14);
        if(info.Migrate){
            var count=info.Count+(info.Count==1?" profile":" profiles");
            Copy(info.Preview?count+" in this demo. Setup backs up the sample programs and updates them in MigrationData. Your apps stay unchanged.":
                count+" found. Setup backs up the original programs and adds Chat Account Switcher to Start. Your profile folders, sign-ins and existing shortcuts stay in place.",ui.Body,ui.Ink);
        }else if(info.Preview){
            Copy("This preview uses sample files. Your apps and Windows settings stay unchanged.",ui.Body,ui.Ink);
        }else if(info.Installed){
            Copy(info.Upgrade?"Update the manager and profile launchers. Your sign-ins and profile settings stay in place.":
                "Restore missing program files and shortcuts. Your sign-ins and profile settings stay in place.",ui.Body,ui.Ink);
        }else{
            Copy("Open separate ChatGPT profiles from Chat Account Switcher in the Start menu.",ui.Body,ui.Ink);
        }

        next+=ui.Px(18);
        var group=Group(OptionHeight,info.ExistingGuard?2:3,0);
        var desktop=Check(group,"Create a desktop shortcut",saved.Desktop,0);
        var recovery=Check(group,"Reopen profiles after updates",saved.Recovery,1);
        recovery.AccessibleDescription="Reopen only the profiles that were running before the update.";
        next+=ui.Px(14);
        CheckBox guard=null;
        if(info.ExistingGuard){
            Copy(info.Preview?"This sample keeps its existing Thread Guard settings.":
                "Thread Guard is already registered. Setup leaves your browser link settings unchanged.",ui.Body,ui.Muted);
        }else{
            guard=Check(group,"Offer Thread Guard for Codex links",saved.Guard,2);
            string instructions=info.Preview?"Thread Guard lets you choose a profile for reconnects and blocks browser links to threads. This preview only simulates registration.":
                "Choose Thread Guard in Windows Default apps to pick a profile when reconnecting and block browser links to threads.";
            guard.AccessibleDescription=instructions;
            Copy(instructions,ui.Body,ui.Muted);
        }
#if !SETUP_NATIVE
        if(info.Preview && action==SetupAction.Install){
            next+=ui.Px(18);
            Place(new Choice(ui,"Try migration","",3,DialogResult.Yes){
                Icon=Symbol.Restore,AccessibleDescription="Try migrating an earlier installation with sample profiles in a separate folder."
            });
        }
#endif
        var cancel=Footer("Cancel",DialogResult.Cancel,2);
        ActionButton(action.ToString(),cancel,1,(s,e)=>{
            Options=new SetupOptions{Desktop=desktop.Checked,Recovery=recovery.Checked,Guard=guard?.Checked??saved.Guard};
            SelectAction(action);
        }).Icon=action==SetupAction.Repair?Symbol.Retry:Symbol.Check;
        if(!info.Migrate)ActiveControl=desktop;
        Fit();
    }
    void SelectAction(SetupAction action){
        Selected=action;
        DialogResult=DialogResult.OK;
    }
}

internal sealed class RemovePage : ProfileWindow {
    internal RemovePage(SetupInfo info,Style style):base(style,info.Migrated?"Uninstall this version?":"Uninstall Chat Account Switcher?",SetupPage.CaptionFor(info)){
        next+=ui.Px(10);
        if(info.Migrated){
            Copy(info.Preview?"Uninstalling restores the original sample programs in MigrationData.":
                "Uninstalling restores the original Profile Manager programs from the migration backup.",ui.Body,ui.Ink);
            next+=ui.Px(12);
            Copy(info.Preview?"The sample profiles stay in place. The original version reopens profiles after updates.":
                "Your current profiles and sign-ins stay in place. The original version reopens profiles after updates.",ui.Body,ui.Muted);
        }else{
            Copy(info.Preview?"Only the sample installation and simulated shortcuts will be removed.":
                "This removes Chat Account Switcher, its helpers and the shortcuts it created. ChatGPT stays installed.",ui.Body,ui.Ink);
            next+=ui.Px(12);
            string kept=info.Count==1?"Your profile folder":info.Count>1?"Your "+info.Count+" profile folders":"Profile folders";
            Copy(info.Preview?"Sample profile folders and settings stay in SetupData.":kept+", settings and sign-in data stay on this PC.",ui.Body,ui.Muted);
        }
        var cancel=Footer("Cancel",DialogResult.Cancel,0);
        var remove=ActionButton("Uninstall",cancel,1,(s,e)=>DialogResult=DialogResult.OK);
        remove.Icon=Symbol.Remove;
        remove.Primary=false;
        remove.Danger=true;
        Fit();
    }
}

internal sealed class SetupProgressPage : ProfileWindow {
    readonly Label status;
    readonly Timer animation=new Timer{Interval=45};
    bool finished;
    static string Headline(SetupInfo info,SetupAction action){
        switch(action){
            case SetupAction.Install:return "Installing Chat Account Switcher";
            case SetupAction.Migrate:return "Migrating Chat Account Switcher";
            case SetupAction.Upgrade:return "Upgrading Chat Account Switcher";
            case SetupAction.Repair:return "Repairing Chat Account Switcher";
            case SetupAction.Remove:return info.Migrated?"Restoring original programs":"Removing Chat Account Switcher";
            default:return "Restoring previous files";
        }
    }
    internal SetupProgressPage(SetupInfo info,SetupAction action,Style style):base(style,Headline(info,action),SetupPage.CaptionFor(info)){
        ControlBox=false;
        next+=ui.Px(18);
        var panel=new FrostPanel(ui){Height=Math.Max(ui.Px(72),ui.Body.Height*2+ui.Px(24)),TabStop=false};
        Place(panel);
        status=new Caption(ui){Text="Preparing files...",Font=ui.Body,ForeColor=ui.Ink,TextAlign=ContentAlignment.MiddleLeft,
            AccessibleRole=AccessibleRole.StatusBar,Left=ui.Px(54),Width=contentWidth-ui.Px(70),Height=panel.Height};
        panel.Controls.Add(status);
        int angle=0;
        panel.Paint+=(s,e)=>{
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            int size=ui.Px(20);
            using(var pen=new Pen(ui.Focus,ui.Px(2)){StartCap=LineCap.Round,EndCap=LineCap.Round})
                e.Graphics.DrawArc(pen,ui.Px(18),(panel.Height-size)/2,size,size,angle,264);
        };
        animation.Tick+=(s,e)=>{angle=(angle+14)%360;panel.Invalidate();};
        Shown+=(s,e)=>{if(!ui.Contrast && SystemInformation.IsMenuAnimationEnabled)animation.Start();};
        FormClosing+=(s,e)=>{if(!finished && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        ClientSize=new Size(contentWidth+pad*2,next+pad);
        Fit();
    }
    internal void Report(string step){
        if(IsDisposed || finished)return;
        if(InvokeRequired){BeginInvoke(new Action<string>(Report),step);return;}
        status.Text=step;
        status.AccessibleName=step;
    }
    internal void Finish(){
        finished=true;
        animation.Stop();
        Close();
    }
    protected override void Dispose(bool disposing){
        if(disposing)animation.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class SetupResultPage : ProfileWindow {
    static string Headline(SetupInfo info,SetupAction action,string error){
        if(!string.IsNullOrWhiteSpace(error))return "Setup couldn’t finish";
        switch(action){
            case SetupAction.Install:return "Chat Account Switcher installed";
            case SetupAction.Migrate:return "Migration complete";
            case SetupAction.Upgrade:return "Chat Account Switcher upgraded";
            case SetupAction.Repair:return "Chat Account Switcher repaired";
            case SetupAction.Remove:return info.Migrated?"Original version restored":"Chat Account Switcher removed";
            default:return "Recovery complete";
        }
    }
    internal SetupResultPage(SetupInfo info,SetupAction action,string error,Style style)
        :base(style,Headline(info,action,error),SetupPage.CaptionFor(info)){
        bool failed=!string.IsNullOrWhiteSpace(error);
        bool hasManager=action!=SetupAction.Remove && action!=SetupAction.Recover;
        next+=ui.Px(10);
        if(failed)Copy(error,ui.Body,ui.Ink).AccessibleRole=AccessibleRole.Alert;
        else if(action==SetupAction.Remove && info.Migrated)
            Copy(info.Preview?"The original sample programs now use your current sample profiles.":
                "The original programs now use your current profile list. Your sign-ins are unchanged.",ui.Body,ui.Muted);
        else if(action==SetupAction.Migrate && info.Preview)
            Copy("The sample profiles stayed in place. Try Uninstall to restore the original sample programs.",ui.Body,ui.Muted);
        else if(info.Preview)Copy("Only the sample installation changed. Your apps and Windows settings are unchanged.",ui.Body,ui.Muted);
        else if(action==SetupAction.Remove)Copy("Your profile folders, settings and sign-in data are still on this PC.",ui.Body,ui.Muted);
        else if(action==SetupAction.Recover)Copy("Setup restored the previous files. Run setup again to continue.",ui.Body,ui.Muted);
        else{
            Copy(action==SetupAction.Migrate?"Your profiles are ready. Uninstalling this version restores the original programs.":
                "Find Chat Account Switcher in the Start menu.",ui.Body,ui.Ink);
            if(!info.ExistingGuard && info.Options?.Guard==true){
                next+=ui.Px(12);
                Copy("To use Thread Guard, open Windows Settings, go to Apps, then Default apps. Search for “codex” and choose Thread Guard.",ui.Body,ui.Muted);
            }
        }
#if !SETUP_NATIVE
        if(!failed && info.Preview && hasManager && info.Version!=SetupPayload.NextDemo){
            next+=ui.Px(18);
            var upgrade=new Choice(ui,"Try an upgrade","",2,DialogResult.Yes){Icon=Symbol.Retry};
            Place(upgrade);
        }
#endif
        var close=Footer("Close",DialogResult.Cancel,0);
        if(!failed && info.Preview)
            ActionButton("Back to setup",close,1,(s,e)=>DialogResult=DialogResult.Retry).Icon=Symbol.Back;
        else if(!failed && hasManager)
            ActionButton("Open switcher",close,1,(s,e)=>DialogResult=DialogResult.OK).Icon=Symbol.Next;
        Fit();
    }
}
