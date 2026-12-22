using System;

namespace PomoCat.Core
{
    /// Decides what the cat does and where he is. Knows nothing about windows or clocks:
    /// call `Tick` with the time that passed, then draw `Anim`, `Frame`, `Flipped` at `X`, `Y`.
    /// A port of Sources/PomoCatCore/CatBrain.swift; keep the two in step.
    public sealed class CatBrain
    {
        public sealed class Tuning
        {
            public (double, double) Idle = (5, 20), Walk = (3, 8), Hang = (5, 20);
            /// Chance that a walk is a trip to the wall for a climb.
            public double ClimbTrip = 0.35;
            /// Chance of climbing when an ordinary walk happens to reach a wall.
            public double ClimbAtWall = 0.5;
            /// Chance of turning around after each full walk cycle.
            public double Turn = 0.1;
            /// Sprite pixels per second, per second.
            public double Gravity = 1200;
        }

        public SpriteSheet Sheet { get; }
        /// Screen pixels per sprite pixel.
        public int Scale { get; private set; }
        public Tuning Tune { get; }
        /// Where he may go, with y pointing up.
        public Area Area { get; private set; }

        public Anim Anim { get; private set; } = Anim.Fall;
        public int Frame { get; private set; }
        /// Art faces right and uses the right wall. Flipped means left.
        public bool Flipped { get; private set; }
        /// Bottom-left corner of his cell.
        public double X { get; private set; }
        public double Y { get; private set; }

        private readonly Random random;
        private double elapsed, activityLeft, fallSpeed;
        private bool headingForWall, wantsAngry, wantsSleep, celebrationOwed, pointerOver, hoverOwed;
        private (Anim Anim, int Frame, double Elapsed)? paused;

        public CatBrain(SpriteSheet sheet, int scale, Area area, Tuning tuning = null, Random random = null)
        {
            Sheet = sheet;
            Scale = scale;
            Tune = tuning ?? new Tuning();
            this.random = random ?? new Random();
            DropIn(area);
        }

        public int Width => Sheet.CellWidth * Scale;
        public int Height => Sheet.CellHeight * Scale;
        public bool IsFalling => Anim == Anim.Fall;
        public bool IsHovering => Anim == Anim.Hover || Anim == Anim.HoverClimb || Anim == Anim.HoverHang;
        public double TimeToNextFrame => Math.Max(0, Sheet[Anim].Durations[Frame] - elapsed);

        private double FloorY => Area.Y;
        private double CeilingY => Math.Max(Area.Y, Area.MaxY - Height);
        private double LeftX => Area.X;
        private double RightX => Math.Max(Area.X, Area.MaxX - Width);
        private static double Clamp(double n, double low, double high) => Math.Min(Math.Max(n, low), high);

        // Requests

        public void SetAngry(bool on)
        {
            if (on == wantsAngry) return;
            wantsAngry = on;
            Settle();
        }

        public void SetSleeping(bool on)
        {
            if (on == wantsSleep) return;
            wantsSleep = on;
            Settle();
        }

        public void Celebrate()
        {
            celebrationOwed = true;
            Settle();
        }

        public void SetPointerOver(bool over)
        {
            if (over == pointerOver) return;
            pointerOver = over;
            hoverOwed = over;
            if (over) StartHoverIfPossible(); else if (IsHovering) EndHover();
        }

        // Surroundings

        /// The same display changed shape, e.g. the taskbar moved.
        public void SetArea(Area area)
        {
            if (area.Equals(Area)) return;
            Area = area;
            FitIntoArea();
        }

        /// Grows or shrinks around his middle, staying on whatever he's holding on to.
        public void SetScale(int scale)
        {
            if (scale == Scale) return;
            X = Math.Round(X + Sheet.CellWidth * (Scale - scale) / 2.0);
            if (IsFalling) Y += Sheet.CellHeight * (Scale - scale) / 2.0;
            Scale = scale;
            FitIntoArea();
        }

        private void FitIntoArea()
        {
            X = Clamp(X, LeftX, RightX);
            switch (Anim)
            {
                case Anim.Climb: case Anim.HoverClimb: case Anim.WallToCeiling: case Anim.FloorToWall:
                    X = Flipped ? LeftX : RightX;
                    Y = Anim == Anim.FloorToWall ? FloorY : Anim == Anim.WallToCeiling ? CeilingY : Clamp(Y, FloorY, CeilingY);
                    break;
                case Anim.Hang: case Anim.HoverHang:
                    Y = CeilingY;
                    break;
                case Anim.Fall:
                    Y = Clamp(Y, FloorY, CeilingY);
                    break;
                default:
                    if (Y > FloorY) StartFall(); else Y = FloorY;
                    break;
            }
        }

        /// He arrives on a display from the top.
        public void DropIn(Area area)
        {
            Area = area;
            X = Math.Round(LeftX + (RightX - LeftX) * Between((0.2, 0.8)));
            Y = CeilingY;
            Flipped = Chance(0.5);
            StartFall();
        }

        // Time

        public void Tick(double dt)
        {
            // After a long gap (computer asleep, cat hidden) he carries on from where he was.
            var left = Clamp(dt, 0, 1);
            while (left > 0)
            {
                var step = Math.Min(left, TimeToNextFrame);
                elapsed += step;
                left -= step;
                if (!IsHovering) activityLeft -= step;
                if (IsFalling && Dropped(step)) continue;
                if (TimeToNextFrame <= 1e-6) NextFrame();
            }
        }

        private bool Dropped(double step)
        {
            fallSpeed += Tune.Gravity * Scale * step;
            Y -= fallSpeed * step;
            if (Y > FloorY) return false;
            Y = FloorY;
            Play(Anim.Land);
            return true;
        }

        private void NextFrame()
        {
            var a = Sheet[Anim];
            elapsed = 0;
            X += a.MoveX * Scale * (Flipped ? -1 : 1);
            Y -= a.MoveY * Scale;
            Frame++;
            var finished = Frame == a.Frames;
            if (finished)
            {
                if (a.Loop) Frame = a.LoopFrom;
                else
                {
                    if (a.NextFlipped) Flipped = !Flipped;
                    Begin(a.Next ?? Anim.Idle);
                }
            }
            ReachEdges();
            if (finished) Settle();
            Roam(finished);
            if (hoverOwed) StartHoverIfPossible();
        }

        // Moving around

        private void ReachEdges()
        {
            var hitSide = Flipped ? X <= LeftX : X >= RightX;
            if (Anim == Anim.Walk && hitSide)
            {
                X = Flipped ? LeftX : RightX;
                if (headingForWall || Chance(Tune.ClimbAtWall)) Play(Anim.FloorToWall); else Flipped = !Flipped;
            }
            else if (Anim == Anim.Climb && Y >= CeilingY)
            {
                Y = CeilingY;
                Play(Anim.WallToCeiling);
            }
            else if (Anim == Anim.Hang && hitSide)
            {
                X = Flipped ? LeftX : RightX;
                StartFall();
            }
        }

        private void Roam(bool cycleEnded)
        {
            if (Anim == Anim.Idle && activityLeft <= 0)
            {
                Flipped = Chance(0.5);
                Begin(Anim.Walk);
            }
            else if (Anim == Anim.Walk && !headingForWall)
            {
                if (activityLeft <= 0) Begin(Anim.Idle);
                else if (cycleEnded && Chance(Tune.Turn)) Flipped = !Flipped;
            }
            else if (Anim == Anim.Hang && activityLeft <= 0) StartFall();
        }

        /// Starts an activity with a fresh random length.
        private void Begin(Anim next)
        {
            Play(next);
            if (next == Anim.Idle) activityLeft = Between(Tune.Idle);
            else if (next == Anim.Hang) activityLeft = Between(Tune.Hang);
            else if (next == Anim.Walk)
            {
                activityLeft = Between(Tune.Walk);
                headingForWall = Chance(Tune.ClimbTrip);
            }
        }

        private void Play(Anim next)
        {
            Anim = next;
            Frame = 0;
            elapsed = 0;
            paused = null;
        }

        private void StartFall()
        {
            Play(Anim.Fall);
            fallSpeed = 0;
        }

        private bool Chance(double p) => random.NextDouble() < p;
        private double Between((double Low, double High) range) => range.Low + (range.High - range.Low) * random.NextDouble();

        // Moods

        /// Angry beats celebrate beats sleep. All three happen on the floor, so he falls and lands first.
        private void Settle()
        {
            if (Anim == Anim.Fall || Anim == Anim.Land) return;
            var nappingUnderHand = IsHovering && paused?.Anim == Anim.Sleep;
            var mood = wantsAngry ? Anim.Angry : celebrationOwed || Anim == Anim.Celebrate ? Anim.Celebrate : wantsSleep ? Anim.Sleep : (Anim?)null;
            if (mood == null)
            {
                if (Anim == Anim.Angry || Anim == Anim.Sleep || nappingUnderHand) Begin(Anim.Idle);
                return;
            }
            if (Anim == mood && !(mood == Anim.Celebrate && celebrationOwed)) return;
            // Being petted in his sleep doesn't count as leaving it.
            if (mood == Anim.Sleep && nappingUnderHand) return;
            switch (Anim)
            {
                case Anim.Climb: case Anim.HoverClimb: case Anim.WallToCeiling: case Anim.Hang: case Anim.HoverHang:
                    StartFall();
                    break;
                default:
                    if (mood == Anim.Celebrate) celebrationOwed = false;
                    hoverOwed = false;
                    Play(mood.Value);
                    break;
            }
        }

        // Hover

        private void StartHoverIfPossible()
        {
            Anim reaction;
            switch (Anim)
            {
                case Anim.Idle: case Anim.Walk: case Anim.Sleep: reaction = Anim.Hover; break;
                case Anim.Climb: reaction = Anim.HoverClimb; break;
                case Anim.Hang: reaction = Anim.HoverHang; break;
                default: return;
            }
            hoverOwed = false;
            var was = (Anim, Frame, elapsed);
            Play(reaction);
            paused = was;
        }

        private void EndHover()
        {
            if (paused == null) { Begin(Anim.Idle); return; }
            var was = paused.Value;
            Play(was.Anim);
            if (was.Anim == Anim.Sleep) Frame = Sheet[Anim.Sleep].LoopFrom; // straight back to sleep, without nodding off again
            else
            {
                Frame = was.Frame;
                elapsed = was.Elapsed;
            }
        }
    }
}
