using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using PomoCat.Core;

/// The same checks as Tests/PomoCatCoreTests, as a plain program so they need no packages. Exit code 0 means all passed.
static class Tests
{
    static readonly string Folder = Find("cat_sprites");
    static readonly string Json = File.ReadAllText(Path.Combine(Folder, "cat_sheet.json"));
    static readonly SpriteSheet Real = new SpriteSheet(Json);
    static readonly Area Screen = new Area(0, 0, 800, 600);
    static readonly DateTime Noon = new DateTime(2027, 1, 15, 12, 0, 0);
    static int failures, checks;

    static string Find(string name)
    {
        for (var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, name))) return Path.Combine(d.FullName, name);
        throw new DirectoryNotFoundException(name);
    }

    static void Check(bool ok, string what) { checks++; if (!ok) { failures++; Console.WriteLine("FAILED: " + what); } }
    static void Throws(Action action, string what) { try { action(); Check(false, what); } catch (SpriteException) { checks++; } }

    static CatBrain Cat(int seed = 1, Area? area = null, bool climbs = true, SpriteSheet sheet = null) =>
        new CatBrain(sheet ?? Real, 2, area ?? Screen, new CatBrain.Tuning { ClimbTrip = climbs ? 1 : 0, ClimbAtWall = climbs ? 1 : 0 }, new Random(seed));

    static bool Run(this CatBrain cat, Func<CatBrain, bool> done, double limit = 300)
    {
        for (var time = 0.0; !done(cat);)
        {
            if (time >= limit) return false;
            var step = Math.Max(cat.TimeToNextFrame, 0.001);
            cat.Tick(step);
            time += step;
        }
        return true;
    }

    static List<Anim> Story(this CatBrain cat, Anim end)
    {
        var seen = new List<Anim> { cat.Anim };
        cat.Run(c => { if (seen.Last() != c.Anim) seen.Add(c.Anim); return c.Anim == end; });
        return seen;
    }

    static Area Box(this CatBrain c) => new Area(c.X, c.Y, c.Width, c.Height);
    static bool Same<T>(IEnumerable<T> a, params T[] b) => a.SequenceEqual(b);

    static int Main()
    {
        Sprites(); Wandering(); Hover(); Moods(); Surroundings(); Timer(); Sites(); Placement();
        Console.WriteLine(failures == 0 ? $"All {checks} checks passed." : $"{failures} of {checks} checks failed.");
        return failures == 0 ? 0 : 1;
    }

    static void Sprites()
    {
        using (var image = new Bitmap(Path.Combine(Folder, "cat_sheet.png")))
        {
            var argb = new int[image.Width * image.Height];
            for (var y = 0; y < image.Height; y++) for (var x = 0; x < image.Width; x++) argb[y * image.Width + x] = image.GetPixel(x, y).ToArgb();
            var pixels = new SheetPixels(Real, argb, image.Width, image.Height);
            Throws(() => Real.Validate(image.Width - 1, image.Height), "wrong image size is refused");
            foreach (Anim anim in Enum.GetValues(typeof(Anim)))
                for (var f = 0; f < Real.Columns; f++)
                {
                    var any = false;
                    for (var y = 0; y < 64 && !any; y++) for (var x = 0; x < 64 && !any; x++) any = pixels.IsVisible(anim, f, x, y, false);
                    Check(any == f < Real[anim].Frames, $"{anim} frame {f} has pixels only if it exists");
                }
            var mirrored = true;
            for (var y = 0; y < 64; y++) for (var x = 0; x < 64; x++)
                mirrored &= pixels.IsVisible(Anim.Climb, 0, x + .5, y + .5, false) == pixels.IsVisible(Anim.Climb, 0, 63.5 - x, y + .5, true);
            Check(mirrored, "mask is mirrored when flipped");
            Check(!pixels.IsVisible(Anim.Idle, 0, -0.5, 40, false) && !pixels.IsVisible(Anim.Idle, 0, 5, 64, false), "outside his cell is not him");
        }
        Check(Real[Anim.WallToCeiling].Next == Anim.Hang && Real[Anim.WallToCeiling].NextFlipped, "next: hang (flipped)");
        Throws(() => new SpriteSheet(Json.Replace("\"next\": \"climb\"", "\"next\": \"moonwalk\"")), "unknown next");
        Throws(() => new SpriteSheet(Json.Replace("\"loopFrom\": 12", "\"loopFrom\": 99")), "bad loopFrom");
        Throws(() => new SpriteSheet(Json.Replace("\"rows\": 14", "\"rows\": 3")), "row outside the sheet");
        Throws(() => new SpriteSheet("{}"), "empty JSON");
    }

    static void Wandering()
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var cat = Cat(seed);
            Check(Same(cat.Story(Anim.Idle), Anim.Fall, Anim.Land, Anim.Idle) && cat.Y == 0, "arrives by falling and landing");
            cat.Run(c => c.Anim == Anim.FloorToWall);
            var left = cat.Flipped;
            var wall = left ? 0.0 : 800 - 128;
            Check(cat.X == wall && cat.Y == 0, "climbs from the corner");
            cat.Run(c => c.Anim == Anim.WallToCeiling);
            Check(cat.Flipped == left && cat.X == wall && cat.Y == 600 - 128, "reaches the ceiling");
            cat.Run(c => c.Anim == Anim.Hang);
            Check(cat.Flipped != left && cat.X == wall, "hangs facing away from the wall");
            cat.Run(c => c.Anim != Anim.Hang);
            Check(cat.Anim == Anim.Fall && (left ? cat.X > wall : cat.X < wall), "moves away, then lets go");
            Check(Same(cat.Story(Anim.Idle), Anim.Fall, Anim.Land, Anim.Idle), "lands after hanging");
        }
        for (var seed = 1; seed <= 10; seed++)
        {
            var area = new Area(-1200, 340, 700, 410);
            var cat = new CatBrain(Real, 2, area, null, new Random(seed));
            var inside = true;
            for (var time = 0.0; time < 1800;)
            {
                var step = cat.IsFalling ? 1.0 / 60 : cat.TimeToNextFrame;
                cat.Tick(step);
                time += Math.Max(step, 0.001);
                inside &= area.Contains(cat.Box());
                if (new[] { Anim.Idle, Anim.Walk, Anim.Hover, Anim.Land, Anim.FloorToWall }.Contains(cat.Anim)) inside &= cat.Y == area.Y;
                if (cat.Anim == Anim.Hang || cat.Anim == Anim.WallToCeiling) inside &= cat.Y == area.MaxY - 128;
            }
            Check(inside, "never leaves his area");
        }
        var ground = Cat(climbs: false);
        var ways = new HashSet<bool>();
        Check(!ground.Run(c => { if (c.Anim == Anim.Walk) ways.Add(c.Flipped); return c.Anim == Anim.FloorToWall; }, 3600) && ways.Count == 2, "turns around when not climbing");
        var walker = Cat(area: new Area(0, 0, 5000, 600));
        walker.Run(c => c.Anim == Anim.Walk);
        var from = walker.X;
        walker.Tick(walker.TimeToNextFrame);
        Check(Math.Abs(walker.X - from) == Real[Anim.Walk].MoveX * 2, "steps are movePerFrame times scale");
        from = walker.X;
        walker.Tick(36000);
        Check(Math.Abs(walker.X - from) <= 40, "a long gap doesn't teleport him");
    }

    static void Hover()
    {
        foreach (var (doing, reaction) in new[] { (Anim.Idle, Anim.Hover), (Anim.Walk, Anim.Hover), (Anim.Climb, Anim.HoverClimb), (Anim.Hang, Anim.HoverHang) })
        {
            var cat = Cat();
            cat.Run(c => c.Anim == doing && c.Frame == 3);
            var before = cat.Box();
            var flipped = cat.Flipped;
            cat.SetPointerOver(true);
            var frames = new List<int>();
            for (var i = 0; i < 80; i++) { frames.Add(cat.Frame); cat.Tick(cat.TimeToNextFrame); }
            var a = Real[reaction];
            Check(cat.Anim == reaction && frames.Take(a.Frames).SequenceEqual(Enumerable.Range(0, a.Frames)) && frames.Skip(a.Frames).All(f => f >= a.LoopFrom),
                $"{reaction}: hearts play once, then it loops");
            cat.SetPointerOver(false);
            Check(cat.Anim == doing && cat.Frame == 3 && cat.Box().Equals(before) && cat.Flipped == flipped, $"{doing} resumes after hover");
        }
        var corner = Cat();
        corner.Run(c => c.Anim == Anim.FloorToWall);
        corner.SetPointerOver(true);
        Check(corner.Anim == Anim.FloorToWall && corner.Run(c => c.IsHovering, 5) && corner.Anim == Anim.HoverClimb, "hover waits for the corner");
        var nap = Cat();
        nap.Run(c => c.Anim == Anim.Idle);
        nap.SetSleeping(true);
        nap.Run(c => c.Anim == Anim.Sleep && c.Frame > Real[Anim.Sleep].LoopFrom);
        nap.SetPointerOver(true);
        nap.Run(c => false, 5);
        Check(nap.Anim == Anim.Hover, "petting a sleeping cat");
        nap.SetPointerOver(false);
        Check(nap.Anim == Anim.Sleep && nap.Frame == Real[Anim.Sleep].LoopFrom, "straight back to sleep");
        nap.SetPointerOver(true);
        nap.SetSleeping(false);
        Check(nap.Anim == Anim.Idle, "wakes when the break ends");
    }

    static void Moods()
    {
        foreach (var place in new[] { Anim.Idle, Anim.Walk, Anim.FloorToWall, Anim.Climb, Anim.WallToCeiling, Anim.Hang })
            foreach (var mood in new[] { Anim.Angry, Anim.Sleep, Anim.Celebrate })
                foreach (var hovered in new[] { false, true })
                {
                    var cat = Cat();
                    cat.Run(c => c.Anim == place);
                    if (hovered) cat.SetPointerOver(true);
                    if (mood == Anim.Angry) cat.SetAngry(true); else if (mood == Anim.Sleep) cat.SetSleeping(true); else cat.Celebrate();
                    var high = place == Anim.Climb || place == Anim.WallToCeiling || place == Anim.Hang;
                    var story = cat.Story(mood);
                    Check((high ? Same(story, Anim.Fall, Anim.Land, mood) : Same(story, mood)) && cat.Y == 0, $"{mood} from {place} happens on the floor");
                }
        var a = Cat();
        a.Run(c => c.Anim == Anim.Idle);
        a.SetSleeping(true);
        a.SetAngry(true);
        a.SetPointerOver(true);
        Check(!a.Run(c => c.Anim != Anim.Angry, 60) && a.Frame >= Real[Anim.Angry].LoopFrom, "angry until the site is left");
        a.SetAngry(false);
        Check(a.Anim == Anim.Sleep, "angry beats sleep");
        var b = Cat();
        b.Run(c => c.Anim == Anim.Climb);
        b.Celebrate();
        b.SetSleeping(true);
        Check(Same(b.Story(Anim.Sleep), Anim.Fall, Anim.Land, Anim.Celebrate, Anim.Sleep), "celebrates, then sleeps");
    }

    static void Surroundings()
    {
        var cat = Cat();
        cat.Run(c => c.Anim == Anim.Idle);
        cat.SetArea(new Area(0, 80, 800, 520));
        Check(cat.Y == 80 && cat.Anim == Anim.Idle, "a taskbar appears under him");
        cat.SetArea(Screen);
        Check(Same(cat.Story(Anim.Idle), Anim.Fall, Anim.Land, Anim.Idle) && cat.Y == 0, "a taskbar goes away");
        foreach (var place in new[] { Anim.Idle, Anim.Walk, Anim.FloorToWall, Anim.Climb, Anim.WallToCeiling, Anim.Hang, Anim.Fall })
            for (var seed = 1; seed <= 6; seed++)
            {
                var c = Cat(seed);
                c.Run(x => x.Anim == place);
                foreach (var scale in new[] { 1, 3, 2, 4, 1 })
                {
                    c.SetScale(scale);
                    var ok = c.Anim == place && c.Width == 64 * scale && Screen.Contains(c.Box());
                    if (place == Anim.FloorToWall || place == Anim.Climb || place == Anim.WallToCeiling) ok &= c.X == (c.Flipped ? 0 : 800 - c.Width);
                    if (place == Anim.Hang) ok &= c.Y == 600 - c.Height;
                    Check(ok, $"changing size keeps his grip: {place} at {scale}x");
                }
            }
    }

    static void Timer()
    {
        DateTime At(double s) => Noon.AddSeconds(s);
        var t = new PomodoroTimer();
        Check(t.Text(Noon) == "25:00" && !t.IsRunning, "starts at 25:00");
        t.Start(Noon);
        Check(t.Text(At(0.4)) == "25:00" && t.Text(At(61)) == "23:59", "counts down");
        Check(t.Update(At(1499)) == TimerEvent.None && t.Update(At(1500)) == TimerEvent.FocusFinished, "focus ends on time");
        Check(t.Phase == Phase.ShortBreak && t.IsRunning && t.Text(At(1500)) == "05:00", "break starts by itself");
        Check(t.Update(At(1800)) == TimerEvent.BreakFinished && t.Phase == Phase.Focus && t.State == TimerState.Ready, "then it waits");

        t = new PomodoroTimer();
        t.Start(Noon);
        t.Pause(At(100));
        Check(t.Update(At(9999)) == TimerEvent.None && t.Remaining(At(9999)) == 1400, "pause keeps the time");
        t.Start(At(10000));
        Check(t.Update(At(11399)) == TimerEvent.None && t.Update(At(11400)) == TimerEvent.FocusFinished, "resume");

        t = new PomodoroTimer();
        t.Start(Noon);
        t.Skip(At(10));
        Check(t.Phase == Phase.ShortBreak && t.IsRunning && t.Finished == 0, "a skipped session doesn't count");
        t.Reset();
        Check(t.Phase == Phase.ShortBreak && t.Text(Noon) == "05:00", "reset stays in the phase");

        t = new PomodoroTimer();
        var now = Noon;
        var breaks = "";
        for (var i = 0; i < 8; i++)
        {
            t.Start(now); now = now.AddMinutes(25);
            t.Update(now);
            breaks += t.Phase == Phase.LongBreak ? "L" : "s";
            now = now.AddMinutes(15);
            t.Update(now);
        }
        Check(breaks == "sssLsssL" && t.Finished == 0, "every 4th break is long: " + breaks);

        t = new PomodoroTimer(null, 3, Noon);
        t.Start(Noon.AddDays(1));
        Check(t.Finished == 0, "the count starts fresh each day");
        t = new PomodoroTimer(null, 3, Noon);
        t.Start(At(60));
        Check(t.Finished == 3, "and carries on the same day");

        t = new PomodoroTimer();
        t.Lengths = new Lengths(50);
        Check(t.Text(Noon) == "50:00", "a new length applies before starting");
        t.Start(Noon);
        t.Lengths = new Lengths(10);
        Check(t.Remaining(Noon) == 3000, "but not while running");
        Check(new Lengths(0, 999).Focus == 1 && new Lengths(0, 999).ShortBreak == 180, "lengths are limited");

        t = new PomodoroTimer();
        t.Start(Noon);
        t.ComputerSlept(At(60));
        Check(t.State == TimerState.Paused && t.Remaining(At(9999)) == 1440, "sleep pauses focus");
        t.Skip(At(60));
        t.ComputerSlept(At(70));
        Check(t.IsRunning && t.Update(At(7200)) == TimerEvent.BreakFinished, "but not breaks");
    }

    static void Sites()
    {
        var list = new Blocklist(new[] { "https://www.YouTube.com/", "reddit.com/r/all", "", "not a site", "hello", "youtube.com" });
        Check(Same(list.Lines, "youtube.com", "reddit.com/r/all"), "tidies lines: " + string.Join(",", list.Lines));
        foreach (var url in new[] { "https://youtube.com", "http://www.youtube.com/watch?v=1", "https://m.youtube.com/x", "https://YOUTUBE.com:443/a",
                                    "https://youtube.com./", "https://old.reddit.com/r/all/top", "https://reddit.com/r/all?x=1" })
            Check(list.Matches(url), "matches " + url);
        foreach (var url in new[] { "https://notyoutube.com", "https://youtube.com.evil.org", "https://example.com/?u=youtube.com", "https://reddit.com/r/allies",
                                    "https://reddit.com/", "file:///youtube.com", "chrome://newtab", "about:blank", "", "https://" })
            Check(!list.Matches(url) && !list.MatchesShown(url), "ignores " + url);
        foreach (var shown in new[] { "youtube.com/watch?v=1", "m.youtube.com", "https://www.youtube.com/" }) Check(list.MatchesShown(shown), "address bar: " + shown);
        foreach (var shown in new[] { "youtube cat videos", "youtube", "C:/youtube.com/a.html", "edge://settings" }) Check(!list.MatchesShown(shown), "address bar ignores: " + shown);
    }

    static void Placement()
    {
        var bounds = new Area(0, 0, 1512, 982);
        for (var x = 0.0; x <= 1384; x += 173)
            for (var y = 0.0; y <= 821; y += 91)
            {
                var anchor = new Area(x, y, 128, 128);
                var (px, py) = Geometry.Place(300, 400, anchor, bounds, 8);
                var placed = new Area(px, py, 300, 400);
                Check(bounds.Contains(placed) && !placed.Intersects(anchor), "panel stays on screen, beside him");
            }
        Check(Same(Geometry.CatScales(1), 1, 2, 3) && Same(Geometry.CatScales(1.5), 2, 3, 4) && Same(Geometry.CatScales(2), 2, 3, 4) && Same(Geometry.CatScales(1.25), 1, 2, 3),
            "three whole-pixel sizes at every display scaling");
        var displays = new[] { "a", "b" };
        Check(Geometry.Home("b", displays, d => d, d => d == "a") == "b" && Geometry.Home("gone", displays, d => d, d => d == "a") == "a", "home display");
    }
}
