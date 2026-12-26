using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

// Names and artwork can change. Only the stable ID selects a storage directory.
internal sealed class Profile {
    public string Id { get; set; }
    public string Name { get; set; }
    public string Icon { get; set; } = "coast";
    public string Accent { get; set; } = "#008375";
    public bool Desktop { get; set; }
    public bool StartMenu { get; set; }
    public bool Startup { get; set; }
    public bool Archived { get; set; }

    // A snapshot remembers its prior value, so another manager's edit cannot
    // silently overwrite it. This field is never part of the on-disk record.
    internal string Original;
    public Profile Copy() => (Profile)MemberwiseClone();

    internal bool Legacy => Id=="Personal" || Id=="Business";
    internal void CheckId() {
        Guid value;
        if(!Legacy && (!Guid.TryParseExact(Id,"N",out value) || value==Guid.Empty || Id!=value.ToString("N")))
            throw new InvalidDataException("Invalid profile identifier.");
    }
    [ScriptIgnore]
    public string Marker {
        get {
            CheckId();
            if(Id=="Personal")return "Envesko-Codex-Isolated-v1";
            if(Id=="Business")return "Envesko-Chat-Second-v1";
            return "Envesko-Chat-Profile-v1/"+Id;
        }
    }
    public string Root(string baseDir) {
        CheckId();
        string parent=Catalog.LocalRoot(baseDir);
        if(Id=="Personal")return Path.Combine(parent,"Codex Desktop");
        if(Id=="Business")return Path.Combine(parent,"ChatGPT Second");
        return Path.Combine(parent,"Profiles",Id);
    }
}

internal sealed class Catalog {
    sealed class Document {
        public int Version { get; set; }
        public bool StartWithManager { get; set; }
        public List<Profile> Profiles { get; set; }
    }
    readonly string folder,file;
    public string BaseDir { get; }
    // A launch can be interrupted after Desktop starts but before the PID
    // record is renamed. Readers still verify the package, command and ticks.
    internal static string DesktopState(string root){
        string path=Path.Combine(root,"desktop.pid");
        return Regular(path+".pending",false)?path+".pending":path;
    }
    public Catalog(string baseDir) {
        BaseDir=LocalRoot(baseDir);
        folder=Path.Combine(BaseDir,"ChatGPT Launchers");
        file=Path.Combine(folder,"profiles.json");
    }
    internal static string LocalRoot(string path) {
        if(string.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path,@"\A[A-Za-z]:[\\/]") ||
           path.IndexOf(':',2)>=0 || path.Split('\\','/').Any(s=>s==".." || s=="."))
            throw new ArgumentException("Choose an absolute local folder for profiles.");
        string full=Path.GetFullPath(path);
        if(full.Length<=3)throw new ArgumentException("Choose a dedicated folder for profiles.");
        return full.TrimEnd(Path.DirectorySeparatorChar);
    }
    static bool Regular(string path,bool directory) {
        FileAttributes attrs;
        try { attrs=File.GetAttributes(path); }
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
        if((attrs & FileAttributes.ReparsePoint)!=0 || ((attrs & FileAttributes.Directory)!=0)!=directory)
            throw new IOException("The profile path is redirected or has the wrong type.");
        return true;
    }
    // Check every parent before descending. Never inspect account contents.
    static bool Folder(string path,bool create=false) {
        string parent=Path.GetDirectoryName(path);
        if(parent!=null && !Folder(parent,create))return false;
        if(Regular(path,true))return true;
        if(!create)return false;
        Directory.CreateDirectory(path);
        if(!Regular(path,true))throw new IOException("The profile folder could not be created.");
        return true;
    }
    // Readers coexist during ordinary launches. Setup takes exclusive access or
    // backs out immediately, without closing a manager, callback or update.
    internal static FileStream UseInstallation(string root,bool setup=false){
        string dir=Path.Combine(LocalRoot(root),"ChatGPT Launchers");
        if(!Folder(dir,setup))throw new DirectoryNotFoundException();
        string path=Path.Combine(dir,"maintenance.lock");
        Regular(path,false);
        FileStream lease;
        try{
            lease=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,setup?FileShare.None:FileShare.ReadWrite);
        }catch(IOException ex) when ((ex.HResult & 65535)==32){
            throw new InvalidOperationException(setup?
                "Chat Account Switcher, a connection or update recovery is still open. Try again once it finishes. Recovery may take two minutes to exit after the last profile closes.":
                "Chat Account Switcher setup is running. Wait for it to finish and try again.");
        }
        try{
            if(!setup && Regular(Path.Combine(dir,"setup-pending.json"),false))
                throw new InvalidOperationException("Reopen Chat Account Switcher Setup and choose Recover before opening profiles.");
            return lease;
        }catch{lease.Dispose();throw;}
    }
    public static string ValidateName(string input) {
        string name=(input??"").Trim().Normalize(NormalizationForm.FormC);
        if(name.Length<1 || name.Length>48 || name.EndsWith(".",StringComparison.Ordinal) ||
           name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Regex.IsMatch(name,@"[\p{Cc}\p{Cf}]") ||
           Regex.IsMatch(name,@"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9\u00b9\u00b2\u00b3]) *(?:\.|\z)",
                         RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            throw new ArgumentException("Use a valid Windows name between 1 and 48 characters.");
        return name;
    }
    static void Validate(Profile p) {
        if(p==null)throw new InvalidDataException("An empty profile cannot be loaded.");
        p.CheckId();
        p.Name=ValidateName(p.Name);
        if(!Regex.IsMatch(p.Icon??"", @"\A(?:coast|city|leaf|star|moon|bolt)\z"))
            throw new ArgumentException("Choose a profile icon.");
        if(!Regex.IsMatch(p.Accent??"", @"\A#[0-9A-Fa-f]{6}\z"))
            throw new ArgumentException("Choose a valid accent color.");
    }
    static void CheckUnique(Document doc,Profile p) {
        Validate(p);
        if(doc.Profiles.Any(x=>x!=p && x.Id==p.Id))
            throw new InvalidOperationException("That profile is already registered.");
        if(doc.Profiles.Any(x=>x!=p && StringComparer.OrdinalIgnoreCase.Equals(x.Name,p.Name)))
            throw new InvalidOperationException("That name is in use. Check archived profiles too.");
    }
    public bool Configured => Folder(folder) && Regular(file,false);
    static string Serialize(object value) => new JavaScriptSerializer().Serialize(value);
    Document Read() {
        if(!Configured)return new Document{Version=1,Profiles=new List<Profile>()};
        Document doc;
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
        using(var reader=new StreamReader(stream,Encoding.UTF8)) {
            doc=new JavaScriptSerializer().Deserialize<Document>(reader.ReadToEnd());
        }
        if(doc==null || doc.Version!=1 || doc.Profiles==null)
            throw new InvalidDataException("Unsupported profile settings. The saved file was left unchanged.");
        var ids=new HashSet<string>();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in doc.Profiles) {
            Validate(p);
            if(!ids.Add(p.Id) || !names.Add(p.Name))
                throw new InvalidDataException("Duplicate profiles in saved settings.");
            p.Original=Serialize(p);
        }
        return doc;
    }
    // The writer lock spans the fresh read, validation and same-directory
    // replacement. Other processes can still read the complete prior revision.
    internal FileStream Writer() {
        Folder(folder,true);
        string path=Path.Combine(folder,"profiles.lock");
        Regular(path,false);
        for(int i=0;;i++){
            try{return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
            catch(IOException ex) when ((ex.HResult & 65535)==32 && i<100){Thread.Sleep(20);}
        }
    }
    static void WriteNew(string path,string text) {
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            byte[] bytes=Encoding.UTF8.GetBytes(text);
            stream.Write(bytes,0,bytes.Length);
            stream.Flush(true);
        }
    }
#if !NATIVE
    internal void SeedExamples(){
        if(Folder(BaseDir))return;
        foreach(var id in new[]{"Personal","Business"}){
            var p=new Profile{Id=id};
            var root=p.Root(BaseDir);
            Folder(Path.Combine(root,"Home"),true);
            Folder(Path.Combine(root,"DesktopData"),true);
            WriteNew(Path.Combine(root,"profile.id"),p.Marker);
        }
    }
#endif
    void Change(Action<Document> operation) {
        using(Writer()){
            var doc=Read();
            operation(doc);
            string temp=Path.Combine(folder,"profiles-"+Guid.NewGuid().ToString("N")+".tmp");
            WriteNew(temp,Serialize(doc));
            try{
                if(Regular(file,false)) File.Replace(temp,file,null);
                else File.Move(temp,file);
            } finally { if(File.Exists(temp))File.Delete(temp); }
        }
    }
    public void Initialize() { if(!Configured)Change(doc=>{}); }
    public bool StartWithManager {
        get=>Read().StartWithManager;
        set=>Change(doc=>doc.StartWithManager=value);
    }
    public List<Profile> All => Read().Profiles;
    public List<Profile> Active => All.Where(p=>!p.Archived).ToList();

    enum Storage { Verified, Incomplete, Unknown }
    Storage CheckStorage(Profile profile) {
        if(profile==null)return Storage.Unknown;
        try{
            string path=profile.Root(BaseDir);
            string marker=Path.Combine(path,"profile.id");
            return Folder(path) && Regular(Path.Combine(path,"Home"),true) &&
                Regular(Path.Combine(path,"DesktopData"),true) && Regular(marker,false) &&
                new FileInfo(marker).Length<=128 && File.ReadAllText(marker)==profile.Marker
                ? Storage.Verified : Storage.Incomplete;
        }catch(IOException){return Storage.Unknown;}
        catch(UnauthorizedAccessException){return Storage.Unknown;}
        catch(InvalidDataException){return Storage.Unknown;}
    }
    public bool ValidateStorage(Profile profile)=>CheckStorage(profile)==Storage.Verified;
    // A busy or redirected folder is not evidence that a profile is missing.
    // The two built-in locations also belong to the migration and restore path.
    internal bool CanForget(Profile profile)=>!profile.Legacy && CheckStorage(profile)==Storage.Incomplete;
    internal void Forget(Profile shown) {
        Change(doc=>{
            var current=doc.Profiles.SingleOrDefault(p=>p.Id==shown.Id);
            if(current==null || current.Original!=shown.Original || !CanForget(current))
                throw new InvalidOperationException("The profile changed. Refresh the list and try again.");
            doc.Profiles.Remove(current);
        });
    }
    public List<Profile> DetectLegacy() {
        var known=All;
        var candidates=new[]{
            new Profile{Id="Personal",Name="Personal",Icon="coast",Accent="#008375"},
            new Profile{Id="Business",Name="Business",Icon="city",Accent="#6554CB"}
        };
        return candidates.Where(p=>known.All(x=>x.Id!=p.Id) && ValidateStorage(p)).ToList();
    }
    public void Import(Profile existing) {
        var copy=existing.Copy();
        Change(doc=>{
            CheckUnique(doc,copy);
            if(!copy.Legacy || !ValidateStorage(copy))
                throw new InvalidOperationException("This profile could not be verified. Its folder was left unchanged.");
            doc.Profiles.Add(copy);
        });
        existing.Original=Serialize(copy);
    }
    public Profile Add(Profile draft) {
        if(draft==null || !string.IsNullOrEmpty(draft.Id))throw new ArgumentException("A new profile must have a new identifier.");
        var p=draft.Copy();
        p.Id=Guid.NewGuid().ToString("N");
        Change(doc=>{
            CheckUnique(doc,p);
            string root=p.Root(BaseDir);
            Folder(Path.GetDirectoryName(root),true);
            if(Regular(root,true))throw new IOException("The profile location is already in use.");
            Folder(root,true);
            Folder(Path.Combine(root,"Home"),true);
            Folder(Path.Combine(root,"DesktopData"),true);
            WriteNew(Path.Combine(root,"profile.id"),p.Marker);
            doc.Profiles.Add(p);
        });
        p.Original=Serialize(p);
        return p;
    }
    public void Update(Profile profile,Action<Profile> beforeArchive=null) {
        var copy=profile.Copy();
        Change(doc=>{
            Validate(copy);
            int index=doc.Profiles.FindIndex(x=>x.Id==copy.Id);
            if(index<0 || copy.Original!=doc.Profiles[index].Original)
                throw new InvalidOperationException("The profile changed. Refresh before saving.");
            if(copy.Archived && !doc.Profiles[index].Archived)beforeArchive?.Invoke(doc.Profiles[index]);
            doc.Profiles[index]=copy;
            CheckUnique(doc,copy);
        });
        profile.Original=Serialize(copy);
    }
    // Unregister only. Profile folders, local history and sign-ins remain intact.
    public void Remove(string id,Action<Profile> beforeRemove=null) {
        Change(doc=>{
            var current=doc.Profiles.SingleOrDefault(p=>p.Id==id);
            if(current==null)throw new InvalidOperationException("This profile is no longer registered.");
            beforeRemove?.Invoke(current);
            doc.Profiles.Remove(current);
        });
    }
}
