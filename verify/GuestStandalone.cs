using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Automation;

// Called only after GuestWizard has verified the Windows Sandbox account,
// synthetic guest marker, exact source/installed path and installer identity.
internal static class GuestStandalone {
    static void CheckOptions(AutomationElement window,AutomationElement[] controls,string action){
        if(!controls.Any(c=>c.Current.Name.Contains("Thread Guard is already registered.")) ||
            (action=="Migrate" && !controls.Any(c=>c.Current.Name.StartsWith("2 profiles found.",StringComparison.Ordinal))))
            throw new InvalidOperationException("Unexpected installation or migration source.");
        var boxes=window.FindAll(TreeScope.Descendants,new PropertyCondition(
            AutomationElement.ControlTypeProperty,ControlType.CheckBox)).Cast<AutomationElement>().ToArray();
        bool Option(string label,ToggleState value)=>boxes.Any(c=>c.Current.Name==label &&
            ((TogglePattern)c.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState==value);
        if(boxes.Length!=2 || !Option("Reopen profiles after updates",ToggleState.On) ||
            !Option("Create a desktop shortcut",ToggleState.Off))
            throw new InvalidOperationException("Unexpected setup options.");
    }
    static void Click(Process child,string heading,string action){
        var elapsed=Stopwatch.StartNew();
        var pid=new PropertyCondition(AutomationElement.ProcessIdProperty,child.Id);
        string waiting="waiting for setup";
        while(elapsed.Elapsed.TotalSeconds<50){
            if(child.WaitForExit(125))throw new InvalidOperationException("Setup exited before "+action);
            InvokePattern invoke=null;
            try{
                var dialogs=AutomationElement.RootElement.FindAll(TreeScope.Children,pid);
                foreach(AutomationElement window in dialogs){
                    if(window.Current.Name!=GuestProduct.Caption || !window.Current.IsEnabled)continue;
                    var controls=window.FindAll(TreeScope.Children,pid).Cast<AutomationElement>().ToArray();
                    if(!controls.Any(c=>c.Current.Name==heading)){
                        if(controls.Any(c=>c.Current.Name=="Setup couldn’t finish"))
                            throw new InvalidOperationException("The native wizard reported a setup failure while waiting for "+heading+".");
                        waiting="waiting for "+heading;
                        continue;
                    }
                    if(action=="Uninstall" || action=="Migrate"){
                        if(action=="Uninstall" && !controls.Any(c=>c.Current.Name.Contains("original Profile Manager programs")))
                            throw new InvalidOperationException("Missing restoration warning.");
                        var cancel=controls.SingleOrDefault(c=>c.Current.Name=="Cancel" && c.Current.ControlType==ControlType.Button);
                        if(cancel==null || !cancel.Current.HasKeyboardFocus){
                            waiting="waiting for the Cancel default";
                            continue;
                        }
                    }
                    var button=controls.SingleOrDefault(c=>c.Current.Name==action && c.Current.ControlType==ControlType.Button);
                    if(button==null || !button.Current.IsEnabled){
                        waiting="waiting for enabled button "+action;
                        continue;
                    }
                    if(action=="Migrate" || action=="Repair")CheckOptions(window,controls,action);
                    invoke=(InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern);
                    break;
                }
            }catch(ElementNotAvailableException){continue;} // Dialog transition.
            if(invoke==null)continue;
            if(child.HasExited)throw new InvalidOperationException("Setup exited unexpectedly.");
            if(action=="Uninstall"){
                using(var duplicate=Process.Start(new ProcessStartInfo(child.StartInfo.FileName,"--uninstall"){
                    UseShellExecute=false,WorkingDirectory=child.StartInfo.WorkingDirectory,WindowStyle=ProcessWindowStyle.Hidden
                })){
                    if(!duplicate.WaitForExit(8000) || duplicate.ExitCode!=3)
                        throw new InvalidOperationException("A second setup process could keep the installed image open.");
                    Console.WriteLine("PASS second installed setup invocation exited while first was open.");
                }
            }
            invoke.Invoke();
            Console.WriteLine("Native setup | "+heading+" | "+action);
            return;
        }
        throw new TimeoutException("Guest UI timed out "+waiting+".");
    }

    internal static void Run(string path,string mode){
        bool remove=mode=="uninstall";
        if(!remove && mode!="migrate" && mode!="repair")throw new ArgumentException("Unexpected native action.");
        using(var child=Process.Start(new ProcessStartInfo(path,remove?"--uninstall":""){
            UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)
        })){
            var action=mode=="migrate"?"Migrate":"Repair";
            Click(child,remove?"Uninstall this version?":action+" Chat Account Switcher",remove?"Uninstall":action);
            Click(child,remove?"Original version restored":mode=="migrate"?"Migration complete":"Chat Account Switcher repaired","Close");
            if(!child.WaitForExit(15000) || child.ExitCode!=0)
                throw new InvalidOperationException("Native setup did not exit successfully.");
            Console.WriteLine("PASS "+mode+" ran in a separate ProfileSetup.exe process and exited successfully.");
        }
    }
}
