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
        Sprites(); Wandering(); Hover(); Moods(); Surroundings(); Dragging(); Timer(); Sites(); Placement();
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

    /// The same checks as DraggingTests.swift. He's drawn at 2x in an 800x600 area, so his cell is 128 and a sprite pixel is 2.
    static void Dragging()
    {
        const double right = 800 - 128, top = 600 - 128;
        (double X, double Y) Hand(double x, double y, int scale = 2) => (x + 32 * scale, y + 42 * scale);
        void Take(CatBrain c, double x, double y) { var h = Hand(x, y); c.PickUp(h.X, h.Y); }
        bool At(CatBrain c, double x, double y) => c.X == x && c.Y == y;
        CatBrain Held(double x, double y, int seed = 1)
        {
            var c = Cat(seed);
            c.Run(b => b.Anim == Anim.Idle);
            Take(c, x, y);
            c.Tick(0.061);
            Check(c.IsHeld && At(c, x, y), "settles in the hand");
            return c;
        }
        CatBrain Dropped(double x, double y, int seed = 1) { var c = Held(x, y, seed); c.LetGo(); return c; }
        void Mood(Anim mood, CatBrain c) { if (mood == Anim.Angry) c.SetAngry(true); else if (mood == Anim.Sleep) c.SetSleeping(true); else c.Celebrate(); }
        // Small steps, checking he never jumps or leaves his area.
        List<Anim> Smoothly(CatBrain c, Anim end)
        {
            var seen = new List<Anim> { c.Anim };
            var smooth = true;
            for (var i = 0; i < 20000 && c.Anim != end; i++)
            {
                double x = c.X, y = c.Y;
                c.Tick(0.002);
                smooth &= Math.Abs(c.X - x) <= 8 && Math.Abs(c.Y - y) <= 8 && c.Area.Contains(c.Box());
                if (seen.Last() != c.Anim) seen.Add(c.Anim);
            }
            Check(smooth && c.Anim == end, $"gets to {end} without jumping: {string.Join(" ", seen)}");
            return seen;
        }
        var edges = new[] { (right - 30, 250.0, Anim.FloorToWall), (30.0, 250.0, Anim.FloorToWall), (200.0, top - 30, Anim.WallToCeiling), (450.0, top - 30, Anim.WallToCeiling) };
        var moods = new[] { Anim.Angry, Anim.Sleep, Anim.Celebrate };

        foreach (Anim place in Enum.GetValues(typeof(Anim)))
            for (var seed = 1; seed <= 6; seed++)
            {
                var c = Cat(seed);
                if (place == Anim.Fall) c.Tick(0.1);
                else if (moods.Contains(place)) Mood(place, c);
                else if (place == Anim.Hover || place == Anim.HoverClimb || place == Anim.HoverHang)
                {
                    c.Run(b => b.Anim == (place == Anim.Hover ? Anim.Idle : place == Anim.HoverClimb ? Anim.Climb : Anim.Hang));
                    c.SetPointerOver(true);
                }
                c.Run(b => b.Anim == place);
                double x = c.X, y = c.Y;
                c.PickUp(400, 300);
                Check(c.Anim == Anim.Fall && c.IsHeld && At(c, x, y), $"picked up from {place}");
                c.Tick(0.061);
                var ok = At(c, 400 - 64, 300 + 44 - 128);
                var frames = new HashSet<int>();
                for (var i = 0; i < 100; i++) { c.Tick(0.05); frames.Add(c.Frame); ok &= c.Anim == Anim.Fall && At(c, 336, 216); }
                Check(ok && frames.Count == Real[Anim.Fall].Frames, $"hangs by the neck without falling, from {place}");
            }

        var h1 = Held(300, 200);
        foreach (var (px, py, x, y) in new[] { (-500.0, -500.0, 0.0, 0.0), (5000.0, 5000.0, right, top), (364.0, 284.0, 300.0, 200.0) })
        {
            h1.Carry(px, py);
            Check(At(h1, x, y), "follows the hand, inside his area");
        }
        h1.PickUp(0, 0);
        Check(At(h1, 300, 200), "picking up twice is harmless");
        var loose = Cat();
        loose.Run(b => b.Anim == Anim.Climb);
        var was = loose.Y;
        loose.LetGo();
        loose.Carry(0, 0);
        Check(loose.Anim == Anim.Climb && loose.Y == was, "letting go of nothing is harmless");

        for (var seed = 1; seed <= 10; seed++)
        {
            var c = Dropped(300, 300, seed);
            Check(Same(Smoothly(c, Anim.Walk), Anim.Fall, Anim.Land, Anim.Walk) && At(c, 300, 0), "in the open he falls, lands and walks on");
            c.Run(b => b.Anim == Anim.Fall);
            Check(Same(c.Story(Anim.Idle), Anim.Fall, Anim.Land, Anim.Idle), "only that landing skips the rest");
        }
        Check(Same(Smoothly(Dropped(300, 0), Anim.Walk), Anim.Fall, Anim.Land, Anim.Walk), "put down on the floor");

        foreach (var left in new[] { false, true })
        {
            var wall = left ? 0 : right;
            var c = Dropped(left ? 50 : right - 50, 250);
            Check(c.Anim == Anim.FloorToWall && c.Frame == 3 && c.Flipped == left && c.Y == 250 && c.MovesBetweenFrames, "grabs the wall");
            c.Tick(0.046);
            Check(c.X == wall && c.Y > 249, "reaches it before sliding");
            Check(Same(Smoothly(c, Anim.Climb), Anim.FloorToWall, Anim.Climb) && c.Flipped == left && At(c, wall, 236), "slides, then climbs");
            Check(Same(Smoothly(c, Anim.Hang), Anim.Climb, Anim.WallToCeiling, Anim.Hang), "and carries on over the top");
        }
        foreach (var (x, y, grabs) in new[] { (64, 250, true), (65, 250, false), (0, 41, true), (0, 40, false), (64, 41, true) })
            Check((Dropped(x, y).Anim == Anim.FloorToWall) == grabs && (Dropped(right - x, y).Anim == Anim.FloorToWall) == grabs, $"wall limits {x} {y}");
        foreach (var x in new[] { 200.0, 450.0 })
        {
            var c = Dropped(x, top - 50);
            Check(c.Anim == Anim.WallToCeiling && c.Frame == 4, "grabs the ceiling");
            c.Tick(0.046);
            Check(At(c, x, top), "reaches it");
            Check(Same(Smoothly(c, Anim.Hang), Anim.WallToCeiling, Anim.Hang) && At(c, x, top), "hangs where he was dropped");
            c.Run(b => false, 2);
            Check(x > right / 2 ? c.Flipped && c.X < x : !c.Flipped && c.X > x, "moves toward the farther side");
        }
        Check(Dropped(300, top - 64).Anim == Anim.WallToCeiling && Dropped(300, top - 65).Anim == Anim.Fall, "ceiling limits");
        foreach (var (side, below, anim) in new[] { (20, 40, Anim.FloorToWall), (40, 20, Anim.WallToCeiling), (0, 0, Anim.FloorToWall), (64, 65, Anim.FloorToWall), (65, 64, Anim.WallToCeiling) })
            Check(Dropped(side, top - below).Anim == anim && Dropped(right - side, top - below).Anim == anim, $"in a corner the nearer edge wins {side} {below}");
        var petted = Cat();
        petted.Run(b => b.Anim == Anim.Climb);
        petted.SetPointerOver(true);
        Take(petted, 0, 250);
        petted.Tick(0.1);
        petted.LetGo();
        Check(Same(Smoothly(petted, Anim.Climb), Anim.FloorToWall, Anim.Climb), "grabs after being petted");
        petted.Tick(1);
        Check(petted.Anim == Anim.Climb, "holding him doesn't count as petting");

        foreach (var mood in moods)
        {
            foreach (var (x, y) in new[] { (0.0, 250.0), (300.0, top), (300.0, 250.0), (300.0, 0.0) })
            {
                var c = Held(x, y);
                Mood(mood, c);
                c.Tick(1);
                Check(c.IsHeld && c.Anim == Anim.Fall && At(c, x, y), $"{mood} waits while he's held");
                c.LetGo();
                Check(Same(Smoothly(c, mood), Anim.Fall, Anim.Land, mood) && At(c, x, 0), $"then {mood} on the floor, without grabbing");
            }
            var back = Cat();
            back.Run(b => b.Anim == Anim.Idle);
            Mood(mood, back);
            Take(back, 0, 250);
            back.Tick(0.5);
            back.LetGo();
            Check(Same(Smoothly(back, mood), Anim.Fall, Anim.Land, mood), $"{mood} comes back after a carry");
            foreach (var (x, y, anim) in edges)
                foreach (var delay in new[] { 0, 0.02, 0.1, 0.17 })
                {
                    var c = Dropped(x, y);
                    c.Tick(delay);
                    var height = c.Y;
                    Mood(mood, c);
                    Check(c.Anim == Anim.Fall && c.Y == height && Same(Smoothly(c, mood), Anim.Fall, Anim.Land, mood), $"{mood} during {anim} makes him fall first");
                }
        }
        var calm = Held(0, 250);
        calm.SetAngry(true);
        calm.SetSleeping(true);
        calm.SetAngry(false);
        calm.SetSleeping(false);
        calm.LetGo();
        Check(calm.Anim == Anim.FloorToWall, "a mood that ends while he's held is forgotten");

        var changes = new Action<CatBrain>[]
        {
            c => c.SetArea(new Area(0, 80, 800, 520)), c => c.SetArea(new Area(0, -100, 900, 700)), c => c.DropIn(new Area(0, -50, 1200, 900)),
            c => c.SetScale(1), c => c.SetScale(3),
        };
        foreach (var change in changes)
            foreach (var wait in new[] { 0.02, 0.5 })
            {
                var c = Cat();
                c.Run(b => b.Anim == Anim.Idle);
                c.PickUp(400, 300);
                c.Tick(wait);
                change(c);
                Check(c.IsHeld && c.Anim == Anim.Fall, "a change doesn't drop him");
                c.Tick(0.061);
                var hand = Hand(c.X, c.Y, c.Scale);
                Check(hand.X == 400 && hand.Y == 300, "and he's still under the hand");
            }
        foreach (var (x, y, anim) in edges)
            foreach (var delay in new[] { 0, 0.02, 0.1 })
            {
                foreach (var area in new[] { new Area(0, 80, 800, 520), new Area(0, -100, 800, 700) })
                {
                    var c = Dropped(x, y);
                    c.Tick(delay);
                    double px = c.X, py = c.Y;
                    c.SetArea(area);
                    Check(c.Anim == anim && At(c, px, py), "the taskbar moving doesn't disturb a grab");
                    Smoothly(c, anim == Anim.FloorToWall ? Anim.Climb : Anim.Hang);
                    Check(c.Y == (anim == Anim.FloorToWall ? 236 : top), "and he ends up in the right place");
                }
                foreach (var scale in new[] { 1, 3 })
                {
                    var c = Dropped(x, y);
                    c.Tick(delay);
                    c.SetScale(scale);
                    c.Tick(0.046);
                    Check(c.Anim == anim && (anim == Anim.FloorToWall ? c.X == (c.Flipped ? 0 : 800 - c.Width) : c.Y == 600 - c.Height), "changing size doesn't break a grab");
                    c.Run(b => b.Anim != anim);
                    Check(c.Anim == (anim == Anim.FloorToWall ? Anim.Climb : Anim.Hang), "and he carries on");
                }
            }

        for (var seed = 1; seed <= 8; seed++)
        {
            var random = new Random(seed * 977);
            var c = Cat(seed);
            var fine = true;
            for (var i = 0; i < 4000; i++)
            {
                double x = random.Next(-100, 900), y = random.Next(-100, 700);
                var what = random.Next(24);
                if (what < 3) c.PickUp(x, y);
                else if (what < 6) c.Carry(x, y);
                else if (what < 9) c.LetGo();
                else if (what == 9) c.SetAngry(random.Next(2) == 0);
                else if (what == 10) c.SetSleeping(random.Next(2) == 0);
                else if (what == 11) c.Celebrate();
                else if (what == 12) c.SetPointerOver(random.Next(2) == 0);
                else if (what == 13) c.SetScale(random.Next(1, 4));
                else if (what == 14) c.SetArea(new Area(0, random.Next(80), 800, 500));
                else if (what == 15) c.DropIn(Screen);
                else c.Tick(random.NextDouble() * 0.4);
                fine &= c.Area.Contains(c.Box()) && (!c.IsHeld || c.Anim == Anim.Fall);
                if (moods.Contains(c.Anim) || new[] { Anim.Idle, Anim.Walk, Anim.Land, Anim.Hover }.Contains(c.Anim)) fine &= c.Y == c.Area.Y;
            }
            c.LetGo();
            c.SetAngry(false);
            c.SetSleeping(false);
            Check(fine && c.Run(b => b.Anim == Anim.Hang), $"handling him at random never breaks him ({seed})");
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
