using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Windows.Forms;

// Run one native wizard action per process in Windows Sandbox only. Nothing
// here sends input to the foreground desktop or selects "Open switcher".
internal static class GuestWizard {
    const string Guest=@"C:\PmGuest";
    const string Account="WDAGUtilityAccount";
    const StringComparison IgnoreCase=StringComparison.OrdinalIgnoreCase;

    static void Require(bool pass,string explanation){
        if(!pass)throw new InvalidOperationException(explanation);
    }
    static void CheckPath(string file){
        for(string path=file;path!=null;path=Path.GetDirectoryName(path))
            Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Redirected guest path.");
    }
    static string GuestInstaller(string path){
        using(var user=WindowsIdentity.GetCurrent()){
            Require(user.Name.EndsWith("\\"+Account,IgnoreCase) &&
                string.Equals(Environment.UserName,Account,IgnoreCase),"Windows Sandbox account required.");
        }
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Require(string.Equals(local,@"C:\Users\WDAGUtilityAccount\AppData\Local",IgnoreCase),
            "Windows Sandbox profile required.");
        var marker=Path.Combine(Guest,"guest.ok");
        Require(File.Exists(marker),"Guest marker missing.");
        CheckPath(marker);
        var file=Path.GetFullPath(path);
        var installed=Path.Combine(local,"Envesko","ChatGPT Launchers","ProfileSetup.exe");
        Require(string.Equals(path,file,IgnoreCase) && Path.GetFileName(file).Equals("ProfileSetup.exe",IgnoreCase) &&
            (file.StartsWith(Guest+"\\",IgnoreCase) || string.Equals(file,installed,IgnoreCase)),
            "Only a guest-local copy of the installer is allowed.");
        CheckPath(file);
        return file;
    }
    static IEnumerable<Control> All(Control parent){
        foreach(Control child in parent.Controls){
            yield return child;
            foreach(var nested in All(child))yield return nested;
        }
    }
    static string Review(Form form,Control[] controls,string mode){
        bool remove=mode.StartsWith("uninstall",StringComparison.Ordinal);
        bool repair=mode=="repair";
        Require(form.GetType().Name==(remove?"RemovePage":"SetupPage"),"Expected a review page.");
        string heading=remove?"Uninstall this version?":repair?"Repair Chat Account Switcher":"Migrate Chat Account Switcher";
        Require(controls.Any(c=>c.Text==heading),"Wrong review heading. Expected "+heading);
        if(!repair)Require(form.ActiveControl?.Text=="Cancel" && form.ActiveControl==form.CancelButton &&
            (form.AcceptButton==null || form.AcceptButton==form.CancelButton),"Cancel must be the safe default.");
        if(remove){
            Require(controls.Any(c=>c.Text.Contains("original Profile Manager programs")),"Missing restoration warning.");
            return mode=="uninstall-cancel"?"Cancel":"Uninstall";
        }
        var boxes=controls.OfType<CheckBox>().ToArray();
        Require(boxes.Length==2 && boxes.Any(b=>b.Text=="Reopen profiles after updates" && b.Checked) &&
            boxes.Any(b=>b.Text=="Create a desktop shortcut" && !b.Checked) &&
            controls.Any(c=>c.Text.Contains("Thread Guard is already registered.")),"Unexpected options or registration.");
        if(repair)return "Repair";
        Require(controls.Any(c=>c.Text.StartsWith("2 profiles found.",StringComparison.Ordinal)),"Expected two profiles.");
        return mode=="cancel"?"Cancel":"Migrate";
    }
    static string Result(Form form,Control[] controls,string mode){
        Require(form.GetType().Name=="SetupResultPage","Expected a result page.");
        var alert=controls.FirstOrDefault(c=>c.AccessibleRole==AccessibleRole.Alert);
        if(mode=="busy" || mode=="blocked"){
            string reason=mode=="busy"?"recovery helper is still running":"compatible Microsoft Store installation of ChatGPT";
            Require(alert!=null && alert.Text.Contains(reason),"Missing expected refusal for "+mode);
        }else{
            var heading=mode=="uninstall"?"Original version restored":mode=="repair"?"Chat Account Switcher repaired":"Migration complete";
            Require(alert==null && controls.Any(c=>c.Text==heading),"Expected "+heading);
        }
        return "Close";
    }
    static void Drive(Assembly installer,string mode){
        bool remove=mode.StartsWith("uninstall",StringComparison.Ordinal);
        int pages=mode=="cancel" || mode=="uninstall-cancel"?1:2;
        int expected=mode=="busy" || mode=="blocked"?1:0;
        int step=0;
        Exception failure=null;
        var elapsed=Stopwatch.StartNew();
        using(var timer=new Timer{Interval=150}){
            timer.Tick+=(sender,e)=>{
                timer.Stop();
                try{
                    Require(elapsed.Elapsed.TotalSeconds<60,"Wizard timeout.");
                    var form=Application.OpenForms.Cast<Form>().LastOrDefault(f=>f.Visible && f.Enabled);
                    if(form==null || form.GetType().Name=="SetupProgressPage"){timer.Start();return;}
                    Require(step<pages && form.GetType().Assembly==installer && form.Text==GuestProduct.Caption &&
                        form.AccessibleName==GuestProduct.Caption,"Unexpected guest window.");
                    var controls=All(form).Where(c=>c.Visible).ToArray();
                    var action=step==0?Review(form,controls,mode):Result(form,controls,mode);
                    var button=controls.OfType<Button>().SingleOrDefault(b=>b.Text==action);
                    Require(button!=null && button.Enabled,"Missing action "+action);
                    Console.WriteLine(mode+" | "+form.GetType().Name+" | "+action);
                    step++;
                    timer.Start();
                    button.PerformClick();
                }catch(Exception ex){
                    timer.Stop();
                    failure=ex;
                    Application.Exit();
                }
            };
            timer.Start();
            var args=remove?new[]{"--uninstall"}:new string[0];
            var code=installer.EntryPoint.Invoke(null,new object[]{args});
            if(failure!=null)throw failure;
            Require(step==pages && expected.Equals(code),"Unexpected wizard completion or exit code.");
            Console.WriteLine("PASS "+mode+" | native setup exit "+expected);
        }
    }
    [STAThread] static int Main(string[] args){
        try{
            Require(args.Length==2 && new[]{"cancel","blocked","migrate","repair","uninstall-cancel","uninstall","busy"}
                .Contains(args[1]),"Expected a guest installer path and a supported action.");
            var file=GuestInstaller(args[0]);
            // Only the product process may hold its image during maintenance.
            bool standalone=args[1]=="uninstall" || args[1]=="migrate" || args[1]=="repair";
            var app=standalone?Assembly.Load(File.ReadAllBytes(file)):Assembly.LoadFile(file);
            GuestProduct.CheckNative(app);
            if(standalone){
                var original=Path.Combine(Guest,"ProfileSetup.exe");
                var installed=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Envesko","ChatGPT Launchers","ProfileSetup.exe");
                Require(file.Equals(args[1]=="migrate"?original:installed,IgnoreCase) &&
                    File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(Path.Combine(@"C:\PmInput","ProfileSetup.exe"))),
                    "Expected the original candidate at the guest setup path.");
                GuestStandalone.Run(file,args[1]);
                return 0;
            }
            Drive(app,args[1]);
            return 0;
        }catch(Exception ex){
            Console.WriteLine("FAIL "+ex.GetBaseException().Message);
            return 1;
        }
    }
}
