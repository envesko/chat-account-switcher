using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
#if SETUP_NATIVE
using Microsoft.Win32;
#endif

internal sealed class SetupPlan {
    sealed class Change {
        public string PathName {get;set;}
        public string Key {get;set;}
        public string Name {get;set;}
        public string Before {get;set;}
        public string After {get;set;}
        [ScriptIgnore] public byte[] Replacement;
    }
    sealed class Journal {
        public int Format {get;set;}=1;
        public List<Change> Steps {get;set;}=new List<Change>();
        public Dictionary<string,string> Originals {get;set;}=new Dictionary<string,string>();
    }
    readonly Journal changes=new Journal();
    readonly HashSet<string> allowed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> queued=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal readonly string Root,InstallDir;
    internal bool Preview=>SetupPayload.Preview;
    internal string Original(string name)=>Path.Combine(InstallDir,"Migration backup",name+".original");
    internal string Pending=>Path.Combine(InstallDir,"setup-pending.json");
    internal string Receipt=>Path.Combine(InstallDir,"setup-state.json");
    internal readonly List<Profile> Profiles,Unlisted;
    readonly Integration links;
    internal SetupPlan(string root){
        Root=Catalog.LocalRoot(root);
        InstallDir=Path.Combine(Root,"ChatGPT Launchers");
        links=new Integration(Root,Preview);
        var catalog=new Catalog(Root);
        Profiles=catalog.All;
        Unlisted=catalog.DetectLegacy();
        foreach(var p in Unlisted){
            foreach(string name in new[]{"ChatDual.exe","profile.integration"})allowed.Add(Path.Combine(p.Root(Root),name));
        }
        foreach(string name in SetupPayload.Programs){
            allowed.Add(Path.Combine(InstallDir,name));
            if(name!="ProfileSetup.exe")allowed.Add(Original(name));
        }
        allowed.Add(Receipt);
        allowed.Add(Path.Combine(InstallDir,"recovery.off"));
        foreach(var p in Profiles){
            foreach(string name in new[]{"ChatDual.exe","Profile.ico","profile.integration"})allowed.Add(Path.Combine(p.Root(Root),name));
        }
    }
    // Resolve a shortcut folder only when setup actually needs it. Recovery
    // reconstructs allowed paths from the catalog, never from journal input.
    readonly HashSet<string> resolved=new HashSet<string>();
    void AllowShortcuts(string kind){
        if(resolved.Contains(kind))return;
        if(kind!="StartMenu" && kind!="Desktop" && kind!="Startup")throw new InvalidDataException();
        if(kind=="Startup")allowed.Add(links.Link(kind,"Profile Manager - ChatGPT"));
        else {
            allowed.Add(links.Link(kind,SetupPayload.LegacyName));
            allowed.Add(links.Link(kind,SetupPayload.Name));
        }
        foreach(var p in Profiles)allowed.Add(links.Link(kind,"ChatGPT "+p.Name));
        resolved.Add(kind);
    }
    internal static string Fingerprint(string path){
        Integration.CheckFolder(Path.GetDirectoryName(path));
        if(!Integration.Exists(path))return null;
        if(new FileInfo(path).Length>32*1024*1024)throw new IOException("Unexpected file size.");
        return Integration.Digest(path);
    }
    internal void Put(string path,string expected,byte[] bytes){
        if(!allowed.Contains(path) || !queued.Add(path))throw new InvalidOperationException("Setup found conflicting file locations.");
        var before=Fingerprint(path);
        if(before!=expected)throw new IOException("A managed file changed.");
        string after=bytes==null?null:Integration.Digest(bytes);
        if(before==after)return;
        changes.Steps.Add(new Change{PathName=path,Before=before,After=after,Replacement=bytes});
    }
    internal bool ManagerLinkExists(string kind,string title)=>Fingerprint(links.Link(kind,title))!=null;
    internal void Shortcut(string kind,string title,string id,string target,string icon,bool wanted){
        AllowShortcuts(kind);
        string path=links.Link(kind,title);
        string before=Fingerprint(path);
        string description="ChatGPT Profiles / "+id;
        byte[] mock=Encoding.UTF8.GetBytes(description+"\n"+Path.GetFileName(target)+"\n");
        if(before!=null){
            bool owned=before==Integration.Digest(mock);
#if SETUP_NATIVE
            // Repair keeps a matching shortcut as-is. Removal also requires
            // the original icon so a user's customization survives uninstall.
            owned=Integration.NativeLink(path,target,wanted?null:icon,description,false);
#endif
            if(!owned){
                if(wanted)throw new InvalidOperationException("A shortcut named “"+title+"” already belongs to another app. Rename that shortcut and try again.");
                return;
            }
            if(wanted)return; // Preserve matching shortcut bytes and shell metadata.
        }
        byte[] data=null;
        if(wanted){
#if SETUP_NATIVE
            string temp=Path.Combine(InstallDir,"setup-"+Guid.NewGuid().ToString("N")+".lnk");
            try{
                Integration.NativeLink(temp,target,icon,description,true);
                data=File.ReadAllBytes(temp);
            }finally{if(File.Exists(temp))File.Delete(temp);}
#else
            data=mock;
#endif
        }
        Put(path,before,data);
    }

    string ValuePath(string key,string name){
        if(!SetupRegistry.Allowed(key,name))throw new InvalidDataException("Unknown Windows setting.");
        return Path.Combine(Root,"MockWindows","Registry",Integration.Digest(Encoding.UTF8.GetBytes(key+"\n"+name))+".value");
    }
    internal string ReadValue(string key,string name){
#if SETUP_NATIVE
        if(!SetupRegistry.Allowed(key,name))throw new InvalidDataException("Unknown Windows setting.");
        using(var sub=Registry.CurrentUser.OpenSubKey(key)){
            object value=sub?.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
            if(value==null)return null;
            if(sub.GetValueKind(name)!=RegistryValueKind.String)throw new IOException("Unexpected registration type.");
            return (string)value;
        }
#else
        string path=ValuePath(key,name);
        return Fingerprint(path)==null?null:File.ReadAllText(path);
#endif
    }
    internal void Value(string key,string name,string expected,string desired){
        if(!SetupRegistry.Allowed(key,name) || !queued.Add(key+"\n"+name))throw new InvalidDataException("Unknown or repeated registration.");
        changes.Steps.Add(new Change{Key=key,Name=name,Before=expected,After=desired});
    }
    void WriteValue(string key,string name,string value){
#if SETUP_NATIVE
        if(value!=null){
            using(var sub=Registry.CurrentUser.CreateSubKey(key))sub.SetValue(name,value,RegistryValueKind.String);
        }else{
            using(var sub=Registry.CurrentUser.OpenSubKey(key,true)){
                if(sub==null)return;
                sub.DeleteValue(name,false);
                if(sub.ValueCount!=0 || sub.SubKeyCount!=0 || key==@"Software\RegisteredApplications")return;
            }
            Registry.CurrentUser.DeleteSubKey(key,false);
        }
#else
        Replace(ValuePath(key,name),value==null?null:Encoding.UTF8.GetBytes(value));
#endif
    }
    static void Replace(string path,byte[] data,string expected=null,bool createOnly=false){
        var folder=Path.GetDirectoryName(path);
        Integration.CheckFolder(folder);
        if(data==null){
#if SETUP_NATIVE
            if(string.Equals(path,System.Reflection.Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase)){
                MaintenanceCleanup.Retire(path,expected);
                return;
            }
#endif
            File.Delete(path);
            return;
        }
        Directory.CreateDirectory(folder);
        Integration.CheckFolder(folder);
        string next=Path.Combine(folder,".setup-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var output=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                output.Write(data,0,data.Length);
                output.Flush(true);
            }
            if(!createOnly && Integration.Exists(path))ReplaceExisting(next,path,expected,data);
            else File.Move(next,path);
        }finally{if(File.Exists(next))File.Delete(next);}
    }
    // A scanner or another reader can briefly hold a just-restored launcher.
    // Only retry when Windows kept both names and both contents still match.
    static void ReplaceExisting(string staged,string path,string expected,byte[] data){
        const int SharingViolation=32,UnableToRemoveReplaced=1175;
        for(int attempt=0;;attempt++){
            try{File.Replace(staged,path,null);return;}
            catch(IOException ex)when(expected!=null && attempt<4 &&
                ((ex.HResult & 65535)==SharingViolation || (ex.HResult & 65535)==UnableToRemoveReplaced)){
                System.Threading.Thread.Sleep(75*(attempt+1));
                if(Fingerprint(path)!=expected || Fingerprint(staged)!=Integration.Digest(data))throw;
            }
        }
    }
    static JavaScriptSerializer Json()=>new JavaScriptSerializer{MaxJsonLength=64*1024*1024};
    string Current(Change c){
        if(c.Key!=null && c.PathName==null && SetupRegistry.Allowed(c.Key,c.Name))return ReadValue(c.Key,c.Name);
        if(c.Key==null && c.PathName!=null && allowed.Contains(c.PathName))return Fingerprint(c.PathName);
        throw new InvalidDataException("Unrecognized setup entry.");
    }
    void Write(Change c,string value,byte[] data,bool createOnly=false){
        if(c.Key!=null)WriteValue(c.Key,c.Name,value);
        else Replace(c.PathName,data,value==c.After?c.Before:c.After,createOnly);
        if(Current(c)!=value)throw new IOException("Could not verify setup change.");
    }
    bool GuardFile(Change c)=>string.Equals(c.PathName,Path.Combine(InstallDir,"ThreadGuard.exe"),StringComparison.OrdinalIgnoreCase);
    bool RetiresGuard(Change c,string desired)=>desired==null && (c.Key==SetupRegistry.GuardCommand || GuardFile(c));

    // Without a backup name Windows can lose the destination during a failed
    // replacement (1176). Only a journaled file replacement has two digests.
    static bool MissingReplacement(Change c,string value)=>value==null && c.PathName!=null &&
        c.Before!=null && c.Before!=c.After && c.After?.Length==64 && c.After.All(Uri.IsHexDigit);

    // Write the complete rollback record before touching any installed file. Repeated
    // launcher copies share one backup. Only managed files and named values participate.
    internal void Commit(Action<string> report){
        if(Integration.Exists(Pending))throw new InvalidOperationException("Finish recovery before making further changes.");
        if(changes.Steps.Count==0)return;
        bool retiresGuard=changes.Steps.Any(c=>RetiresGuard(c,c.After));
        if(retiresGuard)SetupRegistry.CheckGuardRemoval();
        foreach(var c in changes.Steps){
            if(Current(c)!=c.Before)throw new IOException("A setup target changed before installation.");
            if(c.Key!=null || c.Before==null || changes.Originals.ContainsKey(c.Before))continue;
            var original=File.ReadAllBytes(c.PathName);
            if(Integration.Digest(original)!=c.Before)throw new IOException("An application file changed during preparation.");
            changes.Originals.Add(c.Before,Convert.ToBase64String(original));
        }
        Replace(Pending,Encoding.UTF8.GetBytes(Json().Serialize(changes)));
        try{
            int n=0;
            foreach(var c in changes.Steps){
                if(Current(c)!=c.Before)throw new IOException("An installation target changed.");
                if(RetiresGuard(c,c.After))SetupRegistry.CheckGuardRemoval();
                Write(c,c.After,c.Replacement);
                report("Applied "+(++n)+" of "+changes.Steps.Count+" changes");
#if SETUP_TESTS
                AfterWrite?.Invoke(n);
#endif
            }
            foreach(var c in changes.Steps)
                if(Current(c)!=c.After)throw new IOException("Setup could not confirm the final files.");
            if(retiresGuard)SetupRegistry.CheckGuardRemoval();
            File.Delete(Pending);
#if SETUP_TESTS
        }catch(SimulatedExit){throw;
#endif
        }catch(Exception failure){
            try{Recover(report);}
            catch(Exception recovery){throw new InvalidOperationException("Setup stopped. Reopen the downloaded installer and choose Recover to finish restoring your previous setup.",new AggregateException(failure,recovery));}
            throw new InvalidOperationException("Setup could not finish. The previous files and settings were restored. Close any profile manager or setup windows and try again.",failure);
        }
    }
#if SETUP_TESTS
    internal Action<int> AfterWrite;
    internal sealed class SimulatedExit : Exception {}
#endif
    internal void Recover(Action<string> report){
        report("Restoring the previous setup");
        Integration.CheckFolder(InstallDir);
        if(!Integration.Exists(Pending) || new FileInfo(Pending).Length>64L*1024*1024)throw new InvalidDataException("Recovery data is unavailable.");
        var journal=Json().Deserialize<Journal>(File.ReadAllText(Pending));
        if(journal==null || journal.Format!=1 || journal.Steps==null || journal.Steps.Count==0 || journal.Originals==null)
            throw new InvalidDataException("Unrecognized setup record.");
        foreach(var kind in new[]{"StartMenu","Desktop","Startup"}){
            if(journal.Steps.All(c=>c.PathName==null || allowed.Contains(c.PathName)))break;
            // An inaccessible location stays outside the allowed set. Current
            // rejects any unresolved journal entry before the first write.
            try{AllowShortcuts(kind);}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        bool retiresGuard=false;
        var missingFiles=new HashSet<Change>();
        foreach(var c in journal.Steps){
            var value=Current(c);
            if(MissingReplacement(c,value))missingFiles.Add(c);
            else if(value!=c.Before && value!=c.After)
                throw new InvalidOperationException("A file changed since setup stopped. Recovery left that change in place. Keep the setup record for review.");
            if(value!=null && RetiresGuard(c,c.Before))retiresGuard=true;
            if(c.Key==null && c.Before!=null){
                var bytes=Convert.FromBase64String(journal.Originals[c.Before]);
                if(Integration.Digest(bytes)!=c.Before)throw new InvalidDataException("Incomplete setup backup.");
            }
        }
        // A choice in Windows can change while we undo registration. Remember
        // only matched Guard values and bytes so a late selection can be kept.
        if(retiresGuard)SetupRegistry.CheckGuardRemoval();
        var guard=new Stack<Change>();
        try{
            foreach(var c in journal.Steps.AsEnumerable().Reverse()){
                var value=Current(c);
                if(value==c.Before)continue;
                bool missing=missingFiles.Contains(c);
                if(value!=(missing?null:c.After))throw new IOException("A file changed during recovery.");
                if(retiresGuard && (GuardFile(c) || SetupRegistry.GuardValue(c.Key))){
                    SetupRegistry.CheckGuardRemoval();
                    if(GuardFile(c) && value!=null){
                        c.Replacement=File.ReadAllBytes(c.PathName);
                        if(Integration.Digest(c.Replacement)!=value)throw new IOException("Thread Guard changed during recovery.");
                    }
                    if(!missing)guard.Push(c);
                }
                Write(c,c.Before,c.Key==null && c.Before!=null?Convert.FromBase64String(journal.Originals[c.Before]):null,missing);
#if SETUP_TESTS
                AfterRollback?.Invoke();
#endif
            }
            if(retiresGuard)SetupRegistry.CheckGuardRemoval();
        }catch{
            // Never overwrite edits made by another application during rollback.
            foreach(var c in guard){
                if(Current(c)==c.Before)Write(c,c.After,c.Replacement,c.Before==null);
            }
            throw;
        }
        File.Delete(Pending);
    }
#if SETUP_TESTS
    internal Action AfterRollback;
#endif
}
