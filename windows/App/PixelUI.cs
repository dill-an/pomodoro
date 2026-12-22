using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PomoCat
{
    /// Colors taken from the cat's own palette.
    internal static class Palette
    {
        private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
        public static readonly Color Outline = Hex(0x4A2C2A), Cream = Hex(0xFFE9C9), Tan = Hex(0xF2C795), Stripe = Hex(0xD99A62), Paw = Hex(0xFFFAF0),
            Red = Hex(0xE5423B), DarkRed = Hex(0xB02A30), Leaf = Hex(0x4F9D4A), Blue = Hex(0x7F8FC9);
    }

    /// Draws in interface pixels: everything is multiplied by a whole number, so edges stay sharp.
    internal sealed class Canvas
    {
        private static readonly PrivateFontCollection fonts = LoadFont();
        private static readonly Dictionary<int, Font> sizes = new Dictionary<int, Font>();
        private readonly Graphics g;
        private readonly int k;

        public Canvas(Graphics g, int scale)
        {
            this.g = g;
            k = scale;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        }

        private static PrivateFontCollection LoadFont()
        {
            var bytes = new MemoryStream();
            Sprites.Resource("PressStart2P-Regular.ttf").CopyTo(bytes);
            var memory = Marshal.AllocCoTaskMem((int)bytes.Length); // GDI+ reads from it for as long as the app runs
            Marshal.Copy(bytes.ToArray(), 0, memory, (int)bytes.Length);
            var collection = new PrivateFontCollection();
            collection.AddMemoryFont(memory, (int)bytes.Length);
            return collection;
        }

        private static Font FontOf(int pixels) =>
            sizes.TryGetValue(pixels, out var font) ? font : sizes[pixels] = new Font(fonts.Families[0], pixels, FontStyle.Regular, GraphicsUnit.Pixel);

        public void Fill(int x, int y, int w, int h, Color color)
        {
            using (var brush = new SolidBrush(color)) g.FillRectangle(brush, x * k, y * k, w * k, h * k);
        }

        /// A filled box with stepped corners.
        public void Box(int x, int y, int w, int h, Color fill, Color? border = null)
        {
            foreach (var r in Steps(x, y, w, h)) Fill(r.X, r.Y, r.Width, r.Height, border ?? Palette.Outline);
            foreach (var r in Steps(x + 2, y + 2, w - 4, h - 4)) Fill(r.X, r.Y, r.Width, r.Height, fill);
        }

        public static Rectangle[] Steps(int x, int y, int w, int h) =>
            new[] { new Rectangle(x + 4, y, w - 8, h), new Rectangle(x + 2, y + 2, w - 4, h - 4), new Rectangle(x, y + 4, w, h - 8) };

        /// Every character is `size` wide and tall. Sharp only at multiples of 8.
        public void Text(string text, int x, int y, int size, Color color)
        {
            using (var brush = new SolidBrush(color))
                for (var i = 0; i < text.Length; i++)
                    if (text[i] != ' ') g.DrawString(text[i].ToString(), FontOf(size * k), brush, (x + i * size) * k, y * k, StringFormat.GenericTypographic);
        }

        public void Centered(string text, int x, int y, int w, int h, int size, Color color) =>
            Text(text, x + (w - text.Length * size) / 2, y + (h - size) / 2, size, color);

        public static List<string> Wrap(string text, int columns)
        {
            var lines = new List<string> { "" };
            foreach (var word in text.Split(' '))
            {
                var last = lines.Count - 1;
                if (lines[last] == "") lines[last] = word;
                else if (lines[last].Length + 1 + word.Length <= columns) lines[last] += " " + word;
                else lines.Add(word);
            }
            return lines;
        }
    }

    internal sealed class PixelLabel : Control
    {
        private readonly int k, size;
        private readonly bool centered;
        private readonly List<string> lines;
        private Color color;
        public const int LineHeight = 14;

        public PixelLabel(int k, string text, int x, int y, int w, int size = 8, Color? color = null, bool centered = false)
        {
            this.k = k;
            this.size = size;
            this.centered = centered;
            this.color = color ?? Palette.Outline;
            lines = Canvas.Wrap(text, w / size);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.StaticText;
            BackColor = Palette.Cream;
            base.Text = AccessibleName = text;
            LogicalHeight = lines.Count == 1 ? size : lines.Count * LineHeight;
            Bounds = new Rectangle(x * k, y * k, w * k, LogicalHeight * k);
        }

        public int LogicalHeight { get; }

        public void Set(string text, Color? newColor = null)
        {
            if (text == Text && (newColor ?? color) == color) return;
            color = newColor ?? color;
            base.Text = AccessibleName = text;
            lines.Clear();
            lines.Add(text);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = new Canvas(e.Graphics, k);
            for (var i = 0; i < lines.Count; i++) c.Text(lines[i], centered ? (Width / k - lines[i].Length * size) / 2 : 0, i * LineHeight, size, color);
        }
    }

    internal sealed class PixelButton : Button
    {
        private readonly int k;
        private readonly Action action;
        private readonly Timer repeat;
        private bool pressed;
        private Color fill;

        public PixelButton(int k, string text, int x, int y, int w, int h, Color fill, Action action, bool repeats = false, string accessibleName = null)
        {
            this.k = k;
            this.fill = fill;
            this.action = action;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Text = text;
            AccessibleName = accessibleName;
            Bounds = new Rectangle(x * k, y * k, w * k, h * k);
            if (!repeats) return;
            repeat = new Timer();
            repeat.Tick += (s, e) => { repeat.Interval = 70; action(); };
        }

        public void Set(string text, Color newFill)
        {
            if (Text == text && fill == newFill) return;
            Text = text;
            fill = newFill;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            Invalidate();
            if (repeat == null) return;
            action();
            repeat.Interval = 400;
            repeat.Start();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            repeat?.Stop();
            base.OnMouseUp(e); // runs OnClick
            pressed = false;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            // Runs after the click is over, since many of these replace the page the button is on.
            if (repeat == null) BeginInvoke(action); else if (!pressed) action(); // a repeating button already ran when it went down
        }

        protected override void Dispose(bool disposing) { repeat?.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = new Canvas(e.Graphics, k);
            int w = Width / k, h = Height / k;
            c.Fill(0, 0, w, h, Parent?.BackColor ?? Palette.Cream);
            c.Box(0, 0, w, h, fill);
            var shade = Color.FromArgb(64, Palette.Outline);
            if (pressed) c.Fill(4, 2, w - 8, h - 4, shade); else c.Fill(4, h - 4, w - 8, 2, shade);
            var dark = fill == Palette.Red || fill == Palette.Leaf || fill == Palette.Blue;
            c.Centered(Text, 0, pressed ? 2 : 0, w, h, 8, dark ? Palette.Paw : Palette.Outline);
            if (!Focused || !ShowFocusCues) return;
            var ring = dark ? Palette.Paw : Palette.Outline;
            c.Fill(4, 4, w - 8, 2, ring); c.Fill(4, h - 6, w - 8, 2, ring); c.Fill(4, 4, 2, h - 8, ring); c.Fill(w - 6, 4, 2, h - 8, ring);
        }
    }

    internal sealed class PixelSwitch : CheckBox
    {
        private readonly int k;

        public PixelSwitch(int k, string name, bool on, int x, int y, Action<bool> action)
        {
            this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            AutoSize = false;
            AccessibleName = name;
            Checked = on;
            Bounds = new Rectangle(x * k, y * k, 44 * k, 24 * k);
            CheckedChanged += (s, e) => { Invalidate(); action(Checked); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = new Canvas(e.Graphics, k);
            c.Fill(0, 0, 44, 24, Palette.Cream);
            c.Box(0, 0, 44, 24, Checked ? Palette.Leaf : Palette.Stripe);
            var knob = Checked ? 20 : 0;
            c.Box(knob, 0, 24, 24, Palette.Paw);
            if (Focused && ShowFocusCues) c.Fill(knob + 8, 8, 8, 8, Palette.Outline);
        }
    }

    internal sealed class PixelBar : Control
    {
        private readonly int k;
        private double fraction;
        private Color color = Palette.Red;

        public PixelBar(int k, int x, int y, int w, int h)
        {
            this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            Bounds = new Rectangle(x * k, y * k, w * k, h * k);
        }

        public void Set(double newFraction, Color newColor)
        {
            if (fraction == newFraction && color == newColor) return;
            fraction = newFraction;
            color = newColor;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = new Canvas(e.Graphics, k);
            int w = Width / k, h = Height / k;
            c.Fill(0, 0, w, h, Palette.Cream);
            c.Box(0, 0, w, h, Palette.Paw);
            c.Fill(4, 4, (int)Math.Round((w - 8) * Math.Min(1, Math.Max(0, fraction)) / 2) * 2, h - 8, color);
        }
    }

    /// One small tomato per focus session, filled in once it's finished.
    internal sealed class TomatoRow : Control
    {
        private static readonly string[] Shape = { "..gg.g..", "..ggg...", ".rrgrrr.", "rhrrrrrr", "rhrrrrrR", "rrrrrrrR", ".rrrrrR.", "..RRRR.." };
        private readonly int k, count;
        private int filled = -1;

        public static int WidthOf(int count) => count * 24 - 8;

        public TomatoRow(int k, int count, int x, int y)
        {
            this.k = k;
            this.count = count;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.StaticText;
            Bounds = new Rectangle(x * k, y * k, WidthOf(count) * k, 16 * k);
        }

        public void Set(int value)
        {
            if (value == filled) return;
            filled = value;
            AccessibleName = $"{filled} of {count} sessions until a long break";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = new Canvas(e.Graphics, k);
            c.Fill(0, 0, Width / k, Height / k, Palette.Cream);
            for (var i = 0; i < count; i++)
                for (var y = 0; y < 8; y++)
                    for (var x = 0; x < 8; x++)
                    {
                        var key = Shape[y][x];
                        if (key == '.') continue;
                        var color = i >= filled ? Palette.Stripe : key == 'g' ? Palette.Leaf : key == 'r' ? Palette.Red : key == 'R' ? Palette.DarkRed : Palette.Paw;
                        c.Fill(i * 24 + x * 2, y * 2, 2, 2, color);
                    }
        }
    }
}
