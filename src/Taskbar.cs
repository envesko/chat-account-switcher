using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.Threading;
public static class TaskbarProfile {
 [StructLayout(LayoutKind.Sequential,Pack=4)]
 struct Key { public Guid fmt; public uint id;
 public Key(uint n){fmt=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");id=n;} }
 [StructLayout(LayoutKind.Explicit,Size=24)]
 struct Value { [FieldOffset(0)] public ushort type; [FieldOffset(8)] public IntPtr ptr; }
 [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Store {
 void Count(out uint n); void At(uint n,out Key key);
 void GetValue(ref Key key,out Value val); void SetValue(ref Key key,ref Value val); void Commit();
 }
 [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out Store store);
 [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value val);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("shlwapi.dll",CharSet=CharSet.Unicode)] static extern int AssocQueryString(uint flags,uint kind,string name,string extra,System.Text.StringBuilder buffer,ref uint size);
 public static string Handler(uint k){
 uint size=2048; var b=new System.Text.StringBuilder((int)size);
 int hr=AssocQueryString(0x1000,k,"codex",null,b,ref size);return hr==0?b.ToString():hr.ToString("X");
 }
 static Store Open(IntPtr h){
 var id=typeof(Store).GUID; Store s; Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(h,ref id,out s));return s;
 }
 public static string Read(IntPtr h,uint n){
 var s=Open(h);
 try{return Read(s,n);}
 finally{Marshal.ReleaseComObject(s);}
 }
 static string Read(Store s,uint n){
 var key=new Key(n);Value v;
 s.GetValue(ref key,out v);
 try{return v.type==31?Marshal.PtrToStringUni(v.ptr):"";}finally{PropVariantClear(ref v);}
 }
 static void Set(Store s,uint n,string text){
 // Refocusing a window must not keep rewriting its taskbar properties.
 if(Read(s,n)==text)return;
 var key=new Key(n); var v=new Value{type=31,ptr=Marshal.StringToCoTaskMemUni(text)};
 try{s.SetValue(ref key,ref v);}finally{PropVariantClear(ref v);}
 }
 public static string AppId(string profileId) => "Envesko.ChatGPT."+profileId;
 public static void Apply(Process process,string root,string profileId,string label){
 IntPtr h=IntPtr.Zero;
 for(int i=0;i<120;i++){process.Refresh();h=process.MainWindowHandle;if(h!=IntPtr.Zero)break;Thread.Sleep(250);}
 uint pid;
 if(h==IntPtr.Zero || GetWindowThreadProcessId(h,out pid)==0 || pid!=process.Id)throw new InvalidOperationException("ChatGPT window unavailable.");
 string appId=AppId(profileId);
 var s=Open(h);
 try{
 Set(s,2,"\""+Path.Combine(root,"ChatDual.exe")+"\"");
 Set(s,3,Path.Combine(root,"Profile.ico")+",0");
 Set(s,4,"ChatGPT "+label);
 Set(s,5,appId);
 }finally{Marshal.ReleaseComObject(s);}
 if(Read(h,5)!=appId)throw new InvalidOperationException("Taskbar grouping unavailable.");
 }
}
