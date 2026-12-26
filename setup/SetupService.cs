using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class SetupService {
    readonly string root;
    readonly SetupPayload payload;
    internal string Folder=>Path.Combine(root,"ChatGPT Launchers");
    static readonly byte[] Disabled=Encoding.ASCII.GetBytes("Profile Manager recovery disabled\n");
#if SETUP_TESTS
    internal Action<int> AfterWrite;
#endif
    internal SetupService(string root,SetupPayload payload){
        this.root=Catalog.LocalRoot(root);
        this.payload=payload;
    }
    SetupReceipt ReadReceipt(string path){
        if(!Integration.Exists(path))return null;
        if(new FileInfo(path).Length>65536)throw new InvalidDataException();
        var saved=new JavaScriptSerializer().Deserialize<SetupReceipt>(File.ReadAllText(path));
        if(saved==null || !(saved.Format==1 && saved.MigratedFrom==null ||
           saved.Format==2 && !string.IsNullOrEmpty(saved.MigratedFrom)) || saved.Files==null || saved.Options==null ||
           saved.Files.Count!=SetupPayload.Programs.Length || SetupPayload.Programs.Any(n=>!saved.Files.ContainsKey(n) ||
           saved.Files[n]==null || saved.Files[n].Length!=64 || !saved.Files[n].All(Uri.IsHexDigit)))
            throw new InvalidDataException("Unknown installation record.");
        return saved;
    }
    internal SetupInfo Inspect(){
        Integration.CheckFolder(Folder);
        var info=new SetupInfo{Version=payload.Version,Preview=SetupPayload.Preview};
        string pending=Path.Combine(Folder,"setup-pending.json");
        if(Integration.Exists(pending)){
            info.Interrupted=true;
            info.Revision=Integration.Digest(pending);
            return info;
        }
        string receipt=Path.Combine(Folder,"setup-state.json");
        var saved=ReadReceipt(receipt);
        var catalog=new Catalog(root);
        info.Count=catalog.All.Count;
        if(saved==null){
            var plan=new SetupPlan(root);
            info.Origin=LegacyBuild.Inspect(plan,catalog);
            if(info.Origin==null)return info;
            info.Migrate=true;
            info.Previous=info.Origin.Label;
            info.ExistingGuard=SetupRegistry.Existing(plan);
            info.Options.Recovery=true;
            info.Revision=info.Origin.Id+":"+SetupPlan.Fingerprint(Path.Combine(Folder,"profiles.json"));
            return info;
        }
        if(saved.MigratedFrom!=null){
            info.Origin=LegacyBuild.Find(saved.MigratedFrom);
            info.Migrated=true;
            info.ExistingGuard=!saved.Options.Guard && SetupRegistry.Existing(new SetupPlan(root));
        }
        info.Revision=Integration.Digest(receipt);
        info.Previous=saved.Version;
        info.Installed=true;
        info.Options=saved.Options;
        int order=SetupPayload.Order(payload.Version).CompareTo(SetupPayload.Order(info.Previous));
        info.Upgrade=order>0;
        info.Downgrade=order<0;
        return info;
    }
    internal void Apply(SetupInfo shown,SetupAction action,SetupOptions options,Action<string> report){
        report("Checking your installation");
        var catalog=new Catalog(root);
#if SETUP_NATIVE
        using var earlier=shown.Migrate || shown.Interrupted || (shown.Migrated && action==SetupAction.Remove)
            ?new LegacyLease(root):null;
#endif
        using(Catalog.UseInstallation(root,true))
        using(catalog.Writer()){
            var info=Inspect();
            var plan=new SetupPlan(root);
            if(shown.Revision!=info.Revision || shown.Count!=info.Count || shown.Interrupted!=info.Interrupted ||
                shown.Migrate!=info.Migrate || shown.ExistingGuard!=info.ExistingGuard ||
                shown.Version!=info.Version || info.Downgrade)
                throw new InvalidOperationException("The installation changed. Reopen setup to review the current version.");
            if(info.Interrupted){
                if(action!=SetupAction.Recover)throw new InvalidOperationException("Choose Recover first.");
                plan.Recover(report);
                SetupRegistry.Notify(plan.Preview);
                return;
            }
            bool remove=action==SetupAction.Remove;
            var offered=info.Migrate?SetupAction.Migrate:!info.Installed?SetupAction.Install:info.Upgrade?SetupAction.Upgrade:SetupAction.Repair;
            if(action!=offered && !(remove && info.Installed))
                throw new InvalidOperationException("Reopen setup and choose an available action.");
            if(info.ExistingGuard && options.Guard)
                throw new InvalidOperationException("The existing Thread Guard registration must stay independent of setup.");
            if(!remove)payload.CheckDesktop();
            var prior=ReadReceipt(plan.Receipt);
            bool restore=remove && info.Migrated;
            var originals=info.Origin?.Prepare(plan,info.Migrate,restore);
            var next=new SetupReceipt{Format=info.Origin==null?1:2,MigratedFrom=info.Origin?.Id,
                Version=payload.Version,Files=new Dictionary<string,string>(),Options=options};
            var launcher=restore?originals["ChatDual.exe"]:payload.Files["ChatDual.exe"];
            string originalSetup=null;
            foreach(var name in SetupPayload.Programs){
                string file=Path.Combine(Folder,name);
                string current=SetupPlan.Fingerprint(file);
                byte[] bytes=payload.Files[name];
                next.Files[name]=Integration.Digest(bytes);
                string expected=info.Migrate && name!="ProfileSetup.exe"?info.Origin.Hashes[name]:prior?.Files[name];
                if(current!=expected && (info.Migrate || current!=null))
                    throw new InvalidOperationException("A program file has changed outside setup. It was left in place. Check "+name+" before trying again.");
                if(name=="ProfileSetup.exe")originalSetup=current;
                else plan.Put(file,current,restore?originals[name]:remove?null:bytes);
            }
            // Keep the maintenance program in place until removal is otherwise ready.
            string off=Path.Combine(Folder,"recovery.off");
            string stamp=SetupPlan.Fingerprint(off);
            if(stamp!=null && (prior==null || stamp!=Integration.Digest(Disabled)))
                throw new InvalidOperationException("Setup found a different recovery preference file and left it in place.");
            plan.Put(off,stamp,remove || options.Recovery?null:Disabled);

            report("Checking profiles and shortcuts");
            string manager=Path.Combine(Folder,"ProfileManager.exe");
            string title=SetupPayload.NameFor(payload.Version);
            string oldTitle=prior==null?title:SetupPayload.NameFor(prior.Version);
            // Only retire a previous link when setup owned it and the target,
            // icon and description still match. Preserve pre-existing shortcuts.
            bool ManagerLink(string kind,string id,bool had,bool original,bool wanted){
                if(oldTitle!=title){
                    if(had && !original)plan.Shortcut(kind,oldTitle,id,manager,manager,false);
                    had=original=false;
                }
                if(wanted && !had)original=plan.ManagerLinkExists(kind,title);
                if(wanted || (had && !original))plan.Shortcut(kind,title,id,manager,manager,wanted);
                return original;
            }
            next.OriginalStartLink=ManagerLink("StartMenu","manager-start",prior!=null,prior?.OriginalStartLink==true,!remove);
            next.OriginalDesktopLink=ManagerLink("Desktop","manager-desktop",prior?.Options.Desktop==true,
                prior?.OriginalDesktopLink==true,!remove && options.Desktop);
            bool clear=remove && !restore;
            if(catalog.StartWithManager)
                plan.Shortcut("Startup","Profile Manager - ChatGPT","manager",manager,manager,!clear);
            foreach(var p in plan.Profiles){
                // Inspect already ruled out leftover launchers and registration
                // records. Reinstall the manager even if a retained folder vanished.
                if(action==SetupAction.Install && catalog.CanForget(p))continue;
                PlanProfile(catalog,plan,p,clear,launcher,info.Origin!=null,info.Migrate?info.Origin.Hashes["ChatDual.exe"]:null);
            }
            if(info.Origin!=null){
                string source=info.Migrate?info.Origin.Hashes["ChatDual.exe"]:prior.Files["ChatDual.exe"];
                foreach(var p in plan.Unlisted){
                    // A removed built-in profile can still have an independent shortcut.
                    // Maintain only the launcher we supplied. Never re-list the profile.
                    if(LegacyBuild.HasRecord(plan,p))
                        PlanProfile(catalog,plan,p,false,launcher,true,source,false);
                }
            }
            SetupRegistry.Plan(plan,info.Installed,info.Options.Guard,remove,options.Guard,payload.Version,info.Previous);
            string self=Path.Combine(Folder,"ProfileSetup.exe");
            plan.Put(self,originalSetup,remove?null:payload.Files["ProfileSetup.exe"]);
            if(restore)info.Origin.RetireBackup(plan);
            plan.Put(plan.Receipt,info.Migrate?null:info.Revision,remove?null:Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(next)));
#if SETUP_TESTS
            plan.AfterWrite=AfterWrite;
#endif
            report(remove?"Removing application files":"Preparing application files");
#if SETUP_NATIVE
            if(earlier!=null)LegacyLease.Check(root);
#endif
            plan.Commit(report);
            SetupRegistry.Notify(plan.Preview);
        }
    }

    void PlanProfile(Catalog catalog,SetupPlan plan,Profile p,bool remove,byte[] app,bool preserve,
                     string requiredLauncher,bool shortcuts=true){
        var dir=p.Root(root);
        string launcher=Path.Combine(dir,"ChatDual.exe");
        string icon=Path.Combine(dir,"Profile.ico");
        if(shortcuts)foreach(string kind in new[]{"StartMenu","Desktop","Startup"}){
            if(Integration.Wanted(p,kind))plan.Shortcut(kind,"ChatGPT "+p.Name,p.Id,launcher,icon,!remove);
        }
        if(!catalog.ValidateStorage(p)){
            // Never discard the setup receipt while a listed profile may still
            // have launcher files we cannot safely remove. Nothing is committed yet.
            string help=catalog.CanForget(p)
                ?"Restore the original folder or choose Forget profile in Chat Account Switcher before trying again."
                :"Restore the original folder and check its permissions before trying again.";
            throw new InvalidOperationException("The folder for “"+p.Name+"” is unavailable. "+help);
        }
        string record=Path.Combine(dir,"profile.integration");
        var previous=SetupPlan.Fingerprint(record);
        if(previous!=null && new FileInfo(record).Length>512)throw new InvalidDataException();
        string[] known=previous==null?new[]{p.Id,"",""}:File.ReadAllLines(record);
        if(known.Length!=3 || known[0]!=p.Id)
            throw new InvalidOperationException("A profile has an unrecognized launcher record. Its files were left in place.");
        string oldIcon=SetupPlan.Fingerprint(icon),oldExe=SetupPlan.Fingerprint(launcher);
        if((oldIcon!=null && oldIcon!=known[1]) || (oldExe!=null && oldExe!=known[2]) ||
           requiredLauncher!=null && (oldExe!=requiredLauncher || oldIcon==null))
            throw new InvalidOperationException("A profile has a launcher or icon changed outside the manager. Setup left the original files in place.");
        if(remove){
            plan.Put(launcher,oldExe,null);
            plan.Put(icon,oldIcon,null);
            plan.Put(record,previous,null);
            return;
        }
        var image=preserve && oldIcon!=null?File.ReadAllBytes(icon):Integration.IconBytes(p.Icon,p.Accent);
        if(preserve && oldIcon!=null && Integration.Digest(image)!=oldIcon)throw new IOException("The profile icon changed.");
        var body=p.Id+"\n"+Integration.Digest(image)+"\n"+Integration.Digest(app)+"\n";
        plan.Put(launcher,oldExe,app);
        if(shortcuts)plan.Put(icon,oldIcon,image);
        plan.Put(record,previous,Encoding.UTF8.GetBytes(body));
    }
}
