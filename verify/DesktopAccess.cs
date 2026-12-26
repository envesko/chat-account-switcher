using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Accessibility;

// Read the Windows accessibility interface for controls in our private desktop.
// No global input, Narrator settings or system colors are changed.
internal static partial class WindowCheck {
    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(IntPtr window,uint id,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);

    static IAccessible Client(Control control) {
        var iid=typeof(IAccessible).GUID;
        Marshal.ThrowExceptionForHR(AccessibleObjectFromWindow(control.Handle,0xfffffffc,ref iid,out var client));
        return client??throw new InvalidOperationException("No accessible client object.");
    }
    static void FocusIs(Form form,string expected) {
        string name=form.ActiveControl==null?"(none)":Client(form.ActiveControl).get_accName(0);
        Report(name==expected,form.GetType().Name+" expected focus on "+expected+", found "+name);
    }
    static void Press(Form form,Keys key,string expected) {
        var control=form.ActiveControl;
        var message=Message.Create(control.Handle,0x100,(IntPtr)key,IntPtr.Zero);
        Report(control.PreProcessMessage(ref message),form.GetType().Name+" did not handle "+key);
        Application.DoEvents();
        FocusIs(form,expected);
    }
    static void CheckDesktopAccess(Assembly app,object profiles,object reconnect,object mixed,object closed) {
        int before=checks;
        object Style()=>Make(app,"Style",Enum.Parse(app.GetType("Appearance"),"Contrast"),1.25f,1.2f);
        Form Show(string name,params object[] args){
            var form=(Form)Make(app,name,args);
            form.ShowInTaskbar=false;
            form.Show();
            Flush(form);
            return form;
        }
        bool Unavailable(IAccessible client)=>
            (Convert.ToInt32(client.get_accState(0)) & (int)AccessibleStates.Unavailable)!=0;
        using(var guide=Show("SetupGuide",profiles,Style(),null)){
            FocusIs(guide,"Use another name");
            foreach(string name in new[]{"Personal","Business"}){
                var preset=Client(Children(guide).OfType<Button>().Single(c=>c.Text==name));
                Report(Unavailable(preset) && preset.get_accDescription(0)=="Added "+name,
                    "Guide must identify the existing "+name+" profile.");
            }
        }
        using(var editor=Show("Editor",profiles,Make(app,"Profile"),Style())){
            var field=Children(editor).OfType<TextBox>().Single();
            FocusIs(editor,"Profile name");
            Press(editor,Keys.Tab,"coast");
            Press(editor,Keys.Right,"city");
            Report(editor.ActiveControl is RadioButton icon && icon.Checked,"Arrow selects the next icon.");
            foreach(var name in new[]{"Teal","Next","Cancel","Profile name"})Press(editor,Keys.Tab,name);
            field.Text=" Personal ";
            editor.AcceptButton.PerformClick();
            Flush(editor);
            FocusIs(editor,"Profile name");
            Report(Client(field).get_accDescription(0)=="That name is in use.","Duplicate name must be described.");
            field.Text="New sample";
            Report(string.IsNullOrWhiteSpace(Client(field).get_accDescription(0)),"Stale validation error.");
        }
        using(var picker=Show("Chooser",reconnect,Style(),mixed)){
            FocusIs(picker,"Cancel");
            var disabled=Client(Children(picker).OfType<Button>().Single(c=>c.Text=="Business"));
            Report(Unavailable(disabled) && disabled.get_accName(0)=="Business, Closed","Closed destination state.");
            Press(picker,Keys.Tab,"Personal, Running");
            Report(Client(picker.ActiveControl).get_accDescription(0).StartsWith("Return this connection to Personal."),
                "Reconnect destination must be clear.");
            Press(picker,Keys.Tab,"Cancel");
            Report(picker.GetType().GetProperty("Selected",Flags).GetValue(picker)==null,"Tab must not accept a return.");
        }
        using(var empty=Show("Chooser",reconnect,Style(),closed)){
            FocusIs(empty,"Close");
            Report(Client(empty).get_accDescription(0).Contains("Open the original profile"),"No running profile guidance.");
        }
        using(var recovery=Show("RecoveryWindow",new[]{"Personal","Business"},Style())){
            FocusIs(recovery,"Stop recovery");
            bool Status(string name)=>Children(recovery).OfType<Label>().Any(c=>Client(c).get_accName(0)==name);
            recovery.GetType().GetMethod("Report",Flags).Invoke(recovery,new[]{(object)1,Enum.Parse(app.GetType("Step"),"Checking")});
            Report(Status("Personal, Checking storage"),"Recovery progress must identify the profile.");
            recovery.GetType().GetMethod("Complete",Flags).Invoke(recovery,new object[]{false});
            Flush(recovery);
            Report(Client(recovery).get_accDescription(0)=="Recovery incomplete","Recovery failure description.");
            Report(Status("Personal, Check needed") && Status("Business, Skipped"),"Recovery failure states.");
            FocusIs(recovery,"Close");
        }
        Console.WriteLine("Windows accessibility and keyboard checks "+(checks-before)+", mismatches "+mismatches);
    }
}
