using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using PomoCat.Core;

namespace PomoCat
{
    internal enum Page { Timer, Settings, Sites, Explain }

    /// The timer, its settings and the site list. Closes when you click elsewhere or press Esc.
    internal sealed class TimerPanel : Form
    {
        private const int PanelWidth = 304, Margins = 16, Inner = PanelWidth - Margins * 2, TitleBar = 28;
        private readonly PomoApp app;
        private int k = 1;
        private int height;
        private DateTime closedAt;
        /// Block Sites was the switch that led to the explanation.
        private bool wantsBlocking;

        private PixelLabel phaseLabel, timeLabel;
        private PixelBar bar;
        private TomatoRow tomatoes;
        private PixelButton startButton;
        private TextBox sites;

        public Page Page { get; private set; }

        public TimerPanel(PomoApp app)
        {
            this.app = app;
            Text = "PomoCat";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            BackColor = Palette.Cream;
            Deactivate += (s, e) => ClosePanel();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Native.WS_EX_TOOLWINDOW;
                p.ClassStyle |= 0x20000; // drop shadow
                return p;
            }
        }

        protected override bool ProcessCmdKey(ref Message m, Keys key)
        {
            if (key != Keys.Escape) return base.ProcessCmdKey(ref m, key);
            ClosePanel();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; ClosePanel(); }
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var c = new Canvas(e.Graphics, k);
            c.Box(0, 0, PanelWidth, height, Palette.Cream);
            c.Fill(2, 4, PanelWidth - 4, TitleBar - 6, Palette.Red);
            c.Fill(4, 2, PanelWidth - 8, 2, Palette.Red);
            c.Fill(0, TitleBar - 2, PanelWidth, 2, Palette.Outline);
            c.Text("POMOCAT", 12, 10, 8, Palette.Paw);
        }

        // Opening and closing

        public void ToggleBeside(Rectangle cat, Display display)
        {
            if (CloseIfOpen()) return;
            Prepare(display);
            var (x, y) = Geometry.Place(Width, Height, new Area(cat.X, cat.Y, cat.Width, cat.Height), new Area(display.Work.X, display.Work.Y, display.Work.Width, display.Work.Height), 8 * k);
            Open(x, y);
        }

        /// By the tray icon, wherever the taskbar is.
        public void ToggleAt(Point pointer)
        {
            if (CloseIfOpen()) return;
            var display = Display.Containing(pointer);
            Prepare(display);
            Open(Clamp(pointer.X - Width / 2, display.Work.Left, display.Work.Right - Width), Clamp(pointer.Y - Height, display.Work.Top, display.Work.Bottom - Height));
        }

        private int Clamp(int n, int low, int high) => Math.Max(low + 8 * k, Math.Min(n, high - 8 * k));

        private void Prepare(Display display)
        {
            k = display.UiScale;
            Show(Page.Timer);
        }

        private bool CloseIfOpen()
        {
            // The click that toggles the panel may already have closed it by taking focus away.
            if (Visible) { ClosePanel(); return true; }
            return (DateTime.UtcNow - closedAt).TotalSeconds < 0.25;
        }

        private void Open(int x, int y)
        {
            Location = new Point(x, y);
            Show();
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        public void ClosePanel()
        {
            if (!Visible) return;
            SaveSites();
            closedAt = DateTime.UtcNow;
            Hide();
        }

        // Pages

        public void Show(Page page)
        {
            SaveSites();
            Page = page;
            SuspendLayout();
            foreach (var old in Controls.Cast<Control>().ToArray()) { Controls.Remove(old); old.Dispose(); }
            (phaseLabel, timeLabel, bar, tomatoes, startButton) = (null, null, null, null, null);
            var y = page == Page.Timer ? TimerPage() : page == Page.Settings ? SettingsPage() : page == Page.Sites ? SitesPage() : ExplainPage();
            Add(new PixelButton(k, "X", PanelWidth - 28, 4, 20, 18, Palette.Cream, ClosePanel, false, "Close"));
            height = y + Margins;
            var size = new Size(PanelWidth * k, height * k);
            // Keep the bottom edge on the screen when a page is taller than the last one.
            if (Visible)
            {
                var work = Display.Containing(new Point(Left + Width / 2, Top + 1)).Work;
                Location = new Point(Left, Math.Max(work.Top, Math.Min(Top, work.Bottom - size.Height - 8 * k)));
            }
            Size = size;
            var shape = new Region(Rectangle.Empty);
            foreach (var r in Canvas.Steps(0, 0, PanelWidth, height)) shape.Union(new Rectangle(r.X * k, r.Y * k, r.Width * k, r.Height * k));
            Region = shape;
            ResumeLayout();
            RefreshTimer();
            if (sites != null) { sites.Select(); sites.Select(0, 0); } else startButton?.Select();
            Invalidate();
        }

        /// Updates the live parts. Cheap when closed.
        public void RefreshTimer()
        {
            if (timeLabel == null) return;
            var timer = app.Timer;
            var now = Clock.Now;
            var color = timer.Phase == Phase.Focus ? Palette.Red : timer.Phase == Phase.ShortBreak ? Palette.Leaf : Palette.Blue;
            phaseLabel.Set(NameOf(timer.Phase), color);
            timeLabel.Set(timer.Text(now));
            bar.Set(1 - timer.Remaining(now) / timer.Total, color);
            tomatoes?.Set(timer.Finished);
            startButton.Set(timer.IsRunning ? "PAUSE" : timer.State == TimerState.Ready ? "START" : "RESUME", timer.IsRunning ? Palette.Red : Palette.Leaf);
        }

        public static string NameOf(Phase phase) => phase == Phase.Focus ? "FOCUS" : phase == Phase.ShortBreak ? "BREAK" : "LONG BREAK";

        private void Add(Control control) => Controls.Add(control);
        private PixelButton Button(string text, int x, int y, int w, Action action, Color? fill = null, int h = 28)
        {
            var button = new PixelButton(k, text, x, y, w, h, fill ?? Palette.Tan, action);
            Add(button);
            return button;
        }

        private void Pair(int y, string left, Action onLeft, string right, Action onRight)
        {
            const int w = (Inner - 8) / 2;
            Button(left, Margins, y, w, onLeft);
            Button(right, Margins + w + 8, y, w, onRight);
        }

        private int Paragraph(string text, int y, Color? color = null)
        {
            var label = new PixelLabel(k, text, Margins, y, Inner, 8, color);
            Add(label);
            return y + label.LogicalHeight;
        }

        private int TimerPage()
        {
            Add(phaseLabel = new PixelLabel(k, " ", Margins, 44, Inner, 16, null, true));
            Add(timeLabel = new PixelLabel(k, " ", Margins, 76, Inner, 40, null, true));
            Add(bar = new PixelBar(k, Margins, 128, Inner, 14));
            var y = 156;
            if (app.Settings.Lengths.LongBreaksOn)
            {
                const int count = PomodoroTimer.SessionsPerLongBreak;
                Add(tomatoes = new TomatoRow(k, count, (PanelWidth - TomatoRow.WidthOf(count)) / 2, y));
                y += 30;
            }
            startButton = Button("START", Margins, y, Inner, app.StartOrPause, Palette.Leaf, 36);
            y += 44;
            Pair(y, "SKIP", app.Skip, "RESET", app.ResetTimer);
            y += 36;
            Pair(y, "SETTINGS", () => Show(Page.Settings), "SITES", () => Show(Page.Sites));
            y += 36;
            var hidden = app.Settings.CatHidden;
            Pair(y, hidden ? "SHOW CAT" : "HIDE CAT", () => { app.Cat.SetHidden(!hidden); Show(Page.Timer); }, "QUIT", app.Quit);
            return y + 28;
        }

        private int SettingsPage()
        {
            const int right = PanelWidth - Margins;
            var y = 42;

            void Row(string name) => Add(new PixelLabel(k, name, Margins, y + 8, name.Length * 8));
            void Stepper(string name, Func<Lengths, int> get, Func<Lengths, int, Lengths> with)
            {
                Row(name);
                var value = new PixelLabel(k, get(app.Settings.Lengths) + " MIN", right - 98, y + 8, 72, 8, null, true);
                Action Change(int by) => () =>
                {
                    app.SetLengths(with(app.Settings.Lengths, get(app.Settings.Lengths) + by));
                    value.Set(get(app.Settings.Lengths) + " MIN");
                };
                Add(new PixelButton(k, "-", right - 124, y, 24, 24, Palette.Tan, Change(-1), true, "Shorter " + name.ToLowerInvariant()));
                Add(value);
                Add(new PixelButton(k, "+", right - 24, y, 24, 24, Palette.Tan, Change(1), true, "Longer " + name.ToLowerInvariant()));
                y += 32;
            }
            void Toggle(string name, bool on, Action<bool> action)
            {
                Row(name);
                Add(new PixelSwitch(k, name, on, right - 44, y, action));
                y += 32;
            }

            Stepper("FOCUS", l => l.Focus, (l, n) => new Lengths(n, l.ShortBreak, l.LongBreak, l.LongBreaksOn));
            Stepper("BREAK", l => l.ShortBreak, (l, n) => new Lengths(l.Focus, n, l.LongBreak, l.LongBreaksOn));
            Stepper("LONG BREAK", l => l.LongBreak, (l, n) => new Lengths(l.Focus, l.ShortBreak, n, l.LongBreaksOn));
            Toggle("LONG AFTER EVERY 4TH", app.Settings.Lengths.LongBreaksOn, on =>
            {
                var l = app.Settings.Lengths;
                app.SetLengths(new Lengths(l.Focus, l.ShortBreak, l.LongBreak, on));
            });
            var watches = app.Settings.WatchesSites == true;
            Toggle("ANGRY CAT", watches, on => Later(() =>
            {
                if (on && !app.Settings.Explained) { Show(Page.Explain); return; }
                app.SetWatching(on);
                Show(Page.Settings);
            }));
            Toggle("BLOCK SITES", watches && app.Settings.BlocksSites, on => Later(() =>
            {
                if (on && !app.Settings.Explained) { wantsBlocking = true; Show(Page.Explain); return; }
                if (on) app.SetWatching(true);
                app.SetBlocking(on);
                Show(Page.Settings);
            }));

            y += 4;
            Row("CAT SIZE");
            y += 24;
            const int third = (Inner - 16) / 3;
            var names = new[] { "SMALL", "MEDIUM", "LARGE" };
            for (var i = 0; i < 3; i++)
            {
                var size = i;
                Button(names[i], Margins + i * (third + 8), y, third, () => { app.Cat.SetSize(size); Show(Page.Settings); }, app.Settings.CatSize == i ? Palette.Leaf : Palette.Tan);
            }
            y += 38;
            Row("CAT LIVES ON");
            y += 24;
            var displays = Native.Displays();
            var current = Math.Max(0, displays.FindIndex(d => d.Id == app.Cat.Display.Id));
            Button(displays[current].Name, Margins, y, Inner, () =>
            {
                if (displays.Count < 2) return;
                app.ChooseDisplay(displays[(current + 1) % displays.Count]);
                Show(Page.Settings);
            }, Palette.Paw);
            y += 40;
            Button("BACK", Margins, y, Inner, () => Show(Page.Timer));
            return y + 28;
        }

        /// Rebuilding the page destroys the switch being clicked, so let its click finish first.
        private void Later(Action action) => BeginInvoke(action);

        private int SitesPage()
        {
            var y = Paragraph("DISTRACTING SITES, ONE PER LINE.", 42) + 10;
            var box = new Panel { Bounds = new Rectangle(Margins * k, y * k, Inner * k, 180 * k), BackColor = Palette.Cream };
            box.Paint += (s, e) => new Canvas(e.Graphics, k).Box(0, 0, Inner, 180, Palette.Paw);
            sites = new TextBox
            {
                Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, WordWrap = false, AcceptsReturn = true,
                Bounds = new Rectangle(8 * k, 8 * k, (Inner - 14) * k, 164 * k), BackColor = Palette.Paw, ForeColor = Palette.Outline,
                Font = new Font("Consolas", 14 * k, FontStyle.Bold, GraphicsUnit.Pixel),
                Text = string.Join(Environment.NewLine, app.Settings.Blocklist.Lines), AccessibleName = "Distracting sites, one per line",
            };
            box.Controls.Add(sites);
            Add(box);
            y += 190;
            Button("DONE", Margins, y, Inner, () => Show(Page.Timer), Palette.Leaf);
            return y + 28;
        }

        private void SaveSites()
        {
            if (sites == null) return;
            var lines = sites.Lines;
            sites = null;
            app.SetSites(lines);
        }

        private int ExplainPage()
        {
            var y = 42;
            y = Paragraph("YOUR CAT CAN GET ANGRY WHEN YOU OPEN A DISTRACTING SITE DURING FOCUS.", y) + 12;
            y = Paragraph("TO DO THAT, HE READS THE ADDRESS BAR OF THE BROWSER YOU'RE USING, AND ONLY WHILE A FOCUS SESSION RUNS.", y) + 12;
            y = Paragraph("IF YOU TURN ON BLOCK SITES, HE ALSO COVERS LISTED SITES UNTIL YOU LEAVE THEM.", y) + 12;
            y = Paragraph("NOTHING IS SAVED OR SENT. SAY NO AND EVERYTHING ELSE STILL WORKS.", y, Palette.DarkRed) + 12;
            Button("CONTINUE", Margins, y, Inner, () => Answer(true), Palette.Leaf);
            y += 36;
            Button("NOT NOW", Margins, y, Inner, () => Answer(false));
            return y + 28;
        }

        private void Answer(bool yes)
        {
            if (yes) app.Settings.Explained = true;
            app.SetWatching(yes);
            if (wantsBlocking) app.SetBlocking(yes);
            wantsBlocking = false;
            Show(Page.Timer);
        }
    }
}
