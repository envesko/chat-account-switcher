# Regenerate Chat Account Switcher's multi-resolution icon with Windows PowerShell 5.1.
# Run .\assets\Build-Icon.ps1 -Verify to compare and decode each checked-in size.
param([switch]$Verify)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class ChatAccountSwitcherIcon {
    static readonly int[] Sizes = {16, 24, 32, 48, 64, 128, 256};

    static GraphicsPath Tile(float inset) {
        var path = new GraphicsPath();
        const float d = 46;
        float corner = 100 - d - inset;
        path.AddArc(inset, inset, d, d, 180, 90);
        path.AddArc(corner, inset, d, d, 270, 90);
        path.AddArc(corner, corner, d, d, 0, 90);
        path.AddArc(inset, corner, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    static void Rail(Graphics g, Color color, float width, bool spur) {
        using (var pen = new Pen(color, width)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            if (spur) g.DrawBezier(pen, 34, 74, 34, 46, 68, 60, 68, 31);
            else g.DrawLine(pen, 34, 74, 34, 25);
        }
    }
    static void Node(Graphics g, Color color, float x, float y, bool small) {
        const float r = 11.5f;
        using (var brush = new SolidBrush(color))
            g.FillEllipse(brush, x-r, y-r, 2*r, 2*r);
        if (!small) {
            using (var center = new SolidBrush(Color.FromArgb(38, 49, 139)))
                g.FillEllipse(center, x-4.8f, y-4.8f, 9.6f, 9.6f);
        }
    }
    // Draw each glyph at eight times its target size. A 16px taskbar icon
    // needs heavier rails and solid stops to keep the two routes distinct.
    static Bitmap Draw(int size) {
        bool small = size <= 24;
        int n = 8 * size;
        using (var art = new Bitmap(n, n, PixelFormat.Format32bppPArgb)) {
            using (var g = Graphics.FromImage(art))
            using (var tile = Tile(2))
            using (var body = new LinearGradientBrush(new Point(0, 0), new Point(100, 100),
                Color.FromArgb(85, 74, 211), Color.FromArgb(19, 107, 235)))
            using (var rim = new LinearGradientBrush(new Point(0, 0), new Point(0, 100),
                Color.FromArgb(155, 219, 248, 255), Color.FromArgb(65, 110, 202, 255))) {
                g.ScaleTransform(n/100f, n/100f);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                body.InterpolationColors = new ColorBlend {
                    Colors = new[] {Color.FromArgb(112, 102, 235), Color.FromArgb(47, 49, 161), Color.FromArgb(21, 107, 231)},
                    Positions = new[] {0f, .54f, 1f}
                };
                g.FillPath(body, tile);
                g.SetClip(tile);
                using (var light = new SolidBrush(Color.FromArgb(27, 198, 246, 255)))
                    g.FillEllipse(light, -80, -64, 184, 115);
                using (var blue = new SolidBrush(Color.FromArgb(40, 53, 204, 255)))
                    g.FillEllipse(blue, 20, 69, 154, 120);
                using (var edge = new Pen(rim, small ? 4f : 2.5f)) g.DrawPath(edge, tile);
                float width = small ? 10.7f : 9.2f;
                var ink = Color.FromArgb(50, 9, 15, 92);
                var mint = Color.FromArgb(112, 251, 216);
                g.TranslateTransform(0, 2);
                Rail(g, ink, width+2, true);
                Rail(g, ink, width+2, false);
                g.TranslateTransform(0, -2);
                Rail(g, mint, width, true);
                Rail(g, Color.White, width, false);
                Node(g, Color.White, 34, 25, small);
                Node(g, mint, 68, 31, small);
            }
            var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result)) {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(art, 0, 0, size, size);
            }
            return result;
        }
    }

    static byte[] Frame(int size) {
        using (var image = Draw(size))
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream)) {
            // Use a 32-bit DIB at every resolution. .NET Framework Icon.ToBitmap
            // cannot reliably decode compressed PNG frames in a multi-size ICO.
            w.Write(40); w.Write(size); w.Write(size * 2);
            w.Write((short)1); w.Write((short)32);
            w.Write(new byte[24]);
            int stride = ((size + 31) / 32) * 4;
            var mask = new byte[size * stride];
            for (int row=0; row<size; row++) for (int x=0; x<size; x++) {
                Color pixel = image.GetPixel(x, size-1-row);
                w.Write(pixel.ToArgb());
                if (pixel.A == 0) mask[row*stride+x/8] |= (byte)(128 >> (x%8));
            }
            w.Write(mask);
            return stream.ToArray();
        }
    }
    public static byte[] Build() {
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream)) {
            w.Write((short)0); w.Write((short)1); w.Write((short)Sizes.Length);
            var images = Array.ConvertAll(Sizes, Frame);
            int offset = 6 + 16 * Sizes.Length;
            for (int i=0; i<Sizes.Length; i++) {
                byte edge = (byte)(Sizes[i] % 256);
                w.Write(edge); w.Write(edge); w.Write((short)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(images[i].Length); w.Write(offset);
                offset += images[i].Length;
            }
            foreach (var frame in images) w.Write(frame);
            return stream.ToArray();
        }
    }

    [DllImport("user32.dll")]
    static extern IntPtr CreateIconFromResourceEx(byte[] data, int length, bool icon,
        int version, int width, int height, int flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    public static void Verify(byte[] data) {
        // A zero width in an ICO directory means 256. Some versions of
        // System.Drawing.Icon pick a smaller entry when given that request.
        // Decode the actual resource at each offset, without asking for scaling.
        using (var r = new BinaryReader(new MemoryStream(data))) {
            if (r.ReadUInt16()!=0 || r.ReadUInt16()!=1 || r.ReadUInt16()!=Sizes.Length)
                throw new InvalidDataException("Invalid ICO directory.");
            int offset = 6 + 16 * Sizes.Length;
            foreach (int size in Sizes) {
                int expected = 40 + size * (4 * size + ((size+31)/32)*4);
                if (r.ReadByte()!=size%256 || r.ReadByte()!=size%256 || r.ReadUInt16()!=0 ||
                    r.ReadUInt16()!=1 || r.ReadUInt16()!=32 || r.ReadInt32()!=expected ||
                    r.ReadInt32()!=offset)
                    throw new InvalidDataException("Invalid entry for " + size + "px.");
                var frame = new byte[expected];
                Buffer.BlockCopy(data, offset, frame, 0, expected);
                offset += expected;
                int center = 40 + 4 * ((size/2)*size + size/2);
                if (BitConverter.ToInt32(frame,0)!=40 || BitConverter.ToInt32(frame,4)!=size ||
                    BitConverter.ToInt32(frame,8)!=2*size || frame[43]!=0 || frame[center+3]<250)
                    throw new InvalidDataException("Invalid bitmap for " + size + "px.");
                var handle = CreateIconFromResourceEx(frame, expected, true, 0x30000, 0, 0, 0);
                if (handle==IntPtr.Zero) throw new InvalidDataException("Cannot decode " + size + "px.");
                try {
                    using (var icon = Icon.FromHandle(handle))
                        if (icon.Width!=size || icon.Height!=size)
                            throw new InvalidDataException("Unexpected decoded size for " + size + "px.");
                } finally { DestroyIcon(handle); }
            }
            if (offset!=data.Length) throw new InvalidDataException("Unexpected ICO contents.");
        }
    }
}
'@
$path = Join-Path $PSScriptRoot 'App.ico'
$bytes = [ChatAccountSwitcherIcon]::Build()
[ChatAccountSwitcherIcon]::Verify($bytes)
if ($Verify) {
    if ([Convert]::ToBase64String($bytes) -cne [Convert]::ToBase64String([IO.File]::ReadAllBytes($path))) {
        throw 'The checked-in icon differs from the generated icon.'
    }
} else {
    [IO.File]::WriteAllBytes($path, $bytes)
}
"Chat Account Switcher App.ico verified at 16, 24, 32, 48, 64, 128 and 256 px ($($bytes.Length) bytes)."
