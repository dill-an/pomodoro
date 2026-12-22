using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using PomoCat.Core;

namespace PomoCat
{
    /// The sheet and its pixels, loaded once from inside the .exe.
    internal sealed class Sprites
    {
        public SpriteSheet Sheet { get; }
        public SheetPixels Pixels { get; }

        public Sprites()
        {
            Sheet = new SpriteSheet(new StreamReader(Resource("cat_sheet.json")).ReadToEnd());
            using (var image = new Bitmap(Resource("cat_sheet.png")))
            {
                var argb = new int[image.Width * image.Height];
                var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(data.Scan0, argb, 0, argb.Length);
                image.UnlockBits(data);
                Pixels = new SheetPixels(Sheet, argb, image.Width, image.Height);
            }
        }

        public static Stream Resource(string name) =>
            Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name + " is missing from the app.");

        /// One frame at a whole-number scale, as pixels ready for a layered window (the art has no half-transparent pixels).
        public void Render(Anim anim, int frame, bool flipped, int scale, int[] into)
        {
            int w = Sheet.CellWidth, h = Sheet.CellHeight, stride = w * scale;
            for (var y = 0; y < h; y++)
            {
                var start = y * scale * stride;
                for (var x = 0; x < w; x++)
                {
                    var color = Pixels.At(anim, frame, x, y, flipped);
                    if ((color >> 24 & 255) == 0) color = 0;
                    for (var i = 0; i < scale; i++) into[start + x * scale + i] = color;
                }
                for (var i = 1; i < scale; i++) Array.Copy(into, start, into, start + i * stride, stride);
            }
        }

        public Bitmap Picture(Anim anim, int frame, int scale)
        {
            int w = Sheet.CellWidth * scale, h = Sheet.CellHeight * scale;
            var pixels = new int[w * h];
            Render(anim, frame, false, scale, pixels);
            var picture = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = picture.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            picture.UnlockBits(data);
            return picture;
        }

        /// His face, for the tray: the top part of his sitting pose, trimmed to its visible pixels.
        public Icon Face()
        {
            int left = 64, top = 64, right = 0, bottom = 0;
            void Trim(int until)
            {
                for (var y = 0; y < until; y++)
                    for (var x = 0; x < Sheet.CellWidth; x++)
                        if (Pixels.IsVisible(Anim.Idle, 0, x, y, false))
                        { left = Math.Min(left, x); right = Math.Max(right, x + 1); top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1); }
            }
            Trim(Sheet.CellHeight);
            var chin = top + (int)Math.Round((bottom - top) * 0.6);
            (left, right, bottom) = (Sheet.CellWidth, 0, 0);
            Trim(chin);
            int w = right - left, h = bottom - top, side = Math.Max(32, Math.Max(w, h));
            using (var icon = new Bitmap(side, side, PixelFormat.Format32bppArgb))
            {
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < w; x++)
                        icon.SetPixel((side - w) / 2 + x, (side - h) / 2 + y, Color.FromArgb(Pixels.At(Anim.Idle, 0, left + x, top + y, false)));
                var handle = icon.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); } finally { Native.DestroyIcon(handle); }
            }
        }
    }
}
