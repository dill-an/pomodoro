using System;
using System.Collections.Generic;
using System.Linq;

namespace PomoCat.Core
{
    /// A rectangle whose Y is its lowest value: the bottom edge where y points up, the top where it points down.
    public struct Area : IEquatable<Area>
    {
        public double X, Y, Width, Height;
        public Area(double x, double y, double width, double height) { X = x; Y = y; Width = width; Height = height; }
        public double MaxX => X + Width;
        public double MaxY => Y + Height;
        public bool Contains(Area o) => o.X >= X && o.Y >= Y && o.MaxX <= MaxX && o.MaxY <= MaxY;
        public bool Intersects(Area o) => o.X < MaxX && X < o.MaxX && o.Y < MaxY && Y < o.MaxY;
        public bool Equals(Area o) => X == o.X && Y == o.Y && Width == o.Width && Height == o.Height;
        public override bool Equals(object o) => o is Area a && Equals(a);
        public override int GetHashCode() => (X, Y, Width, Height).GetHashCode();
        public override string ToString() => $"({X}, {Y}, {Width}x{Height})";
    }

    public static class Geometry
    {
        /// Puts a panel next to an anchor, fully inside `bounds`.
        public static (int X, int Y) Place(double width, double height, Area anchor, Area bounds, double gap)
        {
            var x = anchor.MaxX + gap + width <= bounds.MaxX ? anchor.MaxX + gap : anchor.X - gap - width;
            var y = anchor.Y + anchor.Height / 2 - height / 2;
            return ((int)Math.Max(bounds.X + gap, Math.Min(x, bounds.MaxX - width - gap)),
                    (int)Math.Max(bounds.Y + gap, Math.Min(y, bounds.MaxY - height - gap)));
        }

        /// Screen pixels per sprite pixel for each cat size. Always whole, so he stays sharp, and always three different sizes.
        public static int[] CatScales(double dpiScale)
        {
            int Round(double n) => (int)Math.Floor(n + 0.5);
            var small = Math.Max(1, Round(dpiScale));
            var medium = Math.Max(small + 1, Round(dpiScale * 1.5));
            return new[] { small, medium, Math.Max(medium + 1, Round(dpiScale * 2)) };
        }

        /// The display he was told to live on, or the main one while that is unplugged.
        public static T Home<T>(string chosen, IList<T> displays, Func<T, string> id, Func<T, bool> isMain) where T : class =>
            displays.FirstOrDefault(d => id(d) == chosen) ?? displays.FirstOrDefault(isMain) ?? displays.FirstOrDefault();
    }
}
