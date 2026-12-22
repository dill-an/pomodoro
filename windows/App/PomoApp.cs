using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using PomoCat.Core;
using Timer = System.Windows.Forms.Timer;

namespace PomoCat
{
    /// Connects the timer, the cat, the panel, the tray icon and the browser watcher.
    internal sealed class PomoApp : ApplicationContext
    {
        public Settings Settings { get; }
        public PomodoroTimer Timer { get; }
        public CatWindow Cat { get; }
        public TimerPanel Panel { get; }
        public BrowserWatcher Watcher { get; }
        public BlockedCover Cover { get; }
        private readonly NotifyIcon tray;
        private readonly Timer ticker = new Timer();
        private DateTime lastTick;

        public PomoApp(Settings settings)
        {
            Settings = settings;
            Timer = new PomodoroTimer(settings.Lengths, settings.Finished, settings.Day);
            var sprites = new Sprites();
            Cat = new CatWindow(sprites, settings);
            Panel = new TimerPanel(this);
            Cover = new BlockedCover(sprites);
            Watcher = new BrowserWatcher { Sites = settings.Blocklist };
            Watcher.Changed += (on, window, barBottom) =>
            {
                Cat.Tell(c => c.SetAngry(on));
                if (on && Settings.BlocksSites) { Cover.Cover(window, barBottom); Native.Raise(Cat.Handle); } else Cover.Uncover();
            };
            Cat.DoubleClick += (s, e) => OpenBesideCat();

            var hide = new MenuItem("Hide cat", (s, e) => Cat.SetHidden(!Settings.CatHidden));
            var menu = new ContextMenu(new[] { new MenuItem("Open timer", (s, e) => OpenAtTray()) { DefaultItem = true }, hide, new MenuItem("-"), new MenuItem("Quit", (s, e) => Quit()) });
            menu.Popup += (s, e) => hide.Text = Settings.CatHidden ? "Show cat" : "Hide cat";
            tray = new NotifyIcon { Icon = sprites.Face(), ContextMenu = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) OpenAtTray(); };

            ticker.Tick += (s, e) => Tick();
            TimerChanged();
        }

        /// PomoCat was opened again while running: bring the cat back and show the timer.
        public void OpenedAgain()
        {
            Cat.SetHidden(false);
            if (!Panel.Visible) OpenBesideCat();
        }

        public void OpenBesideCat()
        {
            PrepareToOpen();
            Panel.ToggleBeside(Cat.CatBounds, Cat.Display);
        }

        private void OpenAtTray()
        {
            PrepareToOpen();
            Panel.ToggleAt(Cursor.Position);
        }

        private void PrepareToOpen()
        {
            Timer.StartNewDay(Clock.Now);
            TimerChanged();
        }

        public void Quit() => ExitThread();

        protected override void ExitThreadCore()
        {
            Panel.ClosePanel(); // saves the site list if it's open
            Watcher.Dispose();
            tray.Visible = false;
            tray.Dispose();
            Cover.Dispose();
            Cat.Dispose();
            base.ExitThreadCore();
        }

        // Timer

        private void Tick()
        {
            var now = Clock.Now;
            // Ticks come every second, so a long gap means the computer was asleep.
            if (now - lastTick > TimeSpan.FromSeconds(30)) Timer.ComputerSlept(lastTick);
            if (Timer.Update(now) == TimerEvent.FocusFinished) Cat.Tell(c => c.Celebrate());
            TimerChanged();
        }

        private void TimerChanged()
        {
            if (Settings.Finished != Timer.Finished) Settings.Finished = Timer.Finished;
            if (Settings.Day?.Date != Timer.Day?.Date) Settings.Day = Timer.Day;
            var now = lastTick = Clock.Now;
            tray.Text = $"PomoCat: {Timer.Text(now)} {TimerPanel.NameOf(Timer.Phase).ToLowerInvariant()}" + (Timer.State == TimerState.Paused ? " (paused)" : "");
            Panel.RefreshTimer();
            var resting = Timer.IsBreak && Timer.State != TimerState.Ready;
            Cat.Tell(c => c.SetSleeping(resting));
            Watcher.IsOn = Timer.IsFocusRunning && Settings.WatchesSites == true;

            // Wakes when the shown second changes, and not at all unless running.
            ticker.Stop();
            if (!Timer.IsRunning) return;
            var remaining = Timer.Remaining(now);
            ticker.Interval = Math.Max(1, (int)((remaining - (Math.Ceiling(remaining) - 1)) * 1000) + 5);
            ticker.Start();
        }

        // What the panel can do

        public void StartOrPause()
        {
            if (Timer.IsRunning) Timer.Pause(Clock.Now); else Timer.Start(Clock.Now);
            TimerChanged();
            if (Timer.IsFocusRunning && Settings.WatchesSites == null) Panel.BeginInvoke((Action)(() => Panel.Show(Page.Explain)));
        }

        public void Skip() { Timer.Skip(Clock.Now); TimerChanged(); }
        public void ResetTimer() { Timer.Reset(); TimerChanged(); }

        public void SetLengths(Lengths lengths)
        {
            Settings.Lengths = lengths;
            Timer.Lengths = lengths;
            TimerChanged();
        }

        public void SetWatching(bool on)
        {
            Settings.WatchesSites = on;
            if (!on) SetBlocking(false);
            TimerChanged();
        }

        public void SetBlocking(bool on)
        {
            Settings.BlocksSites = on;
            if (!on) Cover.Uncover();
            Watcher.Refresh();
        }

        public void SetSites(string[] lines)
        {
            Settings.Blocklist = new Blocklist(lines);
            Watcher.Sites = Settings.Blocklist;
            Watcher.Refresh();
        }

        public void ChooseDisplay(Display display)
        {
            Settings.Display = display.Id;
            Cat.RefreshDisplay();
        }
    }

    /// Local time that never jumps, so a daylight saving change can't add or remove an hour from a session.
    internal static class Clock
    {
        private static readonly TimeSpan offset = DateTime.Now - DateTime.UtcNow;
        public static DateTime Now => DateTime.UtcNow + offset;
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PomoCat");
#if POMO_DEBUG
            if (args.Length > 0) { Demo.Run(args[0]); return; }
#endif
            using (var opened = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PomoCat-opened-again", out var first))
            {
                if (!first) { opened.Set(); return; }
                PomoApp app;
                try { app = new PomoApp(new Settings(folder)); }
                catch (Exception e)
                {
                    MessageBox.Show(e.Message, "PomoCat can't start", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                ThreadPool.RegisterWaitForSingleObject(opened, (s, timedOut) => app.Cat.BeginInvoke((Action)app.OpenedAgain), null, -1, false);
                Application.Run(app);
            }
        }
    }
}
