using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Keep native popup positioning, keyboard navigation and screen reader semantics.
internal sealed class ProfileMenu : ToolStripRenderer {
    readonly Style ui;
    ProfileMenu(Style style){ui=style;}

    internal static ContextMenuStrip Create(Style ui,string accessibleName){
        var menu=new ContextMenuStrip{
            AccessibleName=accessibleName, Font=ui.Body, ShowImageMargin=false,
            ShowCheckMargin=false, ShowItemToolTips=false
        };
        if(ui.Contrast){
            menu.RenderMode=ToolStripRenderMode.System;
            return menu;
        }
        menu.Renderer=new ProfileMenu(ui);
        menu.Padding=new Padding(1,ui.Px(6),1,ui.Px(6));
        menu.ItemAdded+=(s,e)=>{
            if(!(e.Item is ToolStripMenuItem row))return;
            // Reserve the same leading icon column and trailing inset on every row.
            row.Padding=new Padding(ui.Px(42),ui.Px(8),ui.Px(16),ui.Px(8));
            int width=TextRenderer.MeasureText(row.Text,ui.Body).Width+ui.Px(62);
            menu.MinimumSize=new Size(Math.Max(width,menu.MinimumSize.Width),0);
        };
        menu.SizeChanged+=(s,e)=>{
            if(menu.Width<=1 || menu.Height<=1)return;
            using(var shape=Artwork.Round(menu.ClientRectangle,ui.Px(14)))
                menu.Region=new Region(shape);
        };
        return menu;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
        var box=e.ToolStrip.ClientRectangle;
        if(box.IsEmpty)return;
        var top=ui.Dark?Color.FromArgb(39,47,72):Color.FromArgb(254,254,255);
        var bottom=ui.Dark?Color.FromArgb(23,29,50):Color.FromArgb(233,238,252);
        using(var wash=new LinearGradientBrush(box,top,bottom,65f))
            e.Graphics.FillRectangle(wash,box);
    }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var edge=Color.FromArgb(ui.Dark?60:44,ui.Ink);
        using(var path=Artwork.Round(new RectangleF(.5f,.5f,e.ToolStrip.Width-1,e.ToolStrip.Height-1),ui.Px(14)))
        using(var pen=new Pen(edge))g.DrawPath(pen,path);
    }
    static bool Removal(ToolStripItem item)=>item.Text.StartsWith("Remove ",StringComparison.Ordinal);
    Color Accent(bool remove)=>remove
        ?(ui.Dark?Color.FromArgb(255,162,174):Color.FromArgb(174,33,61))
        :(ui.Dark?Color.FromArgb(165,195,255):Color.FromArgb(46,81,179));

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
        if(!e.Item.Enabled || !e.Item.Selected)return;
        var box=new Rectangle(Point.Empty,e.Item.Size);
        box.Inflate(-ui.Px(5),-ui.Px(1));
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var shape=Artwork.Round(box,ui.Px(9)))
        using(var fill=new SolidBrush(Color.FromArgb(ui.Dark?40:24,Accent(Removal(e.Item)))))
            e.Graphics.FillPath(fill,shape);
    }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
        int y=e.Item.Height/2;
        using(var line=new Pen(Color.FromArgb(40,ui.Ink)))
            e.Graphics.DrawLine(line,ui.Px(16),y,e.Item.Width-ui.Px(16),y);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
        var row=e.Item;
        bool remove=Removal(row);
        Color ink=!row.Enabled?ui.Muted:remove || row.Selected?Accent(remove):ui.Ink;
        var area=new Rectangle(ui.Px(42),0,row.Width-ui.Px(55),row.Height);
        TextRenderer.DrawText(e.Graphics,e.Text,ui.Body,area,ink,Style.Single|TextFormatFlags.EndEllipsis);
        var state=e.Graphics.Save();
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        e.Graphics.TranslateTransform(ui.Px(15),row.Height/2f-ui.Px(9));
        e.Graphics.ScaleTransform(ui.Scale,ui.Scale);
        using(var p=new Pen(!row.Enabled || remove || row.Selected?ink:ui.Muted,1.5f){
            StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
            Symbol(e.Graphics,p,row.Text);
        e.Graphics.Restore(state);
    }

    // The labels also distinguish the two startup actions and closed profile variants.
    static void Symbol(Graphics g,Pen p,string label){
        switch(label.Split(' ')[0]){
            case "Edit":
                g.DrawPolygon(p,new[]{new Point(2,16),new Point(3,12),new Point(13,2),new Point(16,5),new Point(6,15)});
                g.DrawLine(p,11,4,14,7);break;
            case "Create":case "Repair":
                g.DrawLines(p,new[]{new Point(9,3),new Point(15,3),new Point(15,9)});
                g.DrawLine(p,15,3,7,11);
                g.DrawLines(p,new[]{new Point(6,5),new Point(3,5),new Point(3,15),new Point(13,15),new Point(13,12)});break;
            case "Open":case "Turn":
                g.DrawArc(p,2.5f,3,13,13,-54,288);g.DrawLine(p,9,1,9,8);break;
            case "Close":
                g.DrawRectangle(p,2,3,14,12);g.DrawLine(p,2,7,16,7);break;
            case "Archive":
                g.DrawRectangle(p,2,3,14,4);g.DrawRectangle(p,3,7,12,8);g.DrawLine(p,7,10,11,10);break;
            case "Restore":
                g.DrawArc(p,3,3,12,12,-145,279);
                g.DrawLines(p,new[]{new Point(3,2),new Point(3,7),new Point(8,7)});break;
            case "Remove":
                g.DrawEllipse(p,2,2,14,14);g.DrawLine(p,6,9,12,9);break;
        }
    }
}
