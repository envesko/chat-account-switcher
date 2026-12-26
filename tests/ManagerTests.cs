using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Collections.Generic;

internal static class ManagerTests{
    static void Require(bool ok,string issue){if(!ok)throw new Exception("Manager: "+issue);}
    static void Park(ProfileWindow f)=>GalleryCapture.Park(f);
    static IEnumerable<Control> All(Control container){
        foreach(Control control in container.Controls){
            yield return control;
            foreach(var child in All(control))yield return child;
        }
    }
    static void Alignment(ProfileWindow f){
        string prefix=f.GetType().Name+" ";
        var visible=f.Controls.Cast<Control>().Where(c=>c.Visible).ToList();
        foreach(var deck in visible.OfType<FrostPanel>()){
            if(deck.Pitch>0)Require(deck.Height%deck.Pitch==0,prefix+"partially clipped row");
            foreach(Choice row in deck.Controls.OfType<Choice>().Where(b=>b.Managed)){
                var menu=deck.Controls.OfType<Choice>().Single(b=>b.Icon==Symbol.More && row.Top==b.Top);
                Require(row.Bottom==menu.Bottom && row.Right==menu.Left,prefix+"misaligned row actions");
                Require(Math.Abs(menu.Right+deck.Rail-deck.ClientSize.Width)<=1,prefix+"uneven trailing edge");
                Require(row.ContextMenuStrip.GetPreferredSize(Size.Empty).Height>0,prefix+"empty context menu");
            }
        }
        int last=visible.OfType<Choice>().Max(c=>c.Bottom);
        var footer=visible.OfType<Choice>().Where(c=>c.Bottom==last).OrderBy(c=>c.Left).ToArray();
        if(footer.Length==2){
            Require(footer[0].Top==footer[1].Top && Math.Abs(footer[0].Width-footer[1].Width)<=1 &&
                footer[1].Left>footer[0].Right,prefix+"uneven action pair");
            foreach(var deck in visible.OfType<FrostPanel>())
                Require(deck.Left==footer[0].Left && deck.Right==footer[1].Right,prefix+"action edges");
        }
        foreach(var b in footer)
            Require(TextRenderer.MeasureText(b.Text,b.Font,Size.Empty,Style.Single).Width<=b.Width,prefix+"button label clips");
        if(f is ManagerWindow){
            var main=visible.OfType<FrostPanel>().Single();
            var settings=visible.OfType<Choice>().Single(b=>b.Icon==Symbol.Gear);
            Require(settings.Right==main.Right && footer.Last().Right==main.Right && footer.First().Left==main.Left,prefix+"header / footer alignment");
        }
        if(f is Editor){
            var sets=visible.OfType<FrostPanel>().OrderBy(d=>d.Top).ToArray();
            var first=sets[0].Controls.OfType<RadioButton>().OrderBy(c=>c.Left).Select(c=>c.Left+c.Width/2);
            var second=sets[1].Controls.OfType<RadioButton>().OrderBy(c=>c.Left).Select(c=>c.Left+c.Width/2);
            Require(first.SequenceEqual(second),prefix+"icon and color columns");
        }
    }
    // ButtonBase can skip background painting during WM_PAINT. DrawToBitmap alone
    // takes a different path, so also exercise an empty owner-draw buffer.
    static void CheckPaint(Form form){
        if(form is ProfileWindow){
            string expected=form is RecoveryWindow?"ChatGPT Update":"Chat Account Switcher Preview";
            Require(form.Text==expected && form.AccessibleName==expected,"incorrect native or accessible title on "+form.GetType().Name);
        }
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        foreach(var c in All(form).OfType<ButtonBase>().Where(c=>c.Visible && c.Top>=0 && c.Bottom<=c.Parent.ClientSize.Height)){
            using(var bitmap=new Bitmap(c.Width,c.Height))
            using(var g=Graphics.FromImage(bitmap)){
                foreach(var action in new[]{"OnMouseEnter","OnMouseLeave"}){
                    c.GetType().GetMethod(action,flags).Invoke(c,new object[]{EventArgs.Empty});
                    g.Clear(Color.Black);
                    using(var args=new PaintEventArgs(g,c.ClientRectangle))
                        c.GetType().GetMethod("OnPaint",flags).Invoke(c,new object[]{args});
                    int black=0;
                    for(int y=0;y<c.Height;y+=4)
                    for(int x=0;x<c.Width;x+=4)
                        if((bitmap.GetPixel(x,y).ToArgb() & 0xffffff)==0)black++;
                    Require(black==0,"black pixels on "+c.GetType().Name+" after "+action);
                }
            }
        }
    }
    static void Shot(ProfileWindow f,string name=null) {
        GalleryCapture.Park(f,name!=null);
        Alignment(f);
        foreach(Control c in f.Controls){
            if(!c.Visible || f.AutoScroll)continue;
            Require(c.Left>=0 && c.Top>=0 && c.Right<=f.ClientSize.Width && c.Bottom<=f.ClientSize.Height,
                    (name??f.Text)+" outside parent: "+c.Text+" "+c.Bounds+" in "+f.ClientSize);
        }
        foreach(var panel in All(f).OfType<Panel>().Where(p=>p.Visible && p.AutoScroll))
            Require(!panel.HorizontalScroll.Visible,(name??f.Text)+" unexpected horizontal scrolling");
        if(name==null)return;
        GalleryCapture.Save(f,Path.Combine("artifacts",name+".png"),name=="contrast"?null:CheckPaint);
    }
    static void Key(Form f,Keys code){
        var handle=f.GetType().GetMethod("ProcessCmdKey",BindingFlags.NonPublic|BindingFlags.Instance);
        Require((bool)handle.Invoke(f,new object[]{new Message(),code}),"key should be handled: "+code);
    }
    static bool Rejected<T>(Action fn)where T:Exception{
        try{fn();return false;}catch(T){return true;}
    }
    static void InspectBuild(){
        var preview=Assembly.ReflectionOnlyLoadFrom(Path.GetFullPath(@"preview\ProfileManagerPreview.exe"));
        Require(preview.EntryPoint.DeclaringType.Name=="ManagerApp" && preview.GetType("Profiles+SampleEndpoint")!=null,
            "preview must use the sample manager");
        Require(FileVersionInfo.GetVersionInfo(preview.Location).ProductName=="Chat Account Switcher Preview","preview product label");
        foreach(string name in new[]{"IsolatedCodex","DesktopProfile","Recovery","TaskbarProfile","ThreadGuard"})
            Require(preview.GetType(name)==null,"preview includes native type "+name);
        Require(!preview.GetReferencedAssemblies().Any(a=>a.Name=="System.Management"),"preview has WMI dependency");
    }
    static Style Day()=>new Style(Appearance.Light);
    static Style Night()=>new Style(Appearance.Dark);
    // Keep the documented samples in view on short build runners. Long lists
    // still use the manager's real row limit and scrolling behavior.
    static ManagerWindow GalleryManager(Profiles profiles,Style style)=>new ManagerWindow(profiles,style,()=>1080);
    static void CheckPrimaryContrast(Style ui){
        double Channel(byte n)=>n<=10?n/3294.6:Math.Pow((n/255.0+.055)/1.055,2.4);
        double Luminance(Color c)=>.2126*Channel(c.R)+.7152*Channel(c.G)+.0722*Channel(c.B);
        using(ui)
        using(var button=new Choice(ui,"MM","",0,DialogResult.None){Primary=true,Width=200,Font=ui.Heading})
        using(var bitmap=new Bitmap(button.Width,button.Height)){
            foreach(var state in new[]{"OnMouseEnter","OnMouseLeave"}){
                typeof(Choice).GetMethod(state,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(button,new object[]{EventArgs.Empty});
                button.DrawToBitmap(bitmap,button.ClientRectangle);
                // Sample the painted fill away from the label and the strongest
                // stroke inside it. Include the hover wash and actual text color.
                var fill=Luminance(bitmap.GetPixel(50,button.Height/2));
                var ink=fill;
                for(int y=10;y<button.Height-10;y++)for(int x=70;x<130;x++){
                    var sample=Luminance(bitmap.GetPixel(x,y));
                    ink=ui.Dark?Math.Min(ink,sample):Math.Max(ink,sample);
                }
                var contrast=(Math.Max(fill,ink)+.05)/(Math.Min(fill,ink)+.05);
                Require(contrast>=4.5,"primary text contrast "+state+" "+contrast.ToString("F2"));
            }
        }
    }
    static void ForgetMissing(string root){
        var profiles=new Profiles(root);
        var p=profiles.Add(new Profile{Name="Missing",Desktop=true,StartMenu=true,Startup=true});
        var dir=p.Root(root);
        var marker=Path.Combine(dir,"profile.id");
        var desktop=Path.Combine(root,"MockWindows","Desktop","ChatGPT Missing.shortcut");
        var start=Path.Combine(root,"MockWindows","StartMenu","ChatGPT Missing.shortcut");
        var startup=Path.Combine(root,"MockWindows","Startup","ChatGPT Missing.shortcut");
        using(var locked=File.Open(marker,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            Require(!profiles.Store.CanForget(p),"temporarily unreadable marker");
        Require(profiles.Open(p),"opening sample");
        File.Move(marker,marker+".saved");
        Require(Rejected<InvalidOperationException>(()=>profiles.Forget(p)) && File.Exists(startup),
            "a missing marker must not imply the profile has closed");
        profiles.StopSample(p);
        using(var manager=new ManagerWindow(profiles,Day())){
            Park(manager);
            var card=All(manager).OfType<Choice>().Single(c=>c.Managed);
            var menu=card.ContextMenuStrip.Items.Cast<ToolStripItem>();
            Require(!card.Enabled && menu.Any(i=>i.Enabled && i.Text=="Forget profile..."),
                "missing profile has no way to leave the list");
        }
        using(var confirm=new Removal(p,Night(),true)){
            Shot(confirm,"forget-missing");
            Require(confirm.ActiveControl==confirm.CancelButton,"forgetting must default to cancel");
            ((Choice)confirm.CancelButton).PerformClick();
            Require(confirm.DialogResult==DialogResult.Cancel && profiles.Current(p.Id)!=null,"cancel forget");
        }
        File.Move(marker+".saved",marker);
        Require(Rejected<InvalidOperationException>(()=>profiles.Forget(p)) && File.Exists(desktop),
            "restored while confirmation open");
        File.Move(marker,marker+".saved");
        var changed=p.Copy();
        changed.Accent="#3464C8";
        profiles.Store.Update(changed);
        Require(Rejected<InvalidOperationException>(()=>profiles.Forget(p)) &&
            File.Exists(desktop) && File.Exists(start) && File.Exists(startup),"stale forget must restore shortcuts");
        File.WriteAllText(desktop,"another application");
        profiles.Forget(changed);
        Require(profiles.Current(p.Id)==null && File.ReadAllText(desktop)=="another application" &&
            !File.Exists(start) && !File.Exists(startup),"forget removes only its own shortcuts");
        Require(File.ReadAllText(marker+".saved")==p.Marker && File.Exists(Path.Combine(dir,"profile.integration")),
            "unverified profile files must remain untouched");
    }
    static void ShortGuideCapture(Profiles profiles){
        using(var guide=new SetupGuide(profiles,Night(),(owner,draft)=>throw new Exception("unexpected edit"))){
            var full=guide.LayoutSize;
            Park(guide);
            guide.AutoScrollMinSize=full;
            guide.ClientSize=new Size(full.Width+SystemInformation.VerticalScrollBarWidth,full.Height/2);
            guide.AutoScrollPosition=new Point(0,full.Height/4);
            var viewport=guide.Size;
            var offset=guide.AutoScrollPosition;
            Require(offset.Y<0 && guide.CancelButton is Choice done && done.Bottom>guide.ClientSize.Height,
                "short guide must hide part of the footer");
            Shot(guide,"guide-short");
            Require(guide.AutoScroll && guide.Size==viewport && guide.AutoScrollPosition==offset,
                "gallery capture changed the guide viewport");
            using(var image=Image.FromFile(Path.Combine("artifacts","guide-short.png")))
                Require(image.Size==full,"short guide capture lost content");
            Require(File.ReadAllBytes(Path.Combine("artifacts","guide-short.png")).SequenceEqual(
                File.ReadAllBytes(Path.Combine("artifacts","guide-dark.png"))),"scrolled guide differs from full gallery image");
        }
    }
    static void GuideChecks(string root){
        var profiles=new Profiles(root);
        profiles.Store.Initialize();
        int edits=0;
        using(var guide=new SetupGuide(profiles,Night(),(owner,draft)=>{
            edits++;
            if(edits==1){draft.Name="Changed then cancelled";return "";}
            Require(draft.Name=="Personal" && draft.Icon=="coast" && !draft.Startup,"fresh draft after cancellation");
            profiles.Add(draft);
            return "Profile created.";
        })){
            Shot(guide,"guide-dark");
            ShortGuideCapture(profiles);
            var items=All(guide).OfType<Choice>().ToList();
            Choice Preset(string title)=>items.Single(c=>c.Text==title);
            Require(profiles.Store.All.Count==0 && edits==0,"guide created a profile on its own");
            Preset("Personal").PerformClick();
            Require(profiles.Store.All.Count==0 && Preset("Personal").Enabled,"cancelled draft persisted");
            Preset("Personal").PerformClick();
            Require(!Preset("Personal").Enabled && Preset("Business").Enabled &&
                profiles.Store.Active.Single().Name=="Personal" && !profiles.Store.StartWithManager,"guide did not respect existing names");
            ((Choice)guide.CancelButton).PerformClick();
            Require(guide.DialogResult==DialogResult.Cancel && edits==2,"guide dismissal");
        }
        using(var view=new ConnectionCheck(profiles,Day(),Health.Example())){
            // A short display can cap even the scroll minimum before Close gets focus.
            var full=view.LayoutSize;
            view.AutoScrollMinSize=new Size(full.Width,full.Height*3/4);
            view.ClientSize=new Size(full.Width+SystemInformation.VerticalScrollBarWidth,full.Height/2);
            Shot(view,"check-light");
            Require(view.ClientSize==full && view.ActiveControl==view.CancelButton,"connection check lost its full layout or focus");
        }
        using(var view=new ConnectionCheck(profiles,Night(),Health.Example(1,Health.Package.Missing,Health.Guard.Unregistered)))Shot(view,"check-missing");
        using(var view=new ReportPage(Health.Example(),Night()))Shot(view,"report-dark");
        string target=Path.Combine(root,"report.txt");
        var content=Health.Example().Report();
        ReportPage.SaveNew(target,content);
        Require(Rejected<IOException>(()=>ReportPage.SaveNew(target,"changed")) && File.ReadAllText(target)==content,
            "report changed an existing file");
        Console.WriteLine("Guide verified cancellation, distinct drafts, creation, dismissal and report file preservation.");
    }
    internal static void Run(string parent){
        InspectBuild();
        CheckPrimaryContrast(Day());
        CheckPrimaryContrast(Night());
        string root=Path.Combine(parent,"ui-"+Guid.NewGuid().ToString("N").Substring(0,9));
        ForgetMissing(root+"-missing");
        GuideChecks(root+"-guide");
        Profiles.Examples(root);
        var profiles=new Profiles(root);
        var store=profiles.Store;
        var found=store.DetectLegacy();
        Require(found.Count==2 && !store.Configured,"two samples, no silent import");
        using(var panel=new Preferences(profiles,Day())){
            Park(panel);
            All(panel).OfType<CheckBox>().Single().Checked=true;
            All(panel).OfType<Choice>().Single(c=>c.Text.StartsWith("Import")).PerformClick();
            Require(panel.DialogResult==DialogResult.Retry && !store.StartWithManager && panel.Startup,
                    "import must keep the sign-in choice pending");
            using(var resumed=new Preferences(profiles,Day(),panel.Startup)){
                Park(resumed);
                Require(All(resumed).OfType<CheckBox>().Single().Checked,"pending startup restored");
                ((Choice)resumed.CancelButton).PerformClick();
                Require(resumed.DialogResult==DialogResult.Cancel && !store.StartWithManager,"cancel keeps startup unchanged");
            }
        }
        using(var intro=new Registration(found,Day())){
            Shot(intro,"import");
            var business=All(intro).OfType<CheckBox>().Single(c=>c.Text=="Business");
            business.Checked=false;
            Require(intro.Selected.Single().Id=="Personal","skip second");
            var personal=All(intro).OfType<CheckBox>().Single(c=>c.Text=="Personal");
            var confirm=All(intro).OfType<Choice>().Single(c=>c.Text=="Import selected");
            personal.Checked=false;
            Require(!confirm.Enabled && !intro.Selected.Any(),"no empty import");
            Shot(intro,"import-none");
            personal.Checked=true;
            Require(confirm.Enabled && intro.Selected.Single().Id=="Personal","reselect to import");
            Key(intro,Keys.Escape);
            Require(intro.DialogResult==DialogResult.Cancel && !store.Configured,"cancel first run");
        }
        store.Initialize();
        using(var empty=GalleryManager(profiles,Day())){
            Shot(empty,"empty");
            Require(All(empty).Any(c=>c.Text.Contains("Import profiles in Settings")),"show import when samples were skipped");
        }
        using(var picker=new Chooser(Links.Read(ManagerWindow.ExampleReturn),Night(),profiles.Rows())){
            Shot(picker,"no-profiles");
            Require(All(picker).Any(c=>c.Text.Contains("Add or restore")) && picker.ActiveControl==picker.CancelButton,
                "reconnect with no listed profiles must explain setup");
        }
        using(var draft=new Editor(profiles,new Profile(),Day())){
            Park(draft);
            All(draft).OfType<TextBox>().Single().Text=" business ";
            ((Choice)draft.AcceptButton).PerformClick();
            Require(draft.DialogResult==DialogResult.None && All(draft).OfType<Label>().Any(l=>l.Text.Contains("available to import")),
                "a skipped profile name must remain available to import");
        }
        profiles.Import(found[0]);
        using(var remaining=new Registration(store.DetectLegacy(),Day())){
            Shot(remaining,"import-remaining");
            Require(remaining.Selected.Single().Id==found[1].Id && All(remaining).OfType<CheckBox>().Count()==1,
                "settings must offer only the skipped sample");
            profiles.Import(remaining.Selected.Single());
        }
        Require(store.DetectLegacy().Count==0 && store.Active.Count==2,"imported only once");
        var custom=new Profile{Icon="leaf",Accent="#457B32",Desktop=true,StartMenu=true};
        using(var edit=new Editor(profiles,custom,Day())){
            Park(edit);
            var input=All(edit).OfType<TextBox>().Single();
            foreach(var expected in new[]{"leaf","Green","Next","Cancel","Profile name"})
                Require(edit.SelectNextControl(edit.ActiveControl,true,true,true,true) &&
                    edit.ActiveControl.AccessibleName==expected,"editor Tab order at "+expected);
            input.Text=" personal ";
            ((Choice)edit.AcceptButton).PerformClick();
            Require(edit.DialogResult==DialogResult.None && All(edit).OfType<Label>().Any(l=>l.Text.Contains("in use")),"duplicate inline error");
            Require(input.AccessibilityObject.Description?.Contains("in use")==true,"name error detached from the field");
            input.Text="Studio";
            Require(string.IsNullOrEmpty(input.AccessibilityObject.Description),"stale accessible name error");
            var tiles=All(edit).OfType<RadioButton>().ToList();
            Require(tiles.Count==12,"six colors and icons");
            tiles.Single(t=>t.AccessibleName=="star").PerformClick();
            tiles.Single(t=>t.AccessibleName=="Clay").PerformClick();
            Shot(edit,"add");
            ((Choice)edit.AcceptButton).PerformClick();
            Require(edit.DialogResult==DialogResult.OK && custom.Icon=="star" && custom.Accent=="#BC501F" && custom.Name=="Studio","editable name and artwork");
        }
        using(var dark=new Editor(profiles,custom.Copy(),Night())){
            Park(dark);
            All(dark).OfType<TextBox>().Single().Text="";
            ((Choice)dark.AcceptButton).PerformClick();
            Require(dark.DialogResult==DialogResult.None && All(dark).Any(c=>c.Text=="Enter a profile name."),"blank name");
            Shot(dark,"add-dark");
        }
        using(var prefs=new Options(custom,false,Day())){
            Shot(prefs,"options");
            Key(prefs,Keys.Escape);
            Require(prefs.DialogResult==DialogResult.Cancel,"escape cancels adding a profile");
        }
        var third=profiles.Add(custom);
        var thirdRoot=third.Root(root);
        Require(profiles.Status(third).Status==ProfileStatus.Closed,"create without launch");
        Require(profiles.Open(third) && profiles.Open(found[0]),"simulated opens");
        int height=480;
        using(var resized=new ManagerWindow(profiles,Day(),()=>height)){
            Park(resized);
            var list=resized.Controls.OfType<FrostPanel>().Single();
            Require(list.Height<3*list.Pitch,"short display must keep the profile list scrollable");
            height=1080;
            Key(resized,Keys.F5);
            Require(list.Height==3*list.Pitch,"refresh must use the new work area");
        }
        using(var main=GalleryManager(profiles,Night())){
            Shot(main,"manager");
            var cards=All(main).OfType<Choice>().Where(b=>b.IsProfile).ToArray();
            Require(cards.All(c=>c.Top>=0 && c.Bottom<=c.Parent.ClientSize.Height),"gallery must show all three sample profiles");
            Require(cards.Length==3 && cards.Last().ContextMenuStrip.Items.Cast<ToolStripItem>().Any(i=>i.Text.StartsWith("Archive")&&!i.Enabled),"running menu");
            main.ActiveControl=cards.Last();
            Key(main,Keys.F5);
            Require(main.ActiveControl.AccessibleName==cards.Last().AccessibleName,"F5 changed the active profile");
            main.ActiveControl=All(main).OfType<Choice>().Single(c=>c.Text=="Manage Studio");
            Key(main,Keys.F5);
            Require(main.ActiveControl.AccessibleName=="Manage Studio","F5 changed the active profile menu");
            Require(All(main).OfType<Choice>().Count(b=>b.IsProfile)==3,"F5");
        }
        using(var main=GalleryManager(profiles,Day()))Shot(main,"light");
        using(var options=new Preferences(profiles,Night()))Shot(options,"settings");
        string cb=ManagerWindow.ExampleReturn;
        var link=Links.Read(cb);
        Row selected;
        using(var picker=new Chooser(link,Day(),profiles.Rows())){
            Shot(picker,"callback");
            Require(picker.ActiveControl==picker.CancelButton && picker.AcceptButton==null,"no implicit callback");
            var choices=All(picker).OfType<Choice>().Where(b=>b.IsProfile).ToArray();
            Require(choices.Length==3 && !choices[1].Enabled && choices[2].Enabled,"only running windows");
            Require(picker.SelectNextControl(picker.ActiveControl,true,true,true,true) && picker.ActiveControl==choices[0] &&
                picker.SelectNextControl(picker.ActiveControl,true,true,true,true) && picker.ActiveControl==choices[2] &&
                choices[2].AccessibilityObject.Description.Contains("Studio") && picker.Selected==null,
                "Tab must skip closed profiles without sending a callback");
            Key(picker,Keys.Alt|Keys.B);
            Require(picker.Selected==null,"disabled hotkey");
            choices[2].PerformClick();
            selected=picker.Selected;
            Require(selected!=null && selected.Profile.Id==third.Id,"third profile");
        }
        Require(profiles.Send(cb,selected)==Outcome.CallbackSent,"sample delivery");
        Require(profiles.Send("codex://threads/new",selected)==Outcome.Blocked,"thread blocked");
        Require(Rejected<InvalidOperationException>(()=>profiles.Remove(third)),"running remove");
        var change=third.Copy();change.Archived=true;
        Require(Rejected<InvalidOperationException>(()=>profiles.Save(change)),"running archive");
        profiles.StopSample(third);
        Require(profiles.Send(cb,selected)==Outcome.ProfileChanged,"closed during callback");
        profiles.Open(third);
        Require(profiles.Send(cb,selected)==Outcome.ProfileChanged,"restarted during callback");
        profiles.StopSample(third);
        string taken=Path.Combine(root,"MockWindows","Desktop","ChatGPT Other.shortcut");
        File.WriteAllText(taken,"unmanaged");
        var rename=third.Copy();rename.Name="Other";
        Require(Rejected<IOException>(()=>profiles.Save(rename)) && profiles.Current(third.Id).Name=="Studio" &&
            File.ReadAllText(taken)=="unmanaged","shortcut conflict rollback");
        rename=profiles.Current(third.Id);rename.Name="My studio";rename.Startup=true;
        profiles.Save(rename);
        Require(profiles.Current(third.Id).Root(root)==thirdRoot && profiles.Current(third.Id).Startup,"rename retains storage");
        rename.Archived=true;profiles.Save(rename);
        Require(store.Active.Count==2 && profiles.Send(cb,selected)==Outcome.ProfileChanged && Directory.Exists(thirdRoot),"archive excludes connections");
        using(var main=GalleryManager(profiles,Night())){
            Shot(main,"has-archive");
            All(main).OfType<Choice>().Single(c=>c.Text.StartsWith("Archived")).PerformClick();
            Shot(main,"archive");
            All(main).OfType<Choice>().Single(c=>c.IsProfile).PerformClick();
            Require(store.Active.Count==3,"restore via profile card");
        }
        profiles.SetStartup(true);
        Require(new Profiles(root).Store.StartWithManager,"manager preference persisted");
        profiles.SetStartup(false);
        var restored=profiles.Current(third.Id);
        using(var confirmation=new Removal(restored,Night())){
            Shot(confirmation,"remove");
            Require(confirmation.ActiveControl==confirmation.CancelButton,"safe removal default");
        }
        profiles.Remove(restored);
        Require(Directory.Exists(thirdRoot) && profiles.Current(third.Id)==null,"unregister preserves folders");
        profiles.StopSample(found[0]);
        using(var picker=new Chooser(link,Night(),profiles.Rows())){
            Shot(picker,"closed");
            Require(!All(picker).OfType<Choice>().Any(b=>b.IsProfile && b.Enabled),"all closed");
        }
        foreach(var p in store.Active){p.Archived=true;profiles.Save(p);}
        using(var archived=GalleryManager(profiles,Night())){
            Shot(archived,"all-archived");
            Require(All(archived).Any(c=>c.Text.Contains("Open Archived")) && !All(archived).Any(c=>c.Text.Contains("No profiles yet")),
                "empty active list should offer restore");
            All(archived).OfType<Choice>().Single(c=>c.Icon==Symbol.Archive).PerformClick();
            All(archived).OfType<Choice>().First(c=>c.IsProfile).PerformClick();
            Require(store.Active.Count==1,"recover from all archived");
        }
        foreach(var p in store.All.Where(p=>p.Archived)){p.Archived=false;profiles.Save(p);}
        for(int i=0;i<8;i++)profiles.Add(new Profile{Name=i==7?new string('W',48):"Workspace "+i,Icon="moon",Accent="#3464C8"});
        profiles.Open(found[0]);
        profiles.Open(store.Active.Last());
        using(var scroll=GalleryManager(profiles,Day())){
            Shot(scroll,"scroll");
            var deck=scroll.Controls.OfType<FrostPanel>().Single();
            var cards=deck.Controls.OfType<Choice>().Where(b=>b.Managed).ToArray();
            Require(deck.Navigate(Keys.End) && cards.Last().Bottom==deck.Height,"end reveals last profile");
            deck.Reveal(cards.First());
            Require(cards.First().Top==0,"focus brings first sample back into view");
            Require(deck.Navigate(Keys.PageDown) && cards.First().Top<0,"page down");
            deck.Navigate(Keys.PageUp);
            Require(cards.First().Top==0,"page up");
        }
        using(var pending=new Chooser(link,Night(),profiles.Rows())){
            Park(pending);
            var deck=pending.Controls.OfType<FrostPanel>().Single();
            var first=deck.Controls.OfType<Choice>().First();
            var wheel=typeof(FrostPanel).GetMethod("OnMouseWheel",BindingFlags.Instance|BindingFlags.NonPublic);
            wheel.Invoke(deck,new object[]{new MouseEventArgs(MouseButtons.None,0,0,0,-120)});
            Require(first.Top<0,"wheel scroll hides the first profile");
            first.PerformClick();
            Require(pending.Selected==null && first.Top==0,"offscreen activation must only reveal the callback target");
            first.PerformClick();
            Require(pending.Selected?.Profile.Id=="Personal","explicit visible activation");
        }
        using(var chooser=new Chooser(link,new Style(Appearance.Contrast,1.25f,1.2f),profiles.Rows())){
            Shot(chooser,"contrast");
            var deck=chooser.Controls.OfType<FrostPanel>().Single();
            Require(deck.Navigate(Keys.End) && deck.Controls.OfType<Choice>().Last().Bottom<=deck.ClientSize.Height &&
                deck.Navigate(Keys.Home) && deck.Controls[0].Top==0 && chooser.Selected==null,
                "high contrast keyboard navigation");
            Key(chooser,Keys.Alt|Keys.P);
            Require(chooser.Selected.Profile.Id=="Personal","shortcut stable");
        }
        var shared=new string('W',42);
        var longRows=new[]{" East"," West"}.Select(suffix=>new Row(new Profile{Name=shared+suffix},new Snapshot(ProfileStatus.Running,"sample"))).ToList();
        using(var names=new Chooser(link,Night(),longRows))Shot(names,"long-names");
        using(var removal=new Removal(longRows[0].Profile,Night()))Shot(removal,"long-remove");
        using(var edit=new Editor(profiles,store.Active.Last(),new Style(Appearance.Dark,1.5f,1.2f))){
            Shot(edit,"edit-large");
            var cancel=(Control)edit.CancelButton;
            Require(edit.ClientSize.Height-cancel.Bottom==cancel.Left,"large editor lost its footer margin");
        }
        using(var recovery=new RecoveryWindow(new[]{"Personal","Business","Studio"},Night())){
            recovery.Report(0,Step.Ready);recovery.Report(1,Step.Ready);recovery.Report(2,Step.Checking);
            Shot(recovery,"recovery");
            bool stopped=false;
            recovery.StopRequested+=()=>stopped=true;
            ((Choice)recovery.CancelButton).PerformClick();
            Require(stopped,"stop preview recovery");
            recovery.Complete(false);
        }
        int layouts=0;
        var many=profiles.Rows();
        foreach(Appearance mode in new[]{Appearance.Light,Appearance.Dark,Appearance.Contrast})
        foreach(float scale in new[]{1f,1.25f,1.5f,2f})
        foreach(float text in new[]{1f,1.25f}){
            Style Theme()=>new Style(mode,scale,text);
            using(var f=new ManagerWindow(profiles,Theme()))Shot(f);
            using(var f=new ManagerWindow(new Profiles(Path.Combine(root,"empty")),Theme()))Shot(f);
            using(var f=new Editor(profiles,found[0].Copy(),Theme()))Shot(f);
            using(var f=new Options(found[0].Copy(),false,Theme()))Shot(f);
            using(var f=new Registration(found,Theme()))Shot(f);
            using(var f=new Chooser(link,Theme(),many))Shot(f);
            using(var f=new RecoveryWindow(many.Select(r=>r.Profile.Name).ToArray(),Theme()))Shot(f);
            using(var f=new Removal(many.Last().Profile,Theme()))Shot(f);
            using(var f=new Removal(many.Last().Profile,Theme(),true))Shot(f);
            using(var f=new Preferences(profiles,Theme()))Shot(f);
            using(var f=new SetupGuide(profiles,Theme(),(owner,draft)=>throw new Exception("unexpected guide edit"))){
                Shot(f);
                foreach(var label in All(f).OfType<Caption>().Where(c=>c.Visible))
                    Require(label.GetPreferredSize(new Size(label.Width,0)).Height<=label.Height+2,"setup guide clipped text: "+label.Text+" "+scale+"/"+text);
            }
            using(var f=new ReportPage(Health.Example(),Theme())){
                Shot(f);
                foreach(var label in All(f).OfType<Caption>().Where(c=>c.Visible))
                    Require(label.GetPreferredSize(new Size(label.Width,0)).Height<=label.Height+2,"report clipped text: "+label.Text);
            }
            foreach(Health.Guard guard in Enum.GetValues(typeof(Health.Guard))){
                using(var f=new ConnectionCheck(profiles,Theme(),Health.Example(0,Health.Package.Unknown,guard))){
                    Shot(f);
                    foreach(var label in All(f).OfType<Caption>().Where(c=>c.Visible))
                        Require(label.GetPreferredSize(new Size(label.Width,0)).Height<=label.Height+2,"connection check clipped text: "+guard+" "+label.Text+" "+scale+"/"+text);
                }
                layouts++;
            }
            layouts+=12;
        }
        Console.WriteLine("Validated "+layouts+" offscreen layouts across three appearances, four display scales and two text sizes.");
        Require(!Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories).Any(f=>f.EndsWith(".exe")||f.EndsWith(".lnk")),"offline artifacts only");
        Console.WriteLine("Profile manager, preview boundary, lifecycle, routing and parked control checks passed.");
    }
}
