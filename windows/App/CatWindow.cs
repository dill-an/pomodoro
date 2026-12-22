using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using PomoCat.Core;

namespace PomoCat
{
    /// The cat on screen: draws what `CatBrain` decides, and wakes up only when the next frame is due.
    /// It's a layered window, so Windows itself lets clicks through wherever his picture is see-through.
    internal sealed class CatWindow : Form
    {
        private readonly Sprites sprites;
        private readonly Settings settings;
        private readonly CatBrain brain;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Timer frameTimer = new Timer(), pointerTimer = new Timer { Interval = 50 }, surroundings = new Timer { Interval = 2000 };
        private double lastTick;
        private double? pointerLeft;
        private bool pointerOver, locked, gaming;

        private IntPtr memory, bitmap, previous, bits;
        private int[] pixels = new int[0];
        private (Anim, int, bool, int) drawn;

        /// Where he is, for placing the timer panel beside him.
        public Rectangle CatBounds => new Rectangle((int)Math.Round(brain.X), -(int)Math.Round(brain.Y) - brain.Height, brain.Width, brain.Height);
        public Display Display { get; private set; }
        public CatBrain Brain => brain;

        public CatWindow(Sprites sprites, Settings settings)
        {
            this.sprites = sprites;
            this.settings = settings;
            Display = HomeDisplay();
            brain = new CatBrain(sprites.Sheet, ScaleOn(Display), Display.CatArea);

            Text = "PomoCat";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            AccessibleName = "PomoCat";

            frameTimer.Tick += (s, e) => Step();
            pointerTimer.Tick += (s, e) => CheckPointer();
            surroundings.Tick += (s, e) => CheckSurroundings();
            SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;
            CreateHandle();
            surroundings.Start();
            UpdateVisibility();
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // Clicking him must not take the keyboard from what you're typing in.
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            base.WndProc(ref m);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); CheckPointer(); }

        protected override void Dispose(bool disposing)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            frameTimer.Dispose();
            pointerTimer.Dispose();
            surroundings.Dispose();
            FreeBitmap();
            base.Dispose(disposing);
        }

        // Requests

        /// Changes what he's up to, then redraws.
        public void Tell(Action<CatBrain> change)
        {
            CatchUp();
            change(brain);
            Draw();
            ScheduleNext();
        }

        public void SetHidden(bool hidden)
        {
            if (hidden == settings.CatHidden) return;
            settings.CatHidden = hidden;
            if (!hidden) brain.DropIn(Display.CatArea);
            UpdateVisibility();
        }

        public void SetSize(int size)
        {
            settings.CatSize = size;
            RefreshDisplay();
        }

        /// Goes to the chosen display, or adapts if the current one changed.
        public void RefreshDisplay()
        {
            var home = HomeDisplay();
            var moved = home.Id != Display.Id;
            Display = home;
            var scale = ScaleOn(home);
            if (!moved && scale == brain.Scale && home.CatArea.Equals(brain.Area)) return;
            Tell(b =>
            {
                b.SetScale(scale);
                if (moved) b.DropIn(home.CatArea); else b.SetArea(home.CatArea);
            });
        }

        private Display HomeDisplay() => Geometry.Home(settings.Display, Native.Displays(), d => d.Id, d => d.IsMain);
        private int ScaleOn(Display display) => Geometry.CatScales(display.Scale)[settings.CatSize];

        // Animation

        private bool Paused => settings.CatHidden || locked || gaming;
        private double Now => clock.Elapsed.TotalSeconds;

        private void CatchUp()
        {
            var now = Now;
            if (!Paused) brain.Tick(now - lastTick);
            lastTick = now;
        }

        private void Step()
        {
            CatchUp();
            CheckPointer();
            Draw();
            ScheduleNext();
        }

        private void ScheduleNext()
        {
            frameTimer.Stop();
            if (Paused) return;
            frameTimer.Interval = brain.IsFalling ? 10 : Math.Max(1, (int)Math.Ceiling(brain.TimeToNextFrame * 1000));
            frameTimer.Start();
        }

        private void UpdateVisibility()
        {
            lastTick = Now;
            if (Paused)
            {
                frameTimer.Stop();
                pointerTimer.Stop();
                Hide();
                return;
            }
            Draw();
            Show();
            Native.Raise(Handle);
            ScheduleNext();
        }

        private void Draw()
        {
            if (Paused) return;
            int w = brain.Width, h = brain.Height;
            if (pixels.Length != w * h) MakeBitmap(w, h);
            var look = (brain.Anim, brain.Frame, brain.Flipped, brain.Scale);
            if (!look.Equals(drawn))
            {
                sprites.Render(brain.Anim, brain.Frame, brain.Flipped, brain.Scale, pixels);
                Marshal.Copy(pixels, 0, bits, pixels.Length);
                drawn = look;
            }
            var at = new Native.POINT { X = CatBounds.X, Y = CatBounds.Y };
            var size = new Native.SIZE { W = w, H = h };
            var from = new Native.POINT();
            var blend = new Native.BLENDFUNCTION { Alpha = 255, Format = 1 };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, memory, ref from, 0, ref blend, 2);
        }

        private void MakeBitmap(int w, int h)
        {
            FreeBitmap();
            var info = new Native.BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
            memory = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.CreateDIBSection(memory, ref info, 0, out bits, IntPtr.Zero, 0);
            previous = Native.SelectObject(memory, bitmap);
            pixels = new int[w * h];
            drawn = default;
            drawn.Item4 = -1;
        }

        private void FreeBitmap()
        {
            if (memory == IntPtr.Zero) return;
            Native.SelectObject(memory, previous);
            Native.DeleteObject(bitmap);
            Native.DeleteDC(memory);
            memory = IntPtr.Zero;
        }

        // Pointer

        /// Tells him when he's being petted. Windows only reports movement over his visible pixels, so leaving is checked on a timer.
        private void CheckPointer()
        {
            if (Paused) return;
            // Something being dragged past isn't petting.
            if (((Native.GetAsyncKeyState(1) | Native.GetAsyncKeyState(2)) & 0x8000) != 0 || !Native.GetCursorPos(out var mouse)) return;
            double x = (mouse.X - CatBounds.X) / (double)brain.Scale, y = (mouse.Y - CatBounds.Y) / (double)brain.Scale;
            var near = sprites.Pixels.IsVisible(brain.Anim, brain.Frame, x, y, brain.Flipped)
                || brain.IsHovering && sprites.Pixels.IsInOutline(brain.Anim, x, y, brain.Flipped);
            if (near)
            {
                pointerLeft = null;
                if (!pointerOver) SetPointerOver(true);
            }
            else if (pointerOver)
            {
                if (pointerLeft == null) pointerLeft = Now;
                else if (Now - pointerLeft > 0.15) SetPointerOver(false);
            }
        }

        private void SetPointerOver(bool over)
        {
            pointerOver = over;
            pointerLeft = null;
            pointerTimer.Enabled = over;
            Tell(b => b.SetPointerOver(over));
        }

        // System

        private void CheckSurroundings()
        {
            var game = Native.GameIsFullScreen;
            if (game != gaming) { gaming = game; UpdateVisibility(); }
            RefreshDisplay();
            if (!Paused) Native.Raise(Handle);
        }

        private void OnDisplaysChanged(object sender, EventArgs e) { if (IsHandleCreated) BeginInvoke((Action)RefreshDisplay); }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason != SessionSwitchReason.SessionLock && e.Reason != SessionSwitchReason.SessionUnlock || !IsHandleCreated) return;
            BeginInvoke((Action)(() => { locked = e.Reason == SessionSwitchReason.SessionLock; UpdateVisibility(); }));
        }
    }
}
