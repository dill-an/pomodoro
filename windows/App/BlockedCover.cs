using System;
using System.Drawing;
using System.Windows.Forms;
using PomoCat.Core;

namespace PomoCat
{
    /// Covers a listed site with an angry cat. The tabs and address bar stay free, so you can go somewhere better,
    /// and the page underneath isn't touched, so nothing typed there is lost.
    internal sealed class BlockedCover : Form
    {
        private readonly Sprites sprites;
        private readonly Timer follow = new Timer { Interval = 50 }, animate = new Timer();
        private IntPtr browser;
        private int topOffset, frame, k = 1;

        public BlockedCover(Sprites sprites)
        {
            this.sprites = sprites;
            Text = "PomoCat: back to work";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            BackColor = Palette.Cream;
            AccessibleName = "This site is on your list. It will be there after your session.";
            follow.Tick += (s, e) => Follow();
            animate.Tick += (s, e) => NextFrame();
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            base.WndProc(ref m);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        public void Cover(IntPtr window, int barBottom)
        {
            var top = Native.VisibleBounds(window).Top;
            if (barBottom > top) topOffset = barBottom - top;
            if (Visible && browser == window) return;
            browser = window;
            frame = 0;
            if (!Follow()) return;
            follow.Start();
            Animate();
        }

        public void Uncover()
        {
            follow.Stop();
            animate.Stop();
            browser = IntPtr.Zero;
            Hide();
        }

        /// Stays on the browser as it moves. False once it's gone or something else is in front.
        private bool Follow()
        {
            var front = Native.GetForegroundWindow();
            Native.GetWindowThreadProcessId(front, out var pid);
            var ours = pid == System.Diagnostics.Process.GetCurrentProcess().Id;
            var r = Native.VisibleBounds(browser);
            if (front != browser && !ours || Native.IsIconic(browser) || r.IsEmpty) { Uncover(); return false; }
            var display = Display.Containing(new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
            k = display.UiScale;
            r = Rectangle.Intersect(r, display.Bounds);
            var top = r.Top + topOffset + (int)(8 * display.Scale);
            var place = Rectangle.FromLTRB(r.Left, top, r.Right, Math.Max(top + 1, r.Bottom));
            if (Bounds != place) Bounds = place;
            if (!Visible) Show();
            return true;
        }

        private void NextFrame()
        {
            var a = sprites.Sheet[Anim.Angry];
            frame = frame + 1 < a.Frames ? frame + 1 : a.LoopFrom;
            Invalidate(new Rectangle(0, Height / 2 - 170 * k, Width, 260 * k));
            Animate();
        }

        private void Animate()
        {
            animate.Interval = (int)(sprites.Sheet[Anim.Angry].Durations[frame] * 1000);
            animate.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = new Canvas(e.Graphics, k);
            int w = Width / k, h = Height / k, size = w >= 480 ? 32 : 16, y = h / 2 - 170;
            using (var cat = sprites.Picture(Anim.Angry, frame, 4 * k)) e.Graphics.DrawImageUnscaled(cat, (w - 256) / 2 * k, y * k);
            c.Centered("HEY! FOCUS!", 0, y + 272, w, 32, size, Palette.DarkRed);
            c.Centered("THIS SITE IS ON YOUR LIST.", 0, y + 320, w, 8, 8, Palette.Outline);
            c.Centered("IT WILL BE THERE AFTER YOUR SESSION.", 0, y + 338, w, 8, 8, Palette.Outline);
        }

        protected override void Dispose(bool disposing) { follow.Dispose(); animate.Dispose(); base.Dispose(disposing); }
    }
}
