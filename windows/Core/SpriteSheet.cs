using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace PomoCat.Core
{
    /// The animations the app asks for by name. Everything else about them comes from cat_sheet.json.
    public enum Anim { Idle, Walk, Hover, Climb, Hang, Fall, Land, Angry, Sleep, Celebrate, HoverClimb, HoverHang, FloorToWall, WallToCeiling }

    public sealed class SpriteException : Exception { public SpriteException(string text) : base(text) { } }

    public sealed class Animation
    {
        public int Row, Frames, LoopFrom;
        /// Seconds per frame.
        public double[] Durations;
        public bool Loop;
        /// Movement per frame in 1x sprite pixels, y pointing down as in the sheet.
        public double MoveX, MoveY;
        /// What plays after a one-shot animation, e.g. "climb" or "hang (flipped)".
        public Anim? Next;
        public bool NextFlipped;
    }

    public sealed class SpriteSheet
    {
        private static readonly Dictionary<string, Anim> Names = new Dictionary<string, Anim>
        {
            ["idle"] = Anim.Idle, ["walk"] = Anim.Walk, ["hover"] = Anim.Hover, ["climb"] = Anim.Climb, ["hang"] = Anim.Hang,
            ["fall"] = Anim.Fall, ["land"] = Anim.Land, ["angry"] = Anim.Angry, ["sleep"] = Anim.Sleep, ["celebrate"] = Anim.Celebrate,
            ["hover_climb"] = Anim.HoverClimb, ["hover_hang"] = Anim.HoverHang,
            ["floor_to_wall"] = Anim.FloorToWall, ["wall_to_ceiling"] = Anim.WallToCeiling,
        };

        private readonly Dictionary<Anim, Animation> animations = new Dictionary<Anim, Animation>();
        public int CellWidth { get; }
        public int CellHeight { get; }
        public int Columns { get; }
        public int Rows { get; }

        public Animation this[Anim anim] => animations[anim];

        public SpriteSheet(string json)
        {
            try
            {
                var file = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                var cell = Numbers(file["cell"]);
                if (cell.Length != 2 || cell.Any(n => n <= 0)) throw new SpriteException("cell must be [width, height]");
                CellWidth = (int)cell[0];
                CellHeight = (int)cell[1];
                Columns = Convert.ToInt32(file["columns"]);
                Rows = Convert.ToInt32(file["rows"]);
                var entries = (Dictionary<string, object>)file["animations"];
                foreach (var pair in Names)
                {
                    if (!entries.TryGetValue(pair.Key, out var entry)) throw new SpriteException($"animation '{pair.Key}' is missing");
                    animations[pair.Value] = Parse(pair.Key, (Dictionary<string, object>)entry);
                }
            }
            catch (Exception e) when (!(e is SpriteException)) { throw new SpriteException("cat_sheet.json can't be read: " + e.Message); }
        }

        private Animation Parse(string name, Dictionary<string, object> e)
        {
            var a = new Animation
            {
                Row = Convert.ToInt32(e["row"]), Frames = Convert.ToInt32(e["frames"]), Loop = (bool)e["loop"], LoopFrom = Convert.ToInt32(e["loopFrom"]),
                Durations = Numbers(e["durationsMs"]).Select(ms => ms / 1000).ToArray(),
            };
            var move = Numbers(e["movePerFrame"]);
            if (a.Row < 0 || a.Row >= Rows) throw new SpriteException($"{name}: row is outside the sheet");
            if (a.Frames < 1 || a.Frames > Columns) throw new SpriteException($"{name}: too many frames for the sheet");
            if (a.Durations.Length != a.Frames || a.Durations.Any(d => d <= 0)) throw new SpriteException($"{name}: needs one positive duration per frame");
            if (a.LoopFrom < 0 || a.LoopFrom >= a.Frames) throw new SpriteException($"{name}: loopFrom is out of range");
            if (move.Length != 2) throw new SpriteException($"{name}: movePerFrame must be [x, y]");
            a.MoveX = move[0];
            a.MoveY = move[1];
            if (e.TryGetValue("next", out var next) && next is string text)
            {
                const string suffix = "(flipped)";
                var trimmed = text.Trim();
                a.NextFlipped = trimmed.EndsWith(suffix, StringComparison.Ordinal);
                if (a.NextFlipped) trimmed = trimmed.Substring(0, trimmed.Length - suffix.Length).Trim();
                if (!Names.TryGetValue(trimmed, out var anim)) throw new SpriteException($"unknown next animation '{text}'");
                a.Next = anim;
            }
            return a;
        }

        private static double[] Numbers(object list) => ((IEnumerable)list).Cast<object>().Select(Convert.ToDouble).ToArray();

        public void Validate(int width, int height)
        {
            if (width != CellWidth * Columns || height != CellHeight * Rows)
                throw new SpriteException($"The sheet is {width}x{height}, but the JSON describes {CellWidth * Columns}x{CellHeight * Rows}");
        }
    }

    /// The sheet's pixels, 32-bit ARGB, for drawing and for telling whether the pointer is on the cat.
    public sealed class SheetPixels
    {
        private readonly SpriteSheet sheet;
        public int Width { get; }
        public int[] Argb { get; }

        public SheetPixels(SpriteSheet sheet, int[] argb, int width, int height)
        {
            sheet.Validate(width, height);
            this.sheet = sheet;
            Argb = argb;
            Width = width;
        }

        /// `x` and `y` are in cell pixels from the top left, as seen on screen (so mirrored when `flipped`).
        public int At(Anim anim, int frame, int x, int y, bool flipped)
        {
            if (x < 0 || y < 0 || x >= sheet.CellWidth || y >= sheet.CellHeight) return 0;
            if (flipped) x = sheet.CellWidth - 1 - x;
            return Argb[(sheet[anim].Row * sheet.CellHeight + y) * Width + frame * sheet.CellWidth + x];
        }

        public bool IsVisible(Anim anim, int frame, double x, double y, bool flipped) =>
            (At(anim, frame, (int)Math.Floor(x), (int)Math.Floor(y), flipped) >> 24 & 255) > 0;

        /// Visible in any frame of the looping part. Steadier than a single frame, so hover doesn't flicker.
        public bool IsInOutline(Anim anim, double x, double y, bool flipped)
        {
            var a = sheet[anim];
            for (var frame = a.LoopFrom; frame < a.Frames; frame++)
                if (IsVisible(anim, frame, x, y, flipped)) return true;
            return false;
        }
    }
}
