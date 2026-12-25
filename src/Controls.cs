using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Standard semantic controls retain tab stops, screen reader names and keyboard activation.
internal sealed class Caption : Label {
    readonly Style ui;
    internal Caption(Style style) {
        ui=style;
        AutoSize=false;
        UseMnemonic=false;
        DoubleBuffered=true;
    }
    public override Size GetPreferredSize(Size proposed){
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.WordBreak;
        int w=proposed.Width>0?proposed.Width:Math.Max(1,Width);
        return TextRenderer.MeasureText(string.IsNullOrWhiteSpace(Text)?"Ag":Text,Font,new Size(w,int.MaxValue),flags);
    }
    protected override void OnPaintBackground(PaintEventArgs e)=>Glass.Behind(e.Graphics,this,ui);
    protected override void OnPaint(PaintEventArgs e) {
        var align=TextAlign;
        TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.WordBreak;
        if(align==ContentAlignment.MiddleLeft || align==ContentAlignment.MiddleRight || align==ContentAlignment.MiddleCenter)
            flags|=TextFormatFlags.VerticalCenter;
        if(align==ContentAlignment.MiddleRight)flags|=TextFormatFlags.Right;
        if(align==ContentAlignment.MiddleCenter)flags|=TextFormatFlags.HorizontalCenter;
        if(AutoEllipsis)flags=(flags & ~TextFormatFlags.WordBreak)|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
        TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,flags);
    }
}

internal sealed class Setting : CheckBox {
    readonly Style ui;
    readonly Bitmap portrait;
    bool hot;
    internal Setting(Style style,string label,bool value,int index,Profile p=null){
        ui=style;
        Text=AccessibleName=label;UseMnemonic=false;
        Checked=value;
        Font=p==null?ui.Body:ui.Title;
        ForeColor=ui.Ink;
        Height=Math.Max(ui.Px(p==null?48:72),Font.Height+ui.Px(20));
        Cursor=Cursors.Hand;TabIndex=index;
        if(p!=null && !ui.Contrast)portrait=Integration.Avatar(p.Icon,p.Accent,ui.Px(42));
        FlatStyle=FlatStyle.Flat;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|
            ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void Dispose(bool disposing){if(disposing)portrait?.Dispose();base.Dispose(disposing);}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        Glass.Behind(g,this,ui);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int left=ui.Px(18);
        if(hot && !ui.Contrast)Style.Surface(g,Rectangle.Inflate(ClientRectangle,-ui.Px(4),-ui.Px(3)),ui.Px(16),Glass.Tint(ui.Ink,15),Color.Transparent);
        if(portrait!=null){
            Glass.Avatar(g,portrait,left,(Height-portrait.Height)/2,ui);
            left+=portrait.Width+ui.Px(14);
        }
        int w=ui.Px(38),h=ui.Px(22),inset=ui.Px(3);
        var box=new Rectangle(Width-w-ui.Px(18),(Height-h)/2,w,h);
        Glass.Text(g,Text,Font,new Rectangle(left,0,box.Left-left-ui.Px(8),Height),ui.Ink);
        Color track=Checked?(ui.Dark?Color.FromArgb(154,187,255):Color.FromArgb(66,85,212)):
            (ui.Dark?Color.FromArgb(151,169,201):Color.FromArgb(96,113,139));
        if(ui.Contrast)track=Checked?SystemColors.Highlight:SystemColors.Window;
        Style.Surface(g,box,h/2,track,ui.Contrast?ui.Ink:Glass.Tint(ui.Ink,26));
        var knob=ui.Contrast?(Checked?SystemColors.HighlightText:ui.Ink):(ui.Dark?ui.Paper:Color.White);
        int d=h-2*inset;
        using(var brush=new SolidBrush(knob))g.FillEllipse(brush,Checked?box.Right-d-inset:box.Left+inset,box.Top+inset,d,d);
        if(Focused)Glass.Focus(g,ClientRectangle,ui,ui.Px(17),ui.Focus);
    }
}

internal sealed class Swatch : RadioButton {
    readonly Style ui;
    readonly bool artwork;
    bool hot;
    internal Swatch(Style style,bool icon,string label,string value,int index){
        ui=style;artwork=icon;
        Appearance=System.Windows.Forms.Appearance.Button;
        FlatStyle=FlatStyle.Flat;
        Tag=value;TabIndex=index;AccessibleName=label;
        Cursor=Cursors.Hand;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|
            ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        Glass.Behind(g,this,ui);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int d=artwork?ui.Px(42):ui.Px(30),x=(Width-d)/2,y=(Height-d)/2;
        if(artwork){
            if(Image!=null)Glass.Avatar(g,Image,x,y,ui);
        }else{
            using(var brush=new SolidBrush(ColorTranslator.FromHtml((string)Tag)))g.FillEllipse(brush,x,y,d,d);
            if(Checked)Glyph.Draw(g,Symbol.Check,x+d/2,y+d/2,ui.Px(18),Color.White);
        }
        if(Checked || hot || Focused){
            int pad=ui.Px(4);
            using(var pen=new Pen(Checked?ui.Focus:ui.Muted,Checked?ui.Px(2):ui.Scale))
                g.DrawEllipse(pen,x-pad,y-pad,d+2*pad,d+2*pad);
        }
        if(Focused)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-1),ui.Ink,ui.Panel);
    }
}

internal sealed class Field : Panel {
    readonly Style ui;
    readonly TextBox input;
    internal Field(Style style,TextBox text){
        ui=style;input=text;
        Height=input.PreferredHeight+ui.Px(24);
        DoubleBuffered=ResizeRedraw=true;
        input.SetBounds(ui.Px(15),ui.Px(12),Width-ui.Px(30),input.PreferredHeight);
        input.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
        input.GotFocus+=(s,e)=>Invalidate();
        input.LostFocus+=(s,e)=>Invalidate();
        Controls.Add(input);
    }
    protected override void OnPaintBackground(PaintEventArgs e)=>Glass.Behind(e.Graphics,this,ui);
    protected override void OnPaint(PaintEventArgs e){
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        Style.Surface(e.Graphics,ClientRectangle,ui.Px(16),ui.Panel,input.Focused?ui.Focus:
            ui.Contrast?ui.Ink:Glass.Tint(ui.Ink,48),input.Focused?ui.Px(2):ui.Scale);
    }
}
