using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal enum Step { Waiting, Updating, Checking, Opening, Ready, Stopping, Incomplete, Skipped }

// A completed storage check alone never counts as an open profile.
internal sealed class RecoveryWindow : ProfileWindow {
    readonly Label details;
    readonly Label[] stages;
    readonly Step[] states;
    readonly FrostPanel rows;
    readonly Choice stop;
    bool finished,stopping;
    internal event Action StopRequested;
    readonly string[] names;
    const string DefaultHelp="Reopening the profiles you used before the update.";
    const string Blocker="Keep your profile windows open. If the default ChatGPT app reopened, quit it to continue.";
    const string Failure="Use the profile manager to reopen any remaining profiles.";
    const string EarlyFailure="Once ChatGPT finishes updating, reopen your profiles from the profile manager.";
    const string Stopping="Waiting for the current step to finish. No further profiles will open automatically.";
    internal RecoveryWindow(string[] profileNames,Style style)
        :base(style,"Restoring profiles","ChatGPT Update") {
        names=new string[profileNames.Length+1];
        names[0]="ChatGPT update";
        Array.Copy(profileNames,0,names,1,profileNames.Length);
        stages=new Label[names.Length];
        states=new Step[names.Length];
        details=Copy(DefaultHelp,ui.Body,ui.Muted);
        foreach(string text in new[]{Blocker,Failure,EarlyFailure,Stopping}){
            details.Text=text;
            details.Height=Math.Max(details.Height,details.GetPreferredSize(new Size(contentWidth,0)).Height);
        }
        details.Text=DefaultHelp;
        next=details.Bottom+ui.Px(12);
        int visible=Math.Min(names.Length,5);
        int h=Math.Max(ui.Px(56),ui.Body.Height+ui.Px(24)), spacing=h;
        rows=new FrostPanel(ui){Height=visible*spacing,
            AccessibleName="Update and profile status",TabStop=visible<names.Length};
        Place(rows);
        int width=contentWidth-rows.ConfigureRows(h,names.Length);
        for(int i=0;i<names.Length;i++)AddRow(i,i*spacing,width,h);
        stop=Footer("Stop recovery",DialogResult.None,0,"Stopping won’t cancel the update.");
        Fit();
        stop.Click+=(s,e)=>{if(finished)Close();else RequestStop();};
        FormClosing+=(s,e)=>{
            if(!finished && e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;
                RequestStop();
            }
        };
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
        if(rows!=null && rows.Navigate(keyData))return true;
        return base.ProcessCmdKey(ref msg,keyData);
    }
    void AddRow(int index,int top,int width,int h){
        int gap=ui.Px(18);
        var row=new Panel{Top=top,Height=h,Width=width,BackColor=ui.Paper};
        int statusWidth=ui.Length("Checking storage",ui.Small)+ui.Px(14);
        var title=new Caption(ui){Text=names[index],Font=ui.Body,TextAlign=ContentAlignment.MiddleLeft,
            UseMnemonic=false,AutoEllipsis=true,AccessibleName=names[index],BackColor=ui.Panel,
            Left=ui.Px(50),Top=3,Height=h-6,Width=width-ui.Px(50)-gap-statusWidth};
        stages[index]=new Caption(ui){Font=ui.Small,TextAlign=ContentAlignment.MiddleRight,Left=title.Right,
            BackColor=ui.Panel,UseMnemonic=false,Width=statusWidth,Height=h-6,Top=3};
        row.Controls.AddRange(new Control[]{title,stages[index]});
        row.Paint+=(s,e)=>{
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Glass.Behind(g,row,ui);
            DrawStatus(g,states[index],stages[index].ForeColor,h);
        };
        rows.Controls.Add(row);
        Mark(index,index==0?Step.Updating:Step.Waiting);
    }
    void DrawStatus(Graphics g,Step state,Color color,int h) {
        var restore=g.Save();
        g.TranslateTransform(ui.Px(18),h/2f-ui.Px(9));
        g.ScaleTransform(ui.Scale,ui.Scale);
        using(var pen=new Pen(color,1.65f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
            if(state==Step.Ready){
                g.DrawEllipse(pen,1,1,16,16);
                g.DrawLines(pen,new[]{new Point(5,9),new Point(8,12),new Point(13,6)});
            }else if(state==Step.Incomplete){
                g.DrawEllipse(pen,1,1,16,16);
                g.DrawLine(pen,9,5,9,9);g.DrawLine(pen,9,12,9,12.4f);
            }else if(state==Step.Skipped || state==Step.Stopping){
                g.DrawLine(pen,4,9,14,9);
            }else if(state==Step.Waiting){
                g.DrawEllipse(pen,1,1,16,16);
                g.DrawLines(pen,new[]{new Point(9,5),new Point(9,9),new Point(12,11)});
            }else{
                g.DrawArc(pen,1,1,16,16,0,285);
                g.DrawLines(pen,new[]{new Point(10,5),new Point(12,1),new Point(8,0)});
            }
        }
        g.Restore(restore);
    }
    void RequestStop(){
        if(stopping)return;
        stopping=true;
        stop.Enabled=false;
        stop.Text="Stopping…";
        stop.AccessibleName=stop.Text;
        Footnote.Visible=false;
        heading.Text="Stopping recovery";
        details.Text=Stopping;
        for(int i=1;i<stages.Length;i++)
            if(states[i]!=Step.Ready && states[i]!=Step.Skipped)
                Mark(i,states[i]==Step.Waiting?Step.Skipped:Step.Stopping);
        StopRequested?.Invoke();
    }
    void Mark(int index,Step state) {
        states[index]=state;
        var cell=stages[index];
        string label=state==Step.Ready && index==0?"Complete":
            state==Step.Checking?"Checking storage":state==Step.Incomplete?"Check needed":
            state==Step.Stopping?"Stopping…":state.ToString();
        cell.Text=label;
        cell.AccessibleName=names[index]+", "+label;
        cell.ForeColor=state==Step.Ready?ui.Positive:state==Step.Incomplete?ui.Warning:
            state==Step.Waiting||state==Step.Skipped?ui.Muted:ui.Focus;
        cell.Parent.Invalidate();
        if(cell.IsHandleCreated)cell.AccessibilityObject.Name=cell.AccessibleName;
    }
    internal void Report(int index,Step state) {
        if(stopping || finished)return;
        if(index==0 && state==Step.Ready) {
            details.Text=DefaultHelp;
            Footnote.Text="Open profiles will stay open.";
        }
        Mark(index,state);
        if(index>0 && state==Step.Checking)rows.Reveal(stages[index].Parent);
    }
    internal void WaitingForExit(){if(!stopping&&!finished)details.Text=Blocker;}
    internal void Complete(bool success) {
        finished=true;
        if(success||stopping){ Close();return; }
        heading.Text="Recovery incomplete";
        details.Text=states[0]==Step.Ready?Failure:EarlyFailure;
        for(int i=0;i<stages.Length;i++) {
            if(states[i]==Step.Ready || states[i]==Step.Skipped)continue;
            Mark(i,states[i]==Step.Waiting?Step.Skipped:Step.Incomplete);
        }
        Footnote.Visible=false;
        stop.Text="Close";
        stop.AccessibleName=stop.Text;
    }
}
