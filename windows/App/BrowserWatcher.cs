using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;
using PomoCat.Core;

namespace PomoCat
{
    /// Looks at the address bar of the browser in front while a focus session runs, the way a screen reader would.
    /// Addresses are compared in memory and dropped: never logged, stored, sent, or put in an error.
    internal sealed class BrowserWatcher : IDisposable
    {
        private static readonly HashSet<string> Browsers =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "firefox", "brave", "vivaldi", "opera" };

        private enum Outcome { Fine, Distracted, Unknown }

        private readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 400 };
        private readonly SynchronizationContext ui = SynchronizationContext.Current;
        private readonly int ownProcess = Process.GetCurrentProcess().Id;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private IntPtr window;
        private string title = "";
        private double lastLook = double.MinValue;
        private bool busy, distracted;
        private int knownPid;
        private bool knownIsBrowser;

        // Touched only by the background look, one at a time.
        private IntPtr barWindow;
        private AutomationElement addressBar;

        public Blocklist Sites = new Blocklist(new string[0]);
        /// Whether a listed site is in front, in which window, and where its address bar ends (a screen y).
        public event Action<bool, IntPtr, int> Changed;

        public BrowserWatcher() { poll.Tick += (s, e) => Look(); }

        public bool IsOn
        {
            get => poll.Enabled;
            set
            {
                if (value == poll.Enabled) return;
                poll.Enabled = value;
                if (value) Look();
                else { window = IntPtr.Zero; Report(false, IntPtr.Zero, 0); }
            }
        }

        public void Dispose() => poll.Dispose();

        /// Look again right away, e.g. after the list changed.
        public void Refresh() => lastLook = double.MinValue;

        private void Look()
        {
            var front = Native.GetForegroundWindow();
            Native.GetWindowThreadProcessId(front, out var pid);
            if (pid == ownProcess || busy) return; // while our own panel is open, nothing about the browser changed
            if (!IsBrowser(pid))
            {
                window = IntPtr.Zero;
                Report(false, IntPtr.Zero, 0);
                return;
            }
            var newTitle = Native.Title(front);
            var changed = front != window || newTitle != title;
            if (!changed && clock.Elapsed.TotalSeconds - lastLook < 1.5) return;
            (window, title, lastLook, busy) = (front, newTitle, clock.Elapsed.TotalSeconds, true);
            var sites = Sites;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var (outcome, bottom) = Read(front, sites);
                ui.Post(__ => Finish(outcome, bottom, front, changed), null);
            });
        }

        private void Finish(Outcome outcome, int bottom, IntPtr looked, bool changed)
        {
            busy = false;
            if (!IsOn || looked != window) return;
            // The address can't be read while you type in it or a video fills the screen. If the page is the same, so is the answer.
            if (outcome == Outcome.Unknown && !changed) return;
            Report(outcome == Outcome.Distracted, looked, bottom);
        }

        private void Report(bool now, IntPtr where, int bottom)
        {
            if (now == distracted && !now) return;
            distracted = now;
            Changed?.Invoke(now, where, bottom);
        }

        private bool IsBrowser(int pid)
        {
            if (pid == knownPid) return knownIsBrowser;
            knownPid = pid;
            try { using (var p = Process.GetProcessById(pid)) knownIsBrowser = Browsers.Contains(p.ProcessName); }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { knownIsBrowser = false; }
            return knownIsBrowser;
        }

        // UI Automation (off the main thread)

        private (Outcome, int) Read(IntPtr hwnd, Blocklist sites)
        {
            try
            {
                if (hwnd != barWindow || addressBar == null)
                {
                    addressBar = null;
                    barWindow = hwnd;
                    addressBar = FindAddressBar(AutomationElement.FromHandle(hwnd));
                    if (addressBar == null) return (Outcome.Unknown, 0);
                }
                var info = addressBar.Current;
                if (info.HasKeyboardFocus || info.IsOffscreen) return (Outcome.Unknown, 0);
                var shown = ((ValuePattern)addressBar.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
                return (sites.MatchesShown(shown) ? Outcome.Distracted : Outcome.Fine, (int)info.BoundingRectangle.Bottom);
            }
            catch (Exception) // the window closed or the browser rebuilt its toolbar; look for it afresh next time
            {
                addressBar = null;
                return (Outcome.Unknown, 0);
            }
        }

        /// The first text field outside the page itself, searching level by level.
        private static AutomationElement FindAddressBar(AutomationElement root)
        {
            var walker = TreeWalker.ControlViewWalker;
            var queue = new Queue<AutomationElement>();
            queue.Enqueue(root);
            AutomationElement first = null;
            for (var seen = 0; queue.Count > 0 && seen < 600; )
            {
                for (var child = walker.GetFirstChild(queue.Dequeue()); child != null; child = walker.GetNextSibling(child))
                {
                    seen++;
                    var info = child.Current;
                    if (info.ControlType == ControlType.Document) continue;
                    // Firefox names its address bar, and calls it a combo box or a text field depending on the version.
                    if (info.AutomationId == "urlbar-input" && child.TryGetCurrentPattern(ValuePattern.Pattern, out _)) return child;
                    if (info.ControlType == ControlType.Edit && child.TryGetCurrentPattern(ValuePattern.Pattern, out _))
                    {
                        first = first ?? child;
                        if (info.FrameworkId == "Chrome") return child;
                    }
                    queue.Enqueue(child);
                }
            }
            return first;
        }
    }
}
