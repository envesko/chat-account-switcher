using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed class Editor : ProfileWindow {
    static readonly string[] Icons={"coast","city","leaf","star","moon","bolt"};
    static readonly string[] Colors={"#008375","#3464C8","#6554CB","#B03B71","#BC501F","#457B32"};
    static readonly string[] Tones={"Teal","Blue","Violet","Berry","Clay","Green"};
    readonly TextBox input;
    readonly Label warning;
    readonly List<RadioButton> icons=new List<RadioButton>();
    readonly Profile draft;
    readonly Profiles profiles;
    internal Editor(Profiles profiles,Profile draft,Style style)
        :base(style,draft.Id==null?"Add a profile":"Edit profile") {
        this.profiles=profiles;
        this.draft=draft;
        Progress(1,"Step 1 of 2   ·   Name and appearance");
        Copy("Profile name",ui.Small,ui.Ink);
        next+=ui.Px(6);
        input=new TextBox{AccessibleName="Profile name",Name="name",Text=draft.Name,Font=ui.Title,BorderStyle=BorderStyle.None,
            BackColor=ui.Panel,ForeColor=ui.Ink,MaxLength=48,TabIndex=0};
        Place(new Field(ui,input){TabIndex=0});
        next+=ui.Px(3);
        warning=Copy(" ",ui.Key,ui.Warning);
        warning.AccessibleRole=AccessibleRole.Alert;
        warning.TextChanged+=(s,e)=>input.AccessibleDescription=warning.Text;
        input.TextChanged+=(s,e)=>warning.Text="";
        next+=ui.Px(9);
        Palette(true);
        next+=ui.Px(16);
        Palette(false);
        RefreshIcons();
        Choice cancel=Footer("Cancel",DialogResult.Cancel,5);
        AcceptButton=ActionButton("Next",cancel,4,Continue);
        ActiveControl=input;
        Fit();
    }
    void RefreshIcons(){
        foreach(var b in icons){
            var old=b.Image;
            b.Image=Integration.Avatar((string)b.Tag,draft.Accent,ui.Px(42));
            old?.Dispose();
        }
    }
    void Palette(bool art){
        Copy(art?"Icon":"Accent color",ui.Small,ui.Ink);
        next+=ui.Px(9);
        var group=new FrostPanel(ui){Height=ui.Px(art?74:60),TabIndex=art?1:2,AccessibleName=art?"Icons":"Accent colors"};
        Place(group);
        int inset=ui.Px(10),span=contentWidth-2*inset;
        for(int i=0;i<6;++i) {
            var value=art?Icons[i]:Colors[i];
            var b=new Swatch(ui,art,art?value:Tones[i],value,i);
            b.SetBounds(inset+span*i/6,0,span*(i+1)/6-span*i/6,group.Height);
            b.Checked=value==(art?draft.Icon:draft.Accent);
            b.CheckedChanged+=(s,e)=>{
                if(!b.Checked)return;
                if(art)draft.Icon=value;
                else {draft.Accent=value;RefreshIcons();}
            };
            if(art)icons.Add(b);
            group.Controls.Add(b);
        }
    }
    void Continue(object sender,EventArgs args){
        try {
            string name=Catalog.ValidateName(input.Text);
            var match=profiles.Store.All.FirstOrDefault(p=>p.Id!=draft.Id && StringComparer.OrdinalIgnoreCase.Equals(name,p.Name));
            if(match!=null){
                warning.Text=match.Archived?"That name is in use in Archived.":"That name is in use.";
                input.Focus();
                return;
            }
            if(profiles.Store.DetectLegacy().Any(p=>StringComparer.OrdinalIgnoreCase.Equals(name,p.Name))){
                warning.Text="This profile is available to import in Settings.";
                input.Focus();
                return;
            }
            draft.Name=name;
            DialogResult=DialogResult.OK;
        } catch(ArgumentException){warning.Text=string.IsNullOrWhiteSpace(input.Text)?"Enter a profile name.":"Choose a name Windows can use for a folder.";input.Focus();}
          catch(Exception){warning.Text="Could not read the saved profiles.";}
    }
    protected override void Dispose(bool disposing){
        if(disposing)foreach(var b in icons)b.Image?.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class Options : ProfileWindow {
    internal bool OpenAfter;
    internal Options(Profile p,bool open,Style style)
        :base(style,p.Id==null?"Set up your profile":"Profile preferences"){
        Progress(2,"Step 2 of 2   ·   Shortcuts and startup");
        Place(Choice.ProfileSummary(ui,p));
        next+=ui.Px(17);
        if(p.Legacy){
            Copy("These options apply to shortcuts created here. Existing shortcuts stay separate.",ui.Body,ui.Muted);
            next+=ui.Px(8);
        }
        var choices=Group(OptionHeight,p.Id==null?4:3,1);
        var desktop=Check(choices,"Desktop shortcut",p.Desktop,1);
        var menu=Check(choices,"Start menu shortcut",p.StartMenu,2);
        var startup=Check(choices,"Open at Windows sign-in",p.Startup,3);
        CheckBox launch=null;
        if(p.Id==null){
#if NATIVE
            launch=Check(choices,"Open ChatGPT to sign in",open,4);
#else
            launch=Check(choices,"Simulate opening after setup",open,4);
#endif
        }
        next+=ui.Px(14);
#if NATIVE
        if(p.Id==null)Copy("This profile starts empty. Sign in through ChatGPT.",ui.Body,ui.Muted);
#else
        Copy("Shortcuts and startup are simulated in this preview.",ui.Body,ui.Muted);
#endif
        var back=Footer("Back",DialogResult.Retry,6);
        CancelButton=null;
        AcceptButton=ActionButton(p.Id==null?"Create profile":"Save changes",back,5,(s,e)=>DialogResult=DialogResult.OK);
        FormClosing+=(s,e)=>{
            p.Desktop=desktop.Checked;p.StartMenu=menu.Checked;p.Startup=startup.Checked;OpenAfter=launch!=null && launch.Checked;
        };
        ActiveControl=desktop;
        Fit();
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
        if(key==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
        return base.ProcessCmdKey(ref m,key);
    }
}

internal sealed class Registration : ProfileWindow {
    internal IEnumerable<Profile> Selected => choices.Where(c=>c.Checked).Select(c=>(Profile)c.Tag);
    readonly List<CheckBox> choices=new List<CheckBox>();
    internal Registration(List<Profile> candidates,Style style):base(style,"Import profiles"){
#if NATIVE
        Copy("Choose which profiles to list here. Import keeps their data, sign-ins and shortcuts in place.",ui.Body,ui.Muted);
        next+=ui.Px(6);
        Copy("Anyone using this Windows account can open these profiles. Uninstalling keeps their data and sign-ins.",ui.Body,ui.Muted);
#else
        Copy("Choose the samples to include. No sign-in is required.",ui.Body,ui.Muted);
#endif
        next+=ui.Px(17);
        int index=0;
        var group=Group(Math.Max(ui.Px(74),ui.Title.Height+ui.Px(22)),candidates.Count,0);
        foreach(var p in candidates){
            var check=Check(group,p.Name,true,index++,p);
            check.Tag=p;
            choices.Add(check);
        }
        next+=ui.Px(16);
        const string reminder="You can import skipped profiles later in Settings.";
        var hint=Copy(reminder,ui.Body,ui.Muted);
        var skip=Footer("Skip",DialogResult.Ignore,4);
        var import=ActionButton("Import selected",skip,3,(s,e)=>DialogResult=DialogResult.OK);
        void UpdateSelection(){
            import.Enabled=Selected.Any();
            import.Cursor=import.Enabled?Cursors.Hand:Cursors.Default;
            import.Icon=import.Enabled?Symbol.Check:Symbol.None;
            hint.Text=import.Enabled?reminder:"Choose a profile or select Skip.";
        }
        foreach(var choice in choices)choice.CheckedChanged+=(s,e)=>UpdateSelection();
        UpdateSelection();
        CancelButton=null;
        ActiveControl=group.Controls.OfType<CheckBox>().FirstOrDefault();
        Fit();
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
        if(key==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
        return base.ProcessCmdKey(ref m,key);
    }
}

internal sealed class Removal : ProfileWindow {
    internal Removal(Profile p,Style style,bool forget=false):base(style,forget?"Forget profile?":"Remove profile?"){
        next+=ui.Px(10);
        Place(Choice.ProfileSummary(ui,p));
        next+=ui.Px(10);
        if(forget){
            Copy("This profile’s folder is missing or incomplete. To keep using it, cancel and restore the original folder.",ui.Body,ui.Muted);
            next+=ui.Px(9);
            Copy("Forgetting removes the list entry and its managed shortcuts. Any remaining files stay in place. You can’t undo this or import the profile again.",ui.Body,ui.Muted);
        }else{
#if NATIVE
            Copy("This removes the profile from the list and deletes shortcuts the manager created. Its folder and sign-in data stay on this PC.",ui.Body,ui.Muted);
#else
            Copy("This removes the sample from the list and clears its simulated shortcuts. Its folder stays in PreviewData.",ui.Body,ui.Muted);
#endif
            next+=ui.Px(9);
            string restore=p.Legacy?"You can import it again in Settings.":
                p.Archived?"Keep it archived if you want to restore it later.":
                "To restore it later, choose Archive instead.";
            Copy(restore,ui.Body,ui.Muted);
        }
        var cancel=Footer("Cancel",DialogResult.Cancel,1);
        var remove=ActionButton(forget?"Forget profile":"Remove from list",cancel,0,(s,e)=>DialogResult=DialogResult.OK);
        remove.Primary=false;remove.Icon=Symbol.Remove;remove.Danger=true;
        Fit();
    }
}
