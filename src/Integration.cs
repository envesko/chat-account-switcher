using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
#if NATIVE
using System.Reflection;
using System.Runtime.InteropServices;
#endif

// The preview has no shell adapter compiled into it. All its simulated links
// are inert text files inside the caller's explicit sandbox.
internal sealed class Integration {
    readonly string baseDir;
    readonly bool simulate;
    static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    internal Integration(string baseDir, bool simulate) {
#if !NATIVE
        if (!simulate) throw new InvalidOperationException("This build only supports the offline preview.");
#endif
        this.baseDir=Catalog.LocalRoot(baseDir);
        this.simulate=simulate;
        CheckFolder(this.baseDir);
    }

    // Inspect each ancestor, including junctions. File.Exists would turn an
    // inaccessible file into a misleading “missing” result.
    internal static bool Exists(string path,bool directory=false) {
        FileAttributes a;
        try { a=File.GetAttributes(path); }
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
        if((a&FileAttributes.ReparsePoint)!=0 || ((a&FileAttributes.Directory)!=0)!=directory)
            throw new IOException("A profile or shortcut path was redirected or has the wrong type.");
        return true;
    }
    internal static void CheckFolder(string dir) {
        if(string.IsNullOrEmpty(dir) || !Path.IsPathRooted(dir)) throw new IOException("Folder unavailable.");
        string parent=Path.GetDirectoryName(dir);
        if(parent!=null)CheckFolder(parent);
        Exists(dir,true);
    }
    internal static string Digest(byte[] bytes) {
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
    }
    internal static string Digest(string path) {
        using(var file=File.OpenRead(path))
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
    }

    // Each managed file is prepared next to its final path. Move old names
    // aside only after all writes succeed. Never remove profile directories.
    sealed class Edit {
        internal readonly string PathName,Before;
        readonly Action<string> write;
        string staged,backup;
        bool applied;
        internal Edit(string path,string expected,Action<string> write) {
            PathName=path; Before=expected; this.write=write;
        }
        internal void Stage() {
            if(write==null)return;
            var dir=Path.GetDirectoryName(PathName);
            CheckFolder(dir);
            Directory.CreateDirectory(dir);
            CheckFolder(dir);
            var unique=Path.Combine(dir,".profile-"+Guid.NewGuid().ToString("N")+Path.GetExtension(PathName));
            if(Exists(unique))throw new IOException("A temporary file already exists.");
            staged=unique;
            write(staged);
        }
        internal void Apply() {
            CheckFolder(Path.GetDirectoryName(PathName));
            if((Exists(PathName)?Digest(PathName):null)!=Before)
                throw new IOException("A shortcut changed during the update. Please try again.");
            if(Before==null) File.Move(staged,PathName);
            else {
                backup=Path.Combine(Path.GetDirectoryName(PathName),Guid.NewGuid().ToString("N")+".previous");
                if(write==null) File.Move(PathName,backup);
                else File.Replace(staged,PathName,backup);
            }
            applied=true;
            staged=null;
        }
        internal void Undo() {
            if(!applied)return;
            if(backup==null)File.Delete(PathName);
            else if(write==null) File.Move(backup,PathName);
            else File.Replace(backup,PathName,null);
        }
        internal void Finish(bool committed) {
            // If rollback itself failed, keep the previous copy for recovery.
            string temporary=committed?backup:staged;
            if(temporary==null)return;
            try { File.Delete(temporary); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
    static void Commit(List<Edit> edits,Action finish=null) {
        bool committed=false;
        try {
            foreach(var edit in edits)edit.Stage();
            foreach(var edit in edits)edit.Apply();
            finish?.Invoke();
            committed=true;
        } catch {
            var failed=false;
            for(int i=edits.Count-1;i>=0;i--){
                try { edits[i].Undo(); } catch { failed=true; }
            }
            if(failed)throw new IOException("Shortcut rollback was incomplete. Check the previous files before retrying.");
            throw;
        } finally { foreach(var edit in edits)edit.Finish(committed); }
    }

    string Folder(string kind) {
        string dir;
        if(simulate)dir=Path.Combine(baseDir,"MockWindows",kind);
#if NATIVE
        else dir=Environment.GetFolderPath(kind=="Desktop"?Environment.SpecialFolder.DesktopDirectory:
            kind=="StartMenu"?Environment.SpecialFolder.Programs:Environment.SpecialFolder.Startup);
#else
        else throw new InvalidOperationException();
#endif
        CheckFolder(dir);
        return dir;
    }
    internal string Link(string kind,string title) {
        if(string.IsNullOrWhiteSpace(title) || title.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            title.EndsWith(" ",StringComparison.Ordinal) || title.EndsWith(".",StringComparison.Ordinal))
            throw new ArgumentException("Choose a valid shortcut name.");
        return Path.Combine(Folder(kind),title+(simulate?".shortcut":".lnk"));
    }

    // The description carries only the stable ID. Never use a filename or
    // display name alone to decide whether a link can be replaced or removed.
    void PlanLink(List<Edit> edits,string path,string id,string target,string icon,bool enabled) {
        string description="ChatGPT Profiles / "+id;
        string contents=description+"\n"+Path.GetFileName(target)+"\n";
        string before=Exists(path)?Digest(path):null;
        if(before!=null) {
            bool owned=simulate?File.ReadAllText(path)==contents:false;
#if NATIVE
            if(!simulate)owned=NativeLink(path,target,enabled?null:icon,description,false);
#endif
            if(!owned) {
                if(enabled)throw new IOException("A different shortcut is already using “"+Path.GetFileNameWithoutExtension(path)+"”. Choose another name.");
                return;
            }
        }
        if(!enabled) {
            if(before!=null)edits.Add(new Edit(path,before,null));
            return;
        }
        edits.Add(new Edit(path,before,temp=>{
            if(simulate)File.WriteAllText(temp,contents);
#if NATIVE
            else NativeLink(temp,target,icon,description,true);
#endif
        }));
    }
#if NATIVE
    // Late binding keeps WinForms builds free of an interop assembly or a
    // Microsoft.CSharp dependency. This method is absent in the preview.
    internal static bool NativeLink(string path,string target,string icon,string description,bool create) {
        object shell=null,link=null;
        try {
            Type shellType=Type.GetTypeFromProgID("WScript.Shell",true);
            shell=Activator.CreateInstance(shellType);
            link=shellType.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
            Type type=link.GetType();
            string Get(string key)=>(string)type.InvokeMember(key,BindingFlags.GetProperty,null,link,null);
            void Set(string key,string value)=>type.InvokeMember(key,BindingFlags.SetProperty,null,link,new object[]{value});
            if(!create){
                if(Get("Description")!=description || !Paths.Equals(Get("TargetPath"),target) ||
                   !string.IsNullOrEmpty(Get("Arguments")))return false;
                if(icon==null)return true;
                string location=Get("IconLocation")??"";
                int comma=location.LastIndexOf(',');
                return comma>0 && location.Substring(comma+1).Trim()=="0" &&
                       Paths.Equals(location.Substring(0,comma).Trim().Trim('"'),icon);
            }
            Set("TargetPath",target);
            Set("WorkingDirectory",Path.GetDirectoryName(target));
            Set("Description",description);
            Set("IconLocation",icon+",0");
            type.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
            return true;
        } finally {
            if(link!=null)Marshal.ReleaseComObject(link);
            if(shell!=null)Marshal.ReleaseComObject(shell);
        }
    }
#endif
    internal void ManagerStartup(bool enabled) {
        string dir=Path.Combine(baseDir,"ChatGPT Launchers");
        CheckFolder(dir);
        string target=Path.Combine(dir,"ProfileManager.exe");
        if(!simulate && enabled && !Exists(target))throw new IOException("The profile manager is missing.");
        var edits=new List<Edit>();
        PlanLink(edits,Link("Startup","Profile Manager - ChatGPT"),"manager",target,target,enabled);
        Commit(edits);
    }
    internal static bool Wanted(Profile p,string kind) {
        return p!=null && !p.Archived && (kind=="Desktop"?p.Desktop:kind=="StartMenu"?p.StartMenu:p.Startup);
    }

#if NATIVE
    // Independent shortcuts can still use either built-in location after the
    // profile is hidden. Setup recognizes these two locations during restoration.
    bool HasMigrationBackup(){
        var folder=Path.Combine(baseDir,"ChatGPT Launchers","Migration backup");
        CheckFolder(folder);
        return Exists(Path.Combine(folder,"ChatDual.exe.original"));
    }
#endif
    // An incomplete folder cannot establish ownership of its files. Only
    // remove independently verified shortcuts, rolling back if the list changed.
    internal void ForgetShortcuts(Profile p,Action forget) {
        string root=p.Root(baseDir);
        var edits=new List<Edit>();
        foreach(string kind in new[]{"Desktop","StartMenu","Startup"}){
            if(Wanted(p,kind))PlanLink(edits,Link(kind,"ChatGPT "+p.Name),p.Id,
                Path.Combine(root,"ChatDual.exe"),Path.Combine(root,"Profile.ico"),false);
        }
        Commit(edits,forget);
    }
    internal void Sync(Profile current,Profile previous=null) {
        var p=current??previous;
        if(p==null || previous!=null && previous.Id!=p.Id)throw new ArgumentException("Profile identity changed.");
        string root=p.Root(baseDir);
        if(!new Catalog(baseDir).ValidateStorage(p))throw new IOException("Profile storage could not be verified.");
        string exe=Path.Combine(root,"ChatDual.exe"),icon=Path.Combine(root,"Profile.ico");
        var edits=new List<Edit>();
        if(current!=null && !current.Archived) PlanFiles(edits,p,root,icon,exe);
#if NATIVE
        if(!simulate && current==null && !(p.Legacy && HasMigrationBackup())){
            // Once unlisted the profile cannot be found by later maintenance.
            // Remove only launcher artifacts recorded as ours, never the profile data.
            string record=Path.Combine(root,"profile.integration");
            if(Exists(record)){
                string stamp=Digest(record);
                var files=File.ReadAllLines(record);
                if(files.Length!=3 || files[0]!=p.Id)throw new IOException("Unknown profile integration record.");
                if(Exists(exe) && Digest(exe)==files[2])edits.Add(new Edit(exe,files[2],null));
                if(Exists(icon) && Digest(icon)==files[1])edits.Add(new Edit(icon,files[1],null));
                edits.Add(new Edit(record,stamp,null));
            }
        }
#endif
        foreach(string kind in new[]{"Desktop","StartMenu","Startup"}) {
            string from=Wanted(previous,kind)?Link(kind,"ChatGPT "+previous.Name):null;
            string to=Wanted(current,kind)?Link(kind,"ChatGPT "+current.Name):null;
            if(from!=null && !Paths.Equals(from,to))PlanLink(edits,from,p.Id,exe,icon,false);
            if(to!=null)PlanLink(edits,to,p.Id,exe,icon,true);
        }
        Commit(edits);
    }
    void PlanFiles(List<Edit> edits,Profile p,string root,string icon,string exe) {
        // A compact ownership record protects user files in imported folders.
        var record=Path.Combine(root,"profile.integration");
        string old=Exists(record)?Digest(record):null;
        string[] known=old==null?new[]{p.Id,"",""}:File.ReadAllLines(record);
        if(known.Length!=3 || known[0]!=p.Id)throw new IOException("Unknown profile integration record.");
        byte[] image=IconBytes(p.Icon,p.Accent);
        string newIcon=Digest(image),oldIcon=Exists(icon)?Digest(icon):null;
        if(oldIcon!=null && oldIcon!=known[1] && oldIcon!=newIcon)
            throw new IOException("Profile.ico was modified outside the profile manager.");
        if(newIcon!=oldIcon)edits.Add(new Edit(icon,oldIcon,t=>File.WriteAllBytes(t,image)));
        string newExe=known[2];
#if NATIVE
        if(!simulate) {
            string folder=Path.Combine(baseDir,"ChatGPT Launchers");CheckFolder(folder);
            var source=Path.Combine(folder,"ChatDual.exe");
            if(!Exists(source))throw new IOException("The profile launcher is missing.");
            newExe=Digest(source);
            string oldExe=Exists(exe)?Digest(exe):null;
            if(oldExe!=newExe) {
                if(oldExe!=null && oldExe!=known[2]) {
                    // Only upgrade the two existing verified launcher builds.
                    const string legacy="0A0B131183049DAB5096230750B116EBB2CBE116AC46855F27583045890983AB";
                    if((p.Id!="Personal"&&p.Id!="Business")||oldExe!=legacy)
                        throw new IOException("An unfamiliar launcher is already present. It was left untouched.");
                    string backup=Path.Combine(root,"ChatDual.before-manager.bak");
                    if(!Exists(backup))edits.Add(new Edit(backup,null,t=>File.Copy(exe,t)));
                    else if(Digest(backup)!=legacy)throw new IOException("Existing launcher backup does not match.");
                }
                edits.Add(new Edit(exe,oldExe,t=>{
                    File.Copy(source,t);
                    if(Digest(t)!=newExe)throw new IOException("Launcher changed during copy.");
                }));
            }
        }
#endif
        byte[] body=System.Text.Encoding.UTF8.GetBytes(p.Id+"\n"+newIcon+"\n"+newExe+"\n");
        if(old!=Digest(body))edits.Add(new Edit(record,old,t=>File.WriteAllBytes(t,body)));
    }

    internal static byte[] IconBytes(string icon,string accent) {
        // PNG-compressed ICO frames for common Windows taskbar and scaling sizes.
        int[] sizes={16,20,24,32,40,48,64,96,128,256};
        using(var output=new MemoryStream())
        using(var index=new BinaryWriter(output))
        using(var frames=new MemoryStream()) {
            index.Write((ushort)0);index.Write((ushort)1);index.Write((ushort)sizes.Length);
            foreach(int size in sizes) {
                using(var bitmap=Avatar(icon,accent,size))
                using(var png=new MemoryStream()) {
                    bitmap.Save(png,ImageFormat.Png);
                    byte dimension=size==256?(byte)0:(byte)size;
                    index.Write(dimension);index.Write(dimension);
                    index.Write((ushort)0);index.Write((ushort)1);index.Write((ushort)32);
                    index.Write((int)png.Length);index.Write(6+16*sizes.Length+(int)frames.Length);
                    png.WriteTo(frames);
                }
            }
            frames.WriteTo(output);
            return output.ToArray();
        }
    }

    static Color Blend(Color a,Color b,float portion) =>
        Color.FromArgb((int)(a.R+(b.R-a.R)*portion),(int)(a.G+(b.G-a.G)*portion),(int)(a.B+(b.B-a.B)*portion));
    internal static Bitmap Avatar(string icon,string accent,int size) {
        if(size<1 || size>512)throw new ArgumentOutOfRangeException(nameof(size));
        if(accent==null || !Regex.IsMatch(accent,@"\A#[0-9a-fA-F]{6}\z"))throw new ArgumentException("Invalid accent color.");
        var tone=ColorTranslator.FromHtml(accent);
        var night=Color.FromArgb(12,19,43);
        var snow=Color.FromArgb(247,254,255);
        var gold=Color.FromArgb(255,229,155);
        var tint=Blend(tone,snow,.40f);
        var shade=Blend(tone,night,.58f);
        bool scene=icon=="coast" || icon=="city";
        int resolution=Math.Max(192,size*3);
        using(var art=new Bitmap(resolution,resolution))
        using(var g=Graphics.FromImage(art))
        using(var clip=Artwork.Round(new RectangleF(0,0,64,64),16))
        using(var wash=new LinearGradientBrush(new Point(0,0),new Point(22,44),
            scene?Blend(tone,snow,.3f):Blend(tone,night,.19f),scene?Blend(gold,snow,.26f):shade)) {
            g.ScaleTransform(resolution/64f,resolution/64f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.SetClip(clip);
            g.FillRectangle(wash,0,0,64,64);
            void Rect(Color c,int x,int y,int w,int h){using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,h);}
            void Dot(Color c,int x,int y,int d){using(var b=new SolidBrush(c))g.FillEllipse(b,x,y,d,d);}
            void Shape(Color c,params int[] points){
                var polygon=new Point[points.Length/2];
                for(int i=0;i<polygon.Length;i++)polygon[i]=new Point(points[i*2],points[2*i+1]);
                using(var b=new SolidBrush(c))g.FillPolygon(b,polygon);
            }
            void Gleam(Color c,int x,int y,int r){
                using(var path=new GraphicsPath())
                using(var brush=new SolidBrush(c)){
                    path.AddBezier(x-r,y,x-2,y-2,x-2,y-2,x,y-r);
                    path.AddBezier(x,y-r,x+2,y-2,x+2,y-2,x+r,y);
                    path.AddBezier(x+r,y,x+2,y+2,x+2,y+2,x,y+r);
                    path.AddBezier(x,y+r,x-2,y+2,x-2,y+2,x-r,y);
                    g.FillPath(brush,path);
                }
            }
            switch(icon) {
                case "coast":
                    Dot(Blend(snow,gold,.4f),37,10,15);
                    Shape(Blend(tone,tint,.48f),0,30,12,21,37,37,55,25,65,29,65,64,0,64);
                    Shape(tone,0,23,14,31,25,42,43,42,65,32,65,65,0,65);
                    Rect(tint,0,41,64,23);
                    Shape(gold,34,41,53,41,39,45,47,46,31,50,41,52,20,58,33,62,29,65,8,65,23,62,13,58,34,52,25,50,41,46,33,45);
                    Shape(shade,0,35,27,46,0,53);
                    Shape(Blend(shade,night,.32f),65,35,45,48,35,55,7,65,65,65);
                    for(int i=0;i<3;i++) {
                        int x=3+i*6,y=18+i*5;
                        Shape(shade,x,y,x+5,y+15,x+2,y+14,x+7,y+23,x-7,y+23,x-2,y+14,x-5,y+15);
                    }
                    break;
                case "city":
                    Dot(gold,9,12,17);
                    Rect(tint,0,35,64,30); Rect(tint,21,25,10,20); Rect(tint,51,22,10,22);
                    Shape(tone,29,17,43,10,43,64,29,64);
                    Shape(shade,43,10,50,17,50,64,43,64);
                    Rect(Blend(tone,shade,.2f),3,31,13,34);
                    Rect(shade,16,38,16,27);
                    Rect(Blend(shade,night,.42f),43,43,22,22);
                    Rect(Blend(shade,night,.42f),0,51,22,14);
                    for(int i=0;i<3;i++){
                        Rect(Blend(tint,snow,.3f),32+i*4,21,2,16);
                        Rect(gold,6+i*4,35,2,3); Rect(tint,6+i*4,42,2,3);
                        Rect(tint,19+i*4,43,2,14); Rect(gold,47+i*5,48,3,3);
                        Rect(tint,47+i*5,55,3,3);
                    }
                    break;
                case "leaf":
                    using(var leaf=new GraphicsPath())
                    using(var vein=new Pen(shade,2.4f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                    using(var brush=new LinearGradientBrush(new Point(44,10),new Point(26,48),snow,Blend(tint,snow,.5f))) {
                        leaf.AddBezier(18,45,5,18,31,21,49,11);
                        leaf.AddBezier(49,11,51,31,42,55,18,45);
                        g.FillPath(brush,leaf);
                        g.DrawBezier(vein,14,50,20,37,30,34,41,24);
                        g.DrawLine(vein,27,35,27,28);
                        g.DrawLine(vein,26,36,35,37);
                    }
                    Gleam(gold,15,16,6);
                    break;
                case "star":
                    Gleam(snow,29,34,23);Gleam(gold,47,15,9);
                    Dot(tint,12,16,4);Dot(gold,45,47,5);
                    break;
                case "moon":
                    using(var moon=new GraphicsPath()) {
                        moon.AddBezier(37,11,13,5,2,39,24,51);
                        moon.AddBezier(24,51,40,60,53,45,54,34);
                        moon.AddBezier(54,34,32,47,20,20,37,11);
                        using(var brush=new SolidBrush(snow))g.FillPath(brush,moon);
                    }
                    Gleam(gold,44,21,9);Dot(tint,19,10,3);Dot(gold,51,47,3);
                    break;
                case "bolt":
                    using(var pen=new Pen(Color.FromArgb(95,snow),1.5f))g.DrawEllipse(pen,9,9,46,46);
                    Shape(gold,38,5,13,37,27,37,23,59,51,26,36,26);
                    Shape(snow,38,5,13,37,27,37,36,26);
                    break;
                default: throw new ArgumentException("Unknown profile icon.");
            }
            var result=new Bitmap(size,size);
            using(var target=Graphics.FromImage(result)){
                target.InterpolationMode=InterpolationMode.HighQualityBicubic;
                target.PixelOffsetMode=PixelOffsetMode.HighQuality;
                target.DrawImage(art,new Rectangle(0,0,size,size));
            }
            return result;
        }
    }
}
