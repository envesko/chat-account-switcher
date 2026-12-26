using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Both galleries use offscreen, borderless child forms. ProfileWindow.Fit
// keeps the full layout in AutoScrollMinSize when the display is short.
internal static class GalleryCapture {
    static void Expand(Form form){
        // Expand only the outer form. Profile lists retain their own scrollbars.
        var full=form.AutoScrollMinSize;
        form.AutoScrollPosition=Point.Empty;
        form.AutoScrollMinSize=Size.Empty;
        form.AutoScroll=false;
        form.ClientSize=full;
        form.PerformLayout();
        if(full.IsEmpty || form.ClientSize!=full)
            throw new InvalidOperationException("Incomplete gallery layout for "+form.GetType().Name);
    }
    internal static void Park(Form form,bool gallery=false){
        form.TopMost=false;
        form.TopLevel=false;
        // WinForms can scroll repeatedly to a focused footer on first display.
        // A hidden form may already have a handle.
        if(gallery && !form.Visible && form.AutoScroll)Expand(form);
        form.FormBorderStyle=FormBorderStyle.None;
        form.ShowInTaskbar=false;
        form.Visible=true;
        form.CreateControl();
        form.PerformLayout();
        if(form.TopLevel || !form.Visible)
            throw new InvalidOperationException("Offscreen rendering requires a visible child control.");
    }
    internal static void Save(Form form,string path,Action<Form> checkPaint=null){
        if(form.TopLevel || form.FormBorderStyle!=FormBorderStyle.None)
            throw new InvalidOperationException("Gallery capture requires an offscreen child form.");
        var size=form.Size;
        var offset=form.AutoScrollPosition;
        bool scroll=form.AutoScroll;
        var full=form.AutoScrollMinSize;
        try{
            // Some walkthroughs edit an already parked form before capturing it.
            if(scroll)Expand(form);
            foreach(Control control in form.Controls)
                if(control.Visible && !form.ClientRectangle.Contains(control.Bounds))
                    throw new InvalidOperationException("Clipped gallery control: "+path+" "+control.Text);
            checkPaint?.Invoke(form);
            using(var image=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)){
                form.DrawToBitmap(image,form.ClientRectangle);
                image.Save(path,ImageFormat.Png);
            }
        }finally{
            if(scroll){
                form.AutoScrollMinSize=full;
                form.AutoScroll=true;
                form.Size=size;
                form.PerformLayout();
                form.AutoScrollPosition=new Point(-offset.X,-offset.Y);
            }
        }
    }
}
