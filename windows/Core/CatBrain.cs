using System;
using System.Linq;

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

        // How he's picked up and how he catches an edge. Distances are in sprite pixels.
        /// The back of his neck, from the top left of his cell.
        private const int ScruffX = 32, ScruffY = 22;
        private const double HangTime = 0.06, ReachTime = 0.045;
        /// Lower than this, he drops to the floor instead of grabbing the wall.
        private const int LowestGrab = 20;
        private const int Slide = 7;
        /// Where to join the corner animations, past the part that's on the other surface.
        private const int WallFrame = 3, CeilingFrame = 4;

        /// In someone's hand. The offset is how far he still is from hanging under the pointer.
        private sealed class Hold { public double PointerX, PointerY, OffsetX, OffsetY, Time; }

        /// Catching a wall or the ceiling in midair, using the end of a corner animation.
        private sealed class Grab { public double FromX, FromY, Slide, Length, Time; }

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
        private Hold hold;
        private Grab grab;
        /// Just put down, so he gets going instead of sitting.
        private bool restless;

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
        public bool IsHeld => hold != null;
        /// He's moving between frames, so draw him as often as possible.
        public bool MovesBetweenFrames => IsFalling || grab != null;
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

        // Picking him up

        /// Picks him up from wherever he is. The pointer is in the same units as `Area`.
        public void PickUp(double pointerX, double pointerY)
        {
            if (hold != null) return;
            if (Anim == Anim.Celebrate) celebrationOwed = true; // he finishes it once he's put down
            Play(Anim.Fall);
            hoverOwed = false;
            var place = HangingPlace(pointerX, pointerY);
            hold = new Hold { PointerX = pointerX, PointerY = pointerY, OffsetX = X - place.X, OffsetY = Y - place.Y };
        }

        public void Carry(double pointerX, double pointerY)
        {
            if (hold == null) return;
            hold.PointerX = pointerX;
            hold.PointerY = pointerY;
            FollowHand();
        }

        /// Near a wall or the ceiling he grabs it, unless a mood needs him on the floor. Otherwise he falls.
        public void LetGo()
        {
            if (hold == null) return;
            hold = null;
            fallSpeed = 0;
            restless = true;
            X = Math.Round(X);
            if (Mood != null) return;

            double reach = Width / 2.0, left = X - LeftX, right = RightX - X, top = CeilingY - Y, side = Math.Min(left, right);
            var canGrabWall = side <= reach && Y - FloorY > LowestGrab * Scale;
            var canGrabCeiling = top <= reach;
            if (canGrabWall && (!canGrabCeiling || side <= top))
            {
                Flipped = left < right;
                StartGrab(Anim.FloorToWall, WallFrame, Slide * Scale);
            }
            else if (canGrabCeiling)
            {
                // Face so that he ends up moving toward the farther side.
                var headsLeft = left > right;
                Flipped = Sheet[Anim.WallToCeiling].NextFlipped ? !headsLeft : headsLeft;
                StartGrab(Anim.WallToCeiling, CeilingFrame, 0);
            }
        }

        private void StartGrab(Anim next, int first, double slide)
        {
            var durations = Sheet[next].Durations;
            Play(next);
            Frame = Math.Min(first, durations.Length - 1);
            grab = new Grab { FromX = X, FromY = Y, Slide = slide, Length = durations.Skip(Frame).Sum() };
        }

        private (double X, double Y) HangingPlace(double pointerX, double pointerY) =>
            InArea(pointerX - ScruffX * Scale, pointerY + ScruffY * Scale - Height);

        private void FollowHand()
        {
            var place = HangingPlace(hold.PointerX, hold.PointerY);
            var left = 1 - Eased(hold.Time / HangTime);
            (X, Y) = InArea(place.X + hold.OffsetX * left, place.Y + hold.OffsetY * left);
        }

        /// Reaches the edge first, then slides down as his weight catches.
        private void FollowGrab()
        {
            var reached = Eased(grab.Time / ReachTime);
            double x = grab.FromX, y = grab.FromY;
            if (Anim == Anim.FloorToWall)
            {
                x += ((Flipped ? LeftX : RightX) - x) * reached;
                y -= grab.Slide * Eased((grab.Time - ReachTime) / Math.Max(grab.Length - ReachTime, 0.001));
            }
            else y += (CeilingY - y) * reached;
            (X, Y) = InArea(x, y);
        }

        /// Fast at first, then settling. 0 to 1.
        private static double Eased(double t)
        {
            var left = 1 - Clamp(t, 0, 1);
            return 1 - left * left;
        }

        private (double X, double Y) InArea(double x, double y) => (Clamp(x, LeftX, RightX), Clamp(y, FloorY, CeilingY));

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
            var shift = Sheet.CellWidth * (Scale - scale) / 2.0;
            X = Math.Round(X + shift);
            if (grab != null) grab.FromX += shift;
            if (IsFalling) Y += Sheet.CellHeight * (Scale - scale) / 2.0;
            Scale = scale;
            FitIntoArea();
        }

        private void FitIntoArea()
        {
            // In someone's hand or grabbing in midair, he isn't on the surface his animation suggests.
            if (hold != null) { FollowHand(); return; }
            if (grab != null) { FollowGrab(); return; }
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

        /// He arrives on a display from the top, unless he's being carried there.
        public void DropIn(Area area)
        {
            Area = area;
            if (hold != null) { FollowHand(); return; }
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
                if (hold != null) { hold.Time += step; FollowHand(); }
                else if (grab != null) { grab.Time += step; FollowGrab(); }
                else if (IsFalling && Dropped(step)) continue;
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
                    if (grab != null)
                    {
                        grab.Time = double.PositiveInfinity;
                        FollowGrab(); // exactly on the edge
                    }
                    var next = a.Next ?? Anim.Idle;
                    if (a.NextFlipped) Flipped = !Flipped;
                    if (next == Anim.Idle && restless)
                    {
                        Flipped = Chance(0.5);
                        next = Anim.Walk;
                    }
                    Begin(next);
                    restless = false;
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
            grab = null;
        }

        private void StartFall()
        {
            Play(Anim.Fall);
            fallSpeed = 0;
        }

        private bool Chance(double p) => random.NextDouble() < p;
        private double Between((double Low, double High) range) => range.Low + (range.High - range.Low) * random.NextDouble();

        // Moods

        /// Angry beats celebrate beats sleep.
        private Anim? Mood => wantsAngry ? Anim.Angry : celebrationOwed || Anim == Anim.Celebrate ? Anim.Celebrate : wantsSleep ? Anim.Sleep : (Anim?)null;

        /// Moods happen on the floor, so he falls and lands first. While he's held they wait.
        private void Settle()
        {
            if (Anim == Anim.Fall || Anim == Anim.Land) return;
            var nappingUnderHand = IsHovering && paused?.Anim == Anim.Sleep;
            var mood = Mood;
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
                case Anim.FloorToWall when grab != null: // in midair, not on the floor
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
