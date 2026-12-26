using System;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows.Forms;
using System.Threading;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;

internal static partial class WindowCheck {
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,int flags,uint access,IntPtr security);
    [DllImport("kernel32")]static extern uint GetCurrentThreadId();
    [DllImport("user32")]static extern IntPtr GetThreadDesktop(uint thread);
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(IntPtr obj,int kind,StringBuilder data,int n,out int size);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Startup {
        public int cb; public string reserved,desktop,title;
        public int x,y,width,height,cols,lines,fill,flags;
        public short show,length;
        public IntPtr extra,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Child { public IntPtr process,thread;public int pid,tid; }
    [DllImport("kernel32",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern bool CreateProcess(string app,StringBuilder args,IntPtr ps,IntPtr ts,bool inherit,int flags,IntPtr env,string cwd,ref Startup startup,out Child child);
    [DllImport("kernel32")]static extern int WaitForSingleObject(IntPtr h,int ms);
    [DllImport("kernel32",SetLastError=true)]static extern bool TerminateProcess(IntPtr h,uint exitCode);
    [DllImport("kernel32")]static extern bool GetExitCodeProcess(IntPtr h,out int code);
    [DllImport("kernel32")]static extern bool CloseHandle(IntPtr h);
    [DllImport("user32")]static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr w,StringBuilder buf,int size);
    [DllImport("user32")]static extern IntPtr SendMessage(IntPtr w,int message,IntPtr wp,IntPtr lp);
    [DllImport("user32")]static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32")]static extern int ReleaseDC(IntPtr w,IntPtr dc);
    [DllImport("gdi32")]static extern bool BitBlt(IntPtr dst,int x,int y,int width,int height,IntPtr src,int sx,int sy,int op);
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static object Make(Assembly app,string type,params object[] args)=>Activator.CreateInstance(app.GetType(type,true),Flags,null,args,null);
    static IEnumerable<Control> Children(Control c) {
        foreach(Control child in c.Controls){yield return child;foreach(var d in Children(child))yield return d;}
    }
    static Bitmap Paint(Control c,bool direct){
        var size=c.ClientSize;
        var b=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(b)){
            g.Clear(Color.Black);
            var h=g.GetHdc();
            try{
                if(direct){
                    var screen=GetDC(c.Handle);
                    try{
                        if(screen==IntPtr.Zero||!BitBlt(h,0,0,b.Width,b.Height,screen,0,0,0x00cc0020))
                            throw new Exception("Cannot read test window");
                    }finally{ReleaseDC(c.Handle,screen);}
                } else SendMessage(c.Handle,15,h,IntPtr.Zero); // WM_PAINT into a clean test surface.
            }finally{g.ReleaseHdc(h);}
        }
        return b;
    }
    static void Flush(Form f){
        f.Invalidate(true);f.Update();Application.DoEvents();
        Thread.Sleep(80);Application.DoEvents();
    }
    static string Title(Form f){
        var text=new StringBuilder(255);
        GetWindowText(f.Handle,text,text.Capacity);
        return text.ToString();
    }
    static int mismatches=0,checks=0;
    static void Report(bool ok,string reason){
        ++checks;
        if(!ok){Console.WriteLine("FAIL "+reason);mismatches++;}
    }
    static void TestWindow(Form window,string path,string name,string title){
        using(window){
            window.ShowInTaskbar=false;
            window.Show();
            Flush(window);
            Report(Title(window)==title && window.AccessibleName==title,name+" title = "+Title(window));
            Report(!string.IsNullOrWhiteSpace(window.AccessibilityObject.Description),name+" accessible purpose");
            foreach(var control in Children(window).Where(c=>c.Visible && (c is ButtonBase || c is TextBox)))
                Report(!string.IsNullOrWhiteSpace(control.AccessibilityObject.Name),name+" missing accessible name for "+control.GetType().Name);
            var buttons=Children(window).OfType<ButtonBase>().Where(c=>c.Visible && c.Top>=0 && c.Bottom<=c.Parent.ClientSize.Height).ToArray();
            Report(buttons.Length>0,name+" controls");
            foreach(var state in new[]{"rest","hover","leave"}){
                if(state!="rest"){
                    var target=buttons.FirstOrDefault(c=>c.Text=="Personal")??buttons.FirstOrDefault(c=>c.Enabled);
                    if(target!=null)target.GetType().GetMethod(state=="hover"?"OnMouseEnter":"OnMouseLeave",Flags).Invoke(target,new object[]{EventArgs.Empty});
                }
                Flush(window);
                if(state=="hover"){
                    // DWM owns the title bar. Read its text through GetWindowText and
                    // keep only the client pixels for visual review.
                    Console.WriteLine(name+" title = "+Title(window));
                    using(var direct=Paint(window,true))direct.Save(path+"-"+name+"-client.png");
                }
                foreach(var c in buttons){
                    using(var pixels=Paint(c,true))using(var paint=Paint(c,false)){
                        int dark=0,missing=0;
                        for(int y=2;y<c.Height-1;y+=3)
                        for(int x=2;x<c.Width-1;x+=3){
                            if((pixels.GetPixel(x,y).ToArgb() & 0xffffff)==0)dark++;
                            if((paint.GetPixel(x,y).ToArgb() & 0xffffff)==0)missing++;
                        }
                        Report(dark==0,name+" "+c.Text+" "+state+" black in window "+dark);
                        Report(missing==0,name+" "+c.Text+" "+state+" black on WM_PAINT "+missing);
                    }
                }
            }
            window.Hide();
        }
    }
    static string CreateFixture(){
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"windows-"+Guid.NewGuid().ToString("N"));
        var store=new Catalog(root);
        store.SeedExamples();
        var samples=store.DetectLegacy();
        if(samples.Count!=2)throw new InvalidOperationException("Expected two sample profiles.");
        foreach(var p in samples){
            store.Import(p);
            // The native manager expects a launcher file to recognize a closed profile.
            // Leave an empty marker, with no executable content or desktop.pid.
            using(File.Open(Path.Combine(p.Root(root),"ChatDual.exe"),FileMode.CreateNew)){}
        }
        return root;
    }
    static int Check(string[] args){
        Application.EnableVisualStyles();
        var app=Assembly.LoadFile(Path.GetFullPath(args[0]));
        var profiles=Make(app,"Profiles",CreateFixture());
        object Style(string mode)=>Make(app,"Style",Enum.Parse(app.GetType("Appearance"),mode),1f,1f);
        var catalog=profiles.GetType().GetField("Store",Flags).GetValue(profiles);
        var people=catalog.GetType().GetProperty("Active",Flags).GetValue(catalog);
        var sample=((System.Collections.IList)people)[0];
        System.Collections.IList Rows()=>(System.Collections.IList)profiles.GetType().GetMethod("Rows",Flags).Invoke(profiles,null);
        var closed=Rows();
        var mixed=Rows();
        // Only the reconnect picker sees a running sample. No process or callback is started.
        var running=Make(app,"Snapshot",Enum.Parse(app.GetType("ProfileStatus"),"Running"),"synthetic-window");
        mixed[0]=Make(app,"Row",sample,running);
        var read=app.GetType("Links").GetMethod("Read",Flags|BindingFlags.Static);
        var connections=read.Invoke(null,new object[]{"codex://settings/connections"});
        var reconnect=read.Invoke(null,new object[]{"codex://connector/oauth_callback/example?state=sample"});
        CheckDesktopAccess(app,profiles,reconnect,mixed,closed);
        foreach(string mode in new[]{"Dark","Light"}){
            void Test(string type,params object[] data){
                TestWindow((Form)Make(app,type,data),args[1],type+"-"+mode,type=="RecoveryWindow"?"ChatGPT Update":"Chat Account Switcher");
            }
            Test("ManagerWindow",profiles,Style(mode));
            Test("SetupGuide",profiles,Style(mode),null);
            // Pass an explicit generated snapshot. Never probe the host or open Settings.
            var example=app.GetType("Health").GetMethod("Example",Flags|BindingFlags.Static);
            var status=example.Invoke(null,example.GetParameters().Select(p=>p.DefaultValue).ToArray());
            Test("ConnectionCheck",profiles,Style(mode),status);
            Test("ReportPage",status,Style(mode));
            Test("Editor",profiles,sample,Style(mode));
            Test("Options",sample,false,Style(mode));
            Test("Registration",people,Style(mode));
            Test("Preferences",profiles,Style(mode));
            Test("Removal",sample,Style(mode),false);
            TestWindow((Form)Make(app,"Removal",sample,Style(mode),true),args[1],"Forget-"+mode,"Chat Account Switcher");
            Test("Chooser",connections,Style(mode),closed);
            var picker=(Form)Make(app,"Chooser",reconnect,Style(mode),mixed);
            var choices=Children(picker).OfType<Button>().ToArray();
            Report(choices.Any(c=>c.Text=="Personal" && c.Enabled) && choices.Any(c=>c.Text=="Business" && !c.Enabled),
                "Reconnect must offer only the running sample.");
            TestWindow(picker,args[1],"Reconnect-"+mode,"Chat Account Switcher");
            Test("RecoveryWindow",new string[]{"Personal","Business"},Style(mode));
            Test("Notice","Test notice","Test message",Style(mode),false);
        }
        Console.WriteLine("Verified "+checks+" native caption, accessibility, visibility and pixel checks. Mismatches "+mismatches);
        return mismatches==0?0:1;
    }
    // This handle comes directly from CreateProcess. Never reopen a PID or
    // terminate any other program when a private desktop check fails.
    static void StopChild(IntPtr process){
        int state=WaitForSingleObject(process,0);
        if(state==0)return;
        if(state!=258)throw new InvalidOperationException("Could not check the test process.");
        if(!TerminateProcess(process,4) && WaitForSingleObject(process,0)!=0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if(WaitForSingleObject(process,5000)!=0)throw new TimeoutException("Test process did not stop.");
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==3){
            var actual=new StringBuilder(256);
            if(!args[2].StartsWith("ProfilesTest") || !GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()),2,actual,512,out int bytes) || actual.ToString()!=args[2])return 5;
            if(args[0]=="timeout-probe"){Thread.Sleep(5000);return 7;}
            using(var report=File.CreateText(args[1]+".txt")){
                Console.SetOut(report);
                try{
#if SETUP_FLOW
                    if(args[0]=="setup" || args[0]=="migration" || args[0]=="migration-cancel")return SetupFlow(args[1],args[0]);
#endif
                    return args[0]=="preview"?PreviewFlow(args[1]):Check(args);
                }catch(Exception ex){Console.WriteLine(ex);return 1;}
            }
        }
        if(args.Length!=2)return 8;
        bool probe=args[0]=="timeout-probe";
#if SOCKET_SAMPLE
        if(!probe)CheckSocketCounters();
#endif
        string name="ProfilesTest"+Guid.NewGuid().ToString("N");
        var isolated=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0x87,IntPtr.Zero);
        if(isolated==IntPtr.Zero){Console.WriteLine("Private desktop unavailable "+Marshal.GetLastWin32Error());return 2;}
        try{
            string self=Assembly.GetExecutingAssembly().Location;
            var cmd=new StringBuilder(string.Join(" ",new[]{self,args[0],args[1],name}.Select(a=>"\""+a+"\"")));
            var start=new Startup{cb=Marshal.SizeOf(typeof(Startup)),desktop=name};
            if(!CreateProcess(self,cmd,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,null,ref start,out Child child)){
                Console.WriteLine("Test desktop startup failed "+Marshal.GetLastWin32Error());return 3;
            }
            try{
                bool timedOut;
                try{
#if SOCKET_SAMPLE
                    if(!probe)SampleChild(child,args[0]);
#endif
                    timedOut=WaitForSingleObject(child.process,probe?200:60000)!=0;
                }finally{StopChild(child.process);}
                if(probe){
                    if(!timedOut || WaitForSingleObject(child.process,0)!=0 ||
                        !GetExitCodeProcess(child.process,out int code) || code!=4){
                        Console.WriteLine("Timed out test child did not exit with the cleanup code.");return 9;
                    }
                    Console.WriteLine("Verified private test child cleanup after timeout.");return 0;
                }
                if(timedOut)return 4;
                if(!GetExitCodeProcess(child.process,out int result))return 6;
                if(File.Exists(args[1]+".txt"))Console.WriteLine(File.ReadAllText(args[1]+".txt"));
                Console.WriteLine("Test process code "+result);return result;
            }finally{CloseHandle(child.thread);CloseHandle(child.process);}
        }finally{CloseDesktop(isolated);}
    }
}
