using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The artwork is local. Neither the desktop nor other windows are sampled.
// A second, softened pass under the glass lets the pattern continue through it.
internal static class Glass {
    const int N=560;
    static readonly Lazy<Bitmap>[] fields={
        new Lazy<Bitmap>(()=>Render(false,false)),new Lazy<Bitmap>(()=>Render(false,true)),
        new Lazy<Bitmap>(()=>Render(true,false)),new Lazy<Bitmap>(()=>Render(true,true))
    };
    static double Bell(double v)=>Math.Exp(-v*v);
    static int Channel(double v)=>Math.Min(255,Math.Max(0,(int)(v+.5)));
    static Bitmap Render(bool dark,bool frost){
        var bits=new int[N*N];
        var noise=new Random(19);
        for(int i=0;i<N;i++){
            double y=i/(N-1.0);
            for(int j=0;j<N;j++){
                double x=j/(N-1.0);
                double blue=Bell((x-.92)/.47)*Bell((y-.08)/.46);
                double sea=Bell((x+.06)/.45)*Bell((y-.70)/.36);
                double violet=Bell((x-.73)/.43)*Bell((y-.93)/.50);
                // Overlapping arcs of cool light. Feather their edges under the list.
                double a=y-.60+.69*x*x+.055*Math.Sin(6*x);
                double b=y-.89+.48*x-.19*Math.Sin(4.4*x);
                double first=Bell(a/(frost?.16:a<0?.105:.035))*(.25+.75*x);
                double second=Bell(b/(frost?.17:b>0?.09:.025))*(1-x*.7);
                double edge=frost?0:(Bell(a/.0024)*x+Bell(b/.0025)*(1-x))*15;
                double grain=(noise.NextDouble()-.5)*(dark?2.4:2)+edge;
                double r,g,z;
                if(dark){
                    r=14+29*blue+3*sea+32*violet+28*first+5*second+grain;
                    g=19+39*blue+30*sea+14*violet+45*first+25*second+grain;
                    z=37+82*blue+42*sea+51*violet+61*first+31*second+grain;
                }else{
                    r=241-46*blue-57*sea-16*violet-17*first-17*second+grain;
                    g=246-34*blue-8*sea-27*violet-7*first+4*second+grain;
                    z=255-5*sea-3*blue+grain;
                }
                bits[i*N+j]=unchecked((int)0xff000000)|Channel(r)<<16|Channel(g)<<8|Channel(z);
            }
        }
        var result=new Bitmap(N,N,PixelFormat.Format32bppPArgb);
        var buffer=result.LockBits(new Rectangle(0,0,N,N),ImageLockMode.WriteOnly,result.PixelFormat);
        try{Marshal.Copy(bits,0,buffer.Scan0,bits.Length);}finally{result.UnlockBits(buffer);}
        return result;
    }
    internal static Color Tint(Color c,int alpha)=>Color.FromArgb(alpha,c);
    internal static void Plate(Graphics g,Rectangle r,int radius,Color top,Color bottom,Color rim,Color baseRim,float width=1){
        var box=new RectangleF(r.X+width/2,r.Y+width/2,r.Width-width,r.Height-width);
        if(box.Width<2 || box.Height<2)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Artwork.Round(box,Math.Min(radius,Math.Min(box.Width,box.Height)/2)))
        using(var fill=new LinearGradientBrush(r,top,bottom,80f))
        using(var edge=new LinearGradientBrush(r,rim,baseRim,75f))
        using(var pen=new Pen(edge,width)){
            g.FillPath(fill,path);
            g.DrawPath(pen,path);
        }
    }
    internal static void Pane(Graphics g,Rectangle r,Style ui,int radius,bool hot=false){
        if(ui.Contrast){Style.Surface(g,r,radius,hot?ui.Hover:ui.Panel,ui.Ink);return;}
        var white=Color.White;
        int lift=hot?18:0;
        if(ui.Dark)
            Plate(g,r,radius,Tint(white,29+lift),Tint(white,13+lift),Tint(white,73+lift),Tint(white,29),ui.Scale);
        else
            Plate(g,r,radius,Tint(white,195+lift),Tint(white,126+lift),white,Tint(Color.FromArgb(109,133,195),62),ui.Scale);
    }
    static void Shadow(Graphics g,Rectangle r,Style ui){
        // The same edge falloff is used in the parent's margin and in each
        // rounded corner so the rectangular child windows cannot leave seams.
        if(ui.Contrast || r.Width<5 || r.Height<5)return;
        for(int i=0;i<10;i++){
            var area=r;
            int n=ui.Px(i);
            area.Inflate(n,n);
            area.Offset(0,ui.Px(4));
            using(var shape=Artwork.Round(area,ui.Px(22)+n))
            using(var ink=new SolidBrush(Color.FromArgb(i<3?4:i<6?3:1,5,15,54)))
                g.FillPath(ink,shape);
        }
    }
    // Paint the same region of the form behind every windowed WinForms child.
    // This also keeps the sheet fixed when its rows scroll.
    internal static void Behind(Graphics g,Control c,Style ui){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int x=0,y=0;
        Control root=c;
        FrostPanel panel=null;
        Rectangle sheet=Rectangle.Empty;
        while(root!=null){
            if(root is FrostPanel group){
                panel=group;
                sheet=new Rectangle(-x,-y,root.ClientSize.Width,root.ClientSize.Height);
            }
            if(root is Form || root.Parent==null)break;
            x+=root.Left;y+=root.Top;
            root=root.Parent;
        }
        if(ui.Contrast)g.Clear(ui.Paper);
        else {
            var area=new Rectangle(-x,-y,Math.Max(1,root.ClientSize.Width),Math.Max(1,root.ClientSize.Height));
            var previous=g.InterpolationMode;
            g.InterpolationMode=InterpolationMode.Bilinear;
            int k=ui.Dark?2:0;
            g.DrawImage(fields[k].Value,area);
            if(root==c){
                foreach(Control other in root.Controls)
                    if(other is FrostPanel && other.Visible)Shadow(g,other.Bounds,ui);
            }
            if(panel!=null && sheet.Width>4 && sheet.Height>4){
                Shadow(g,sheet,ui);
                var state=g.Save();
                using(var path=Artwork.Round(RectangleF.Inflate(sheet,-1,-1),panel.Radius)){
                    g.SetClip(path,CombineMode.Intersect);
                    g.DrawImage(fields[k+1].Value,area);
                }
                g.Restore(state);
            }
            g.InterpolationMode=previous;
        }
        if(panel==null || sheet.Width<5 || sheet.Height<5)return;
        Pane(g,sheet,ui,panel.Radius);
        if(panel.Pitch<1)return;
        int offset=panel.AutoScrollPosition.Y;
        int inset=ui.Px(18);
        using(var rule=new Pen(ui.Contrast?ui.Ink:Tint(ui.Dark?Color.White:ui.Ink,ui.Dark?32:27),ui.Scale)){
            for(int n=offset+panel.Pitch;n<sheet.Height-1;n+=panel.Pitch)
                if(n>1)g.DrawLine(rule,sheet.Left+inset,sheet.Top+n,sheet.Right-inset,sheet.Top+n);
        }
    }
    internal static void Focus(Graphics g,Rectangle box,Style ui,int radius,Color color){
        box.Inflate(-ui.Px(3),-ui.Px(3));
        Style.Surface(g,box,radius,Color.Transparent,color,ui.Px(2));
    }
    internal static void Text(Graphics g,string text,Font font,Rectangle box,Color color,bool centered=false){
        if(box.Width<=0 || box.Height<=0 || string.IsNullOrEmpty(text))return;
        var flags=Style.Single|TextFormatFlags.EndEllipsis;
        if(centered)flags|=TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(g,text,font,box,color,flags);
    }
    internal static void Avatar(Graphics g,Image image,int x,int y,Style ui,bool disabled=false){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int d=image.Width;
        using(var b=new TextureBrush(image,WrapMode.Clamp)){
            b.TranslateTransform(x,y);
            g.FillEllipse(b,x,y,d,d);
        }
        if(disabled)using(var wash=new SolidBrush(Tint(ui.Paper,128)))g.FillEllipse(wash,x,y,d,d);
        using(var edge=new Pen(Tint(ui.Dark?Color.White:Color.Black,ui.Dark?62:32),ui.Scale))g.DrawEllipse(edge,x,y,d,d);
    }
}

internal sealed class FrostPanel : Panel {
    readonly Style ui;
    internal int Pitch;
    internal int Radius=>ui.Px(22);
    internal int Rail {get;private set;}
    int first,maximum,grab=-1,delta;
    internal FrostPanel(Style style){
        ui=style;
        DoubleBuffered=true;
        ResizeRedraw=true;
        Scroll+=(s,e)=>Invalidate(true);
    }
    // Keep whole rows in view. High contrast retains the Windows scrollbar.
    internal int ConfigureRows(int pitch,int count){
        Pitch=count==0?0:pitch;
        first=delta=0;
        int overflow=Math.Max(0,count-Height/pitch);
        AutoScroll=ui.Contrast && overflow>0;
        maximum=ui.Contrast?0:overflow;
        Rail=maximum==0?0:ui.Px(14);
        return AutoScroll?SystemInformation.VerticalScrollBarWidth:Rail;
    }
    Rectangle Thumb(){
        int inset=ui.Px(22),track=Height-2*inset;
        int h=Math.Max(ui.Px(16),track*Height/(Height+maximum*Pitch));
        int y=inset+(track-h)*first/maximum;
        return new Rectangle(Width-ui.Px(10),y,ui.Px(4),h);
    }
    protected override void OnPaintBackground(PaintEventArgs e){
        Glass.Behind(e.Graphics,this,ui);
        if(maximum>0){
            var box=Thumb();
            Style.Surface(e.Graphics,box,ui.Px(2),Glass.Tint(ui.Muted,grab<0?135:225),Color.Transparent);
        }
    }
    protected override void OnControlAdded(ControlEventArgs e){
        base.OnControlAdded(e);
        e.Control.Enter+=ChildEntered;
    }
    protected override void OnControlRemoved(ControlEventArgs e){
        e.Control.Enter-=ChildEntered;
        base.OnControlRemoved(e);
    }
    void ChildEntered(object sender,EventArgs e)=>Reveal((Control)sender);
    internal void Reveal(Control child){
        if(AutoScroll){ScrollControlIntoView(child);return;}
        if(maximum==0)return;
        if(child.Top<0)MoveTo(first+child.Top/Pitch);
        else if(child.Bottom>Height)MoveTo(first+(child.Bottom-Height)/Pitch);
    }
    void MoveTo(int pos){
        pos=Math.Min(maximum,Math.Max(0,pos));
        if(pos==first)return;
        int shift=(first-pos)*Pitch;
        first=pos;
        SuspendLayout();
        try{foreach(Control row in Controls)row.Top+=shift;}
        finally{ResumeLayout();Invalidate(true);}
    }
    internal bool Navigate(Keys key){
        bool native=AutoScroll && VerticalScroll.Visible && Pitch>0;
        if(!native && maximum==0)return false;
        int page=Height/Pitch;
        int pos=native?-AutoScrollPosition.Y/Pitch:first;
        if(key==Keys.Home)pos=0;
        else if(key==Keys.End)pos=native?VerticalScroll.Maximum/Pitch:maximum;
        else if(key==Keys.PageUp)pos-=page;
        else if(key==Keys.PageDown)pos+=page;
        else return false;
        if(native)AutoScrollPosition=new Point(0,Math.Max(0,pos)*Pitch);
        else MoveTo(pos);
        // Keep the active column and skip any unavailable callback destinations.
        if(ContainsFocus)foreach(Control row in Controls){
            if(!row.Focused || row.Top>=0 && row.Bottom<=Height)continue;
            for(int i=0;i<page;i++){
                int top=row.Top<0?i*Pitch:Height-(i+1)*Pitch;
                foreach(Control next in Controls)
                    if(next.Top==top && next.Left==row.Left && next.CanSelect){
                        next.Focus();return true;
                    }
            }
            if(FindForm()?.CancelButton is Control cancel && cancel.CanSelect)cancel.Focus();
            break;
        }
        return true;
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key)=>Navigate(key)||base.ProcessCmdKey(ref m,key);
    protected override void OnMouseWheel(MouseEventArgs e){
        if(maximum==0){base.OnMouseWheel(e);return;}
        delta+=e.Delta;
        int unit=SystemInformation.MouseWheelScrollDelta;
        MoveTo(first-delta/unit);
        delta%=unit;
        if(e is HandledMouseEventArgs handled)handled.Handled=true;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(maximum>0 && e.Button==MouseButtons.Left && e.X>=Width-Rail){
            var box=Thumb();
            grab=e.Y>=box.Top && e.Y<box.Bottom?e.Y-box.Top:box.Height/2;
            Capture=true;Drag(e.Y);
        }
        base.OnMouseDown(e);
    }
    void Drag(int y){
        int travel=Height-2*ui.Px(22)-Thumb().Height;
        if(travel>0)MoveTo((int)Math.Round((y-grab-ui.Px(22))*maximum/(double)travel));
    }
    protected override void OnMouseMove(MouseEventArgs e){if(grab>=0)Drag(e.Y);base.OnMouseMove(e);}
    protected override void OnMouseCaptureChanged(EventArgs e){
        if(!Capture){grab=-1;Invalidate();}
        base.OnMouseCaptureChanged(e);
    }

}

internal enum Symbol { None, Add, Back, Next, Callback, Gear, More, Archive, Restore, Check, Retry, Remove }
internal static class Glyph {
    internal static void Draw(Graphics g,Symbol kind,int cx,int cy,int size,Color color){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(cx,cy);
        g.ScaleTransform(size/24f,size/24f);
        g.TranslateTransform(-12,-12);
        using(var p=new Pen(color,2.1f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        using(var b=new SolidBrush(color)){
            void Line(params int[] xy){
                var points=new Point[xy.Length/2];
                for(int i=0;i<points.Length;i++)points[i]=new Point(xy[i*2],xy[i*2+1]);
                g.DrawLines(p,points);
            }
            switch(kind){
                case Symbol.More:
                    for(int i=5;i<=19;i+=7)g.FillEllipse(b,i-1.7f,10.3f,3.4f,3.4f);break;
                case Symbol.Add: Line(4,12,20,12);Line(12,4,12,20);break;
                case Symbol.Next:Line(4,12,20,12);Line(13,5,20,12,13,19);break;
                case Symbol.Back:Line(20,12,4,12);Line(11,5,4,12,11,19);break;
                case Symbol.Check:Line(4,12,10,18,20,6);break;
                case Symbol.Callback:
                    Line(8,4,3,9,8,14);Line(3,9,15,9);
                    g.DrawArc(p,10,9,10,10,-90,180);Line(15,19,10,19);break;
                case Symbol.Retry: case Symbol.Restore:
                    g.DrawArc(p,3,3,18,18,200,298);Line(3,3,3,9,9,9);break;
                case Symbol.Archive:
                    g.DrawRectangle(p,2,4,20,5);Line(4,10,4,20,20,20,20,10);Line(10,13,14,13);break;
                case Symbol.Remove:
                    Line(4,6,20,6);Line(9,6,9,3,15,3,15,6);Line(6,7,7,21,17,21,18,7);Line(10,10,10,17);Line(14,10,14,17);break;
                case Symbol.Gear:
                    g.DrawEllipse(p,8.7f,8.7f,6.6f,6.6f);
                    var shape=new PointF[32];
                    for(int i=0;i<32;++i){
                        double a=(i-.5)*Math.PI/16;
                        float r=i%4<2?10.4f:8.3f;
                        shape[i]=new PointF(12+r*(float)Math.Cos(a),12+r*(float)Math.Sin(a));
                    }
                    g.DrawPolygon(p,shape);break;
            }
        }
        g.Restore(state);
    }
}
