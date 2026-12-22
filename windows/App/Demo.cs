#if POMO_DEBUG
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using PomoCat.Core;

namespace PomoCat
{
    /// Test builds only: drives the real app with a real pointer and real browsers, and saves screenshots and a log.
    internal static class Demo
    {
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.POINT p);

        private static string folder;
        private static PomoApp app;
        private static int shots, failures;

        private static void Log(string text) => File.AppendAllText(Path.Combine(folder, "log.txt"), text + Environment.NewLine);
        private static void Check(bool ok, string what) { if (!ok) failures++; Log((ok ? "ok      " : "FAILED  ") + what); }

        private static void Shot(string name, Rectangle? part = null)
        {
            var r = part ?? Screen.PrimaryScreen.Bounds;
            using (var b = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size, CopyPixelOperation.SourceCopy);
                b.Save(Path.Combine(folder, $"{++shots:00}-{name}.png"));
            }
        }

        private static async Task<bool> Until(Func<bool> done, double seconds)
        {
            for (var watch = Stopwatch.StartNew(); watch.Elapsed.TotalSeconds < seconds; await Task.Delay(50)) if (done()) return true;
            return false;
        }

        /// Fast-forwards him until he's doing something.
        private static void Skip(Anim anim) => app.Cat.Tell(c => { for (var i = 0; i < 2000000 && c.Anim != anim; i++) c.Tick(Math.Max(c.TimeToNextFrame, 0.001)); });
        private static Rectangle Around(int by) { var r = app.Cat.CatBounds; r.Inflate(by, by); return Rectangle.Intersect(r, Screen.PrimaryScreen.Bounds); }

        /// What's in front and how its toolbar is laid out, for working out why an address bar wasn't found.
        private static void Explain()
        {
            var front = Native.GetForegroundWindow();
            Native.GetWindowThreadProcessId(front, out var pid);
            Log($"in front: {Process.GetProcessById(pid).ProcessName}, \"{Native.Title(front)}\"");
            var left = 150;
            void Tree(System.Windows.Automation.AutomationElement e, int depth)
            {
                if (left-- <= 0 || depth > 12) return;
                var i = e.Current;
                Log($"tree {new string(' ', depth)}{i.ControlType.ProgrammaticName.Substring(12)} id={i.AutomationId} class={i.ClassName} framework={i.FrameworkId} focus={i.HasKeyboardFocus} offscreen={i.IsOffscreen} value={e.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out _)}");
                var w = System.Windows.Automation.TreeWalker.ControlViewWalker;
                for (var c = w.GetFirstChild(e); c != null; c = w.GetNextSibling(c)) Tree(c, depth + 1);
            }
            Task.Run(() => Tree(System.Windows.Automation.AutomationElement.FromHandle(front), 0)).Wait(20000);
        }

        public static void Run(string output)
        {
            folder = Path.GetFullPath(output);
            Directory.CreateDirectory(folder);
            var settings = new Settings(Path.Combine(folder, "settings"));
            app = new PomoApp(settings);
            Application.ThreadException += (s, e) => { Log("CRASH " + e.Exception); failures++; app.Quit(); };
            var start = new Timer { Interval = 500, Enabled = true };
            start.Tick += async (s, e) =>
            {
                start.Dispose();
                try { await Script(settings); } catch (Exception x) { Log("CRASH " + x); failures++; }
                Log($"{failures} failures");
                app.Quit();
            };
            Application.Run(app);
            Environment.ExitCode = failures == 0 ? 0 : 1;
        }

        private static void Button(bool down) => mouse_event(down ? 2 : 4, 0, 0, 0, IntPtr.Zero);

        /// Presses the real mouse on him and moves it in steps, so his window has to follow it.
        private static async Task Carry(int x, int y)
        {
            var box = app.Cat.CatBounds;
            int fromX = box.X + box.Width / 2, fromY = box.Y + box.Height * 6 / 10;
            SetCursorPos(fromX, fromY);
            await Task.Delay(80);
            Button(true);
            await Task.Delay(40);
            for (var i = 1; i <= 15; i++)
            {
                SetCursorPos(fromX + (x - fromX) * i / 15, fromY + (y - fromY) * i / 15);
                await Task.Delay(15);
            }
            await Task.Delay(250);
        }

        /// What he does after being put down, until he's doing `end`.
        private static async Task<string> Put(Anim end)
        {
            var seen = new System.Collections.Generic.List<Anim>();
            Button(false);
            await Until(() =>
            {
                var now = app.Cat.Brain.Anim;
                if (!app.Cat.Brain.IsHeld && (seen.Count == 0 || seen[seen.Count - 1] != now)) seen.Add(now);
                return now == end;
            }, 5);
            return string.Join(" ", seen);
        }

        private static async Task Dragging()
        {
            var work = app.Cat.Display.Work;
            var brain = app.Cat.Brain;
            void Hanging(string what)
            {
                Native.GetCursorPos(out var m);
                var b = app.Cat.CatBounds;
                Check(brain.IsHeld && brain.Anim == Anim.Fall && m.X == b.X + 32 * brain.Scale && m.Y == b.Y + 22 * brain.Scale && WindowFromPoint(m) == app.Cat.Handle,
                    $"drag: {what}");
            }

            Skip(Anim.Idle);
            await Carry(work.Left + work.Width / 2, work.Top + work.Height / 2);
            Hanging("hangs by the neck under the pointer");
            Shot("held", Around(60));
            await Task.Delay(600);
            Hanging("doesn't fall while held");
            var story = await Put(Anim.Walk);
            Check(story == "Fall Land Walk" && app.Cat.CatBounds.Bottom == work.Bottom, "drag: dropped in the open: " + story);

            foreach (var left in new[] { true, false })
            {
                Skip(Anim.Idle);
                await Carry(left ? work.Left + 70 : work.Right - 70, work.Top + work.Height / 2);
                story = await Put(Anim.Climb);
                Check(story == "FloorToWall Climb" && (left ? app.Cat.CatBounds.Left == work.Left : app.Cat.CatBounds.Right == work.Right), $"drag: grabs the {(left ? "left" : "right")} wall: {story}");
            }
            await Task.Delay(300);
            Shot("grabbed-wall", Around(60));
            Skip(Anim.Climb);
            await Carry(work.Left + work.Width / 3, work.Top + 60);
            Hanging("picked up off the wall");
            story = await Put(Anim.Hang);
            Check(story == "WallToCeiling Hang" && app.Cat.CatBounds.Top == work.Top, "drag: grabs the top: " + story);

            Skip(Anim.Idle);
            app.Cat.Tell(c => c.SetAngry(true));
            await Carry(work.Right - 70, work.Top + work.Height / 2);
            Hanging("picked up while angry");
            story = await Put(Anim.Angry);
            Check(story == "Fall Land Angry", "drag: angry, so he doesn't grab: " + story);
            app.Cat.Tell(c => c.SetAngry(false));

            Skip(Anim.Idle);
            await Carry(work.Left + work.Width / 2, work.Top + work.Height / 2);
            app.Cat.SetHidden(true);
            Check(!brain.IsHeld, "drag: hiding him lets go");
            Button(false);
            app.Cat.SetHidden(false);
            Check(await Until(() => brain.Anim == Anim.Land, 5), "drag: and he drops back in");

            Skip(Anim.Idle);
            var still = app.Cat.CatBounds;
            SetCursorPos(still.X + still.Width / 2, still.Y + still.Height * 6 / 10);
            await Task.Delay(80);
            Button(true);
            SetCursorPos(still.X + still.Width / 2 + 3, still.Y + still.Height * 6 / 10);
            await Task.Delay(80);
            Check(!brain.IsHeld, "drag: a wobbly click isn't a drag");
            Button(false);
            await Task.Delay(700); // so the next press isn't half of a double-click
            Check(!app.Panel.Visible, "drag: a single click does nothing");
        }

        private static async Task Script(Settings settings)
        {
            foreach (var d in Native.Displays()) Log($"display {d.Id} {d.Bounds} work {d.Work} scale {d.Scale}");
            SetCursorPos(5, 5);
            Check(await Until(() => app.Cat.Brain.Anim == Anim.Idle, 10), "arrives and sits");
            Shot("desktop");
            Check(app.Cat.CatBounds.Bottom == app.Cat.Display.Work.Bottom, "sits on the taskbar");

            // Clicks reach him only where he's drawn.
            var wrong = 0;
            var box = app.Cat.CatBounds;
            var pixels = new Sprites().Pixels;
            for (var y = 0; y < 64; y += 3)
                for (var x = 0; x < 64; x += 3)
                {
                    var b = app.Cat.Brain;
                    var hit = WindowFromPoint(new Native.POINT { X = box.X + x * b.Scale + 1, Y = box.Y + y * b.Scale + 1 }) == app.Cat.Handle;
                    if (hit != pixels.IsVisible(b.Anim, b.Frame, x + .5, y + .5, b.Flipped)) wrong++;
                }
            Check(wrong <= 4, $"clicks pass through except on him ({wrong} of 484 spots wrong)");

            var front = Native.GetForegroundWindow();
            foreach (var (place, reaction) in new[] { (Anim.Idle, Anim.Hover), (Anim.Climb, Anim.HoverClimb), (Anim.Hang, Anim.HoverHang) })
            {
                Skip(place);
                await Task.Delay(150);
                Shot(place.ToString().ToLowerInvariant(), Around(80));
                box = app.Cat.CatBounds;
                SetCursorPos(box.X + box.Width / 2 + (place == Anim.Climb ? (app.Cat.Brain.Flipped ? -1 : 1) * box.Width / 8 : 0), box.Y + box.Height * 6 / 10);
                Check(await Until(() => app.Cat.Brain.Anim == reaction, 2), $"{place}: pointer on him starts {reaction}");
                await Task.Delay(700);
                Shot("hover-" + place.ToString().ToLowerInvariant(), Around(80));
                SetCursorPos(400, 300);
                Check(await Until(() => !app.Cat.Brain.IsHovering, 2), $"{place}: pointer away ends it");
            }
            Check(Native.GetForegroundWindow() == front, "never took the keyboard");

            await Dragging();
            Check(Native.GetForegroundWindow() == front, "dragging never took the keyboard");

            Skip(Anim.Idle);
            box = app.Cat.CatBounds;
            SetCursorPos(box.X + box.Width / 2, box.Y + box.Height * 6 / 10);
            await Task.Delay(200);
            for (var i = 0; i < 2; i++) { mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); await Task.Delay(60); }
            Check(await Until(() => app.Panel.Visible, 2), "double-click opens the timer");
            await Task.Delay(400);
            Shot("panel-beside-cat");
            Rectangle PanelArea() => Rectangle.Inflate(app.Panel.Bounds, 12, 12);
            Check(!app.Panel.Bounds.IntersectsWith(app.Cat.CatBounds) && app.Cat.Display.Work.Contains(app.Panel.Bounds), "the panel is beside him, on screen");
            foreach (Page page in Enum.GetValues(typeof(Page)))
            {
                app.Panel.Show(page);
                await Task.Delay(250);
                Shot("page-" + page.ToString().ToLowerInvariant(), PanelArea());
                Check(app.Cat.Display.Work.Contains(app.Panel.Bounds), $"{page} page fits on screen");
            }
            app.Panel.ClosePanel();
            Check(settings.Blocklist.Lines.Length == Blocklist.Suggested.Length, "site list survives a visit");

            // A listed site, in each browser that's installed.
            settings.Explained = true;
            app.SetWatching(true);
            app.SetSites(new[] { "example.com" });
            app.StartOrPause();
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var temp = Path.Combine(Path.GetTempPath(), "pomocat-" + Guid.NewGuid());
            foreach (var (name, exe, args) in new[]
            {
                ("chrome", Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"), $"--no-first-run --no-default-browser-check --user-data-dir=\"{temp}-c\" --window-size=1000,700 --window-position=10,10 "),
                ("msedge", Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"), $"--no-first-run --no-default-browser-check --user-data-dir=\"{temp}-e\" --window-size=1000,700 --window-position=10,10 "),
                ("firefox", Path.Combine(pf, @"Mozilla Firefox\firefox.exe"), $"-no-remote -profile \"{temp}-f\" "),
            })
            {
                if (!File.Exists(exe)) { Log($"skipped {name}: not installed"); continue; }
                Directory.CreateDirectory(temp + "-f");
                // Firefox's welcome screen covers the address bar in a new profile.
                File.WriteAllLines(Path.Combine(temp + "-f", "user.js"), new[]
                {
                    "user_pref(\"termsofuse.bypassNotification\", true);", "user_pref(\"browser.preonboarding.enabled\", false);",
                    "user_pref(\"browser.aboutwelcome.enabled\", false);", "user_pref(\"datareporting.policy.dataSubmissionPolicyBypassNotification\", true);",
                    "user_pref(\"browser.shell.checkDefaultBrowser\", false);",
                });
                app.SetBlocking(false);
                var process = Process.Start(new ProcessStartInfo(exe, args + "https://example.com/") { UseShellExecute = false });
                var watch = Stopwatch.StartNew();
                var angry = await Until(() => app.Cat.Brain.Anim == Anim.Angry, 45);
                Check(angry, $"{name}: angry at a listed site after {watch.Elapsed.TotalSeconds:0.0} s, including the browser's start");
                if (!angry) Explain();
                await Task.Delay(1200);
                Shot(name + "-angry");
                Check(!app.Cover.Visible, $"{name}: not covered while Block Sites is off");
                app.SetBlocking(true);
                Check(await Until(() => app.Cover.Visible, 5), $"{name}: covered once Block Sites is on");
                await Task.Delay(1000);
                Shot(name + "-covered");
                if (angry)
                {
                    SendKeys.SendWait("^t");
                    Check(await Until(() => !app.Cover.Visible && app.Cat.Brain.Anim != Anim.Angry, 6), $"{name}: a new tab calms him and uncovers");
                    Shot(name + "-new-tab");
                    SendKeys.SendWait("^w");
                    Check(await Until(() => app.Cat.Brain.Anim == Anim.Angry, 6), $"{name}: back to the site, angry again");
                }
                try { if (!process.HasExited) process.CloseMainWindow(); } catch (InvalidOperationException) { }
                foreach (var p in Process.GetProcessesByName(name)) try { p.Kill(); } catch (Exception) { }
                Check(await Until(() => app.Cat.Brain.Anim != Anim.Angry && !app.Cover.Visible, 6), $"{name}: closing the browser calms him");
            }

            app.Skip();
            Check(await Until(() => app.Cat.Brain.Anim == Anim.Sleep, 8), "sleeps in the break");
            await Task.Delay(1500);
            Shot("sleep", Around(80));
            app.Skip();
            app.Cat.Tell(c => c.Celebrate());
            await Task.Delay(500);
            Shot("celebrate", Around(80));

            for (var size = 0; size < 3; size++)
            {
                app.Cat.SetSize(size);
                await Task.Delay(300);
                Shot("size-" + size, Around(20));
                Check(app.Cat.CatBounds.Bottom == app.Cat.Display.Work.Bottom || app.Cat.Brain.Anim != Anim.Idle, "keeps his feet down at size " + size);
            }
            app.Cat.SetHidden(true);
            Check(!app.Cat.Visible, "hides");
            app.Cat.SetHidden(false);
            Check(app.Cat.Visible && app.Cat.Brain.IsFalling, "drops back in");

            await Until(() => app.Cat.Brain.Anim == Anim.Walk, 40);
            using (var me = Process.GetCurrentProcess())
            {
                var before = me.TotalProcessorTime;
                await Task.Delay(10000);
                me.Refresh();
                Log($"cpu while wandering: {(me.TotalProcessorTime - before).TotalSeconds / 10 * 100:0.0}% of one core; memory {me.PrivateMemorySize64 >> 20} MB private; {me.HandleCount} handles");
            }
        }
    }
}
#endif
