// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.DocsSite;

// A shape keeps an arc as curves of at most 45 degrees. Here the curves become the arc again.
internal static partial class PathWriter
{
    // How far a point of the arc may be from where the curves have it.
    private const double Off = 0.03;

    // A part of an ellipse: its middle, its radii, and the angles in the circle that it was before it was stretched.
    private readonly record struct Arc(double X, double Y, double RadiusX, double RadiusY, double Start, double Swing)
    {
        public (double X, double Y) At(double angle)
        {
            return (X + (RadiusX * Math.Cos(angle)), Y + (RadiusY * Math.Sin(angle)));
        }
    }

    private static List<(char Command, double[] Numbers)> WithArcs(List<(char Command, double[] Numbers)> commands, int decimals)
    {
        var result = new List<(char, double[])>();
        (double X, double Y) at = default, start = default;
        for (int i = 0; i < commands.Count; i++)
        {
            (char command, double[] n) = commands[i];
            if (command == 'C' && ArcOf(at, n) is { } arc)
            {
                int count = 1;
                while (i + count < commands.Count && commands[i + count].Command == 'C' && Math.Abs(arc.Swing) < (2 * Math.PI) - 0.01
                    && ArcOf((commands[i + count - 1].Numbers[4], commands[i + count - 1].Numbers[5]), commands[i + count].Numbers) is { } next && IsSame(arc, next, count))
                {
                    arc = arc with { Swing = arc.Swing + next.Swing };
                    count++;
                }

                (double, double) end = (commands[i + count - 1].Numbers[4], commands[i + count - 1].Numbers[5]);
                if (Written(arc, at, end, count, decimals) is { } arcs)
                {
                    result.AddRange(arcs.Select(static a => ('A', a)));
                    at = end;
                    i += count - 1;
                    continue;
                }
            }

            result.Add((command, n));
            at = command switch { 'Z' => start, 'H' => (n[0], at.Y), 'V' => (at.X, n[0]), _ => (n[^2], n[^1]) };
            start = command == 'M' ? at : start;
        }

        return result;
    }

    private static bool IsSame(Arc arc, Arc next, int count)
    {
        double size = Math.Max(arc.RadiusX, arc.RadiusY);
        return Math.Abs(arc.X - next.X) < 0.01 + (size * 1e-4) && Math.Abs(arc.Y - next.Y) < 0.01 + (size * 1e-4) && Math.Abs(arc.RadiusX - next.RadiusX) < 0.01 + (size * 1e-4)
            && Math.Abs(arc.RadiusY - next.RadiusY) < 0.01 + (size * 1e-4) && Math.Abs((arc.Swing / count) - next.Swing) < 0.01;
    }

    // The arc that a curve is made of. The handles of an arc are its ends turned by a quarter, times a length that depends on the angle.
    private static Arc? ArcOf((double X, double Y) from, double[] n)
    {
        (double x1, double y1, double x2, double y2) = (n[0] - from.X, n[1] - from.Y, n[4] - n[2], n[5] - n[3]);
        (double dx, double dy) = (n[4] - from.X, n[5] - from.Y);
        double size = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (size < 0.01)
        {
            return null;
        }

        double? a = Math.Abs(dy) > size * 1e-3 ? -(x2 - x1) / dy : null;
        double? b = Math.Abs(dx) > size * 1e-3 ? (y2 - y1) / dx : null;
        double wide = a ?? b!.Value, high = b ?? wide;
        if (wide * high <= 0 || Math.Abs(wide) < 1e-6)
        {
            return null;
        }

        double x = from.X - (y1 / high), y = from.Y + (x1 / wide);
        double ratio = Math.Sqrt(wide / high);
        double k = Math.Sqrt(wide * high) * Math.Sign(wide);
        double radius = Hypotenuse(from.X - x, (from.Y - y) * ratio);
        double other = Hypotenuse(n[4] - x, (n[5] - y) * ratio);
        if (radius > 1e4 || Math.Abs(radius - other) > 0.002 + (radius * 1e-5))
        {
            return null;
        }

        double start = Math.Atan2((from.Y - y) * ratio, from.X - x);
        double swing = Math.Atan2((n[5] - y) * ratio, n[4] - x) - start;
        swing -= Math.Round(swing / (2 * Math.PI)) * 2 * Math.PI;
        // Nobody cuts an arc into longer curves than a quarter, and a longer one is not exact.
        return Math.Abs(swing) > 1.6 || Math.Sign(swing) != Math.Sign(k) || Math.Abs((4 / 3.0 * Math.Tan(swing / 4)) - k) * radius > 0.004 + (radius * 1e-5) ? null : new Arc(x, y, radius, radius / ratio, start, swing);
    }

    private static double Hypotenuse(double x, double y)
    {
        return Math.Sqrt((x * x) + (y * y));
    }

    // The arc as one command, or as two when one is not exact or goes all around.
    private static List<double[]>? Written(Arc arc, (double X, double Y) from, (double X, double Y) to, int curves, int decimals)
    {
        List<double[]>? usable = null;
        for (int more = 0; more < 3; more++)
        {
            double wide = Math.Round(arc.RadiusX, decimals + more), high = Math.Round(arc.RadiusY, decimals + more);
            for (int count = Math.Abs(arc.Swing) > 6.2 ? 2 : 1; count <= 2; count++)
            {
                var commands = new List<double[]>();
                (double X, double Y) at = (Math.Round(from.X, decimals), Math.Round(from.Y, decimals));
                bool isExact = true;
                int pieces = 0;
                for (int i = 1; i <= count; i++)
                {
                    (double X, double Y) end = i == count ? to : arc.At(arc.Start + (arc.Swing / count * i));
                    end = (Math.Round(end.X, decimals), Math.Round(end.Y, decimals));
                    bool isLarge = Math.Abs(arc.Swing / count) > Math.PI + 1e-3;
                    (Arc Arc, bool IsAny) back = Read(at, end, wide, high, isLarge, arc.Swing > 0);
                    double middle = arc.Start + (arc.Swing / count * (i - 0.5)), own = back.Arc.Start + (back.Arc.Swing / 2);
                    isExact &= back.IsAny && Hypotenuse(arc.At(middle).X - back.Arc.At(own).X, arc.At(middle).Y - back.Arc.At(own).Y) < Off;
                    pieces += (int)Math.Ceiling((Math.Abs(back.Arc.Swing) / (Math.PI / 4)) - 1e-9);
                    commands.Add([wide, high, 0, isLarge ? 1 : 0, arc.Swing > 0 ? 1 : 0, end.X, end.Y]);
                    at = end;
                }

                if (isExact && pieces == curves)
                {
                    return commands;
                }

                usable ??= isExact ? commands : null;
            }
        }

        return usable;
    }

    // What a reader makes of the command (SVG 2, B.2.4).
    private static (Arc Arc, bool IsAny) Read((double X, double Y) from, (double X, double Y) to, double wide, double high, bool isLarge, bool isPositive)
    {
        double x = (from.X - to.X) / 2, y = (from.Y - to.Y) / 2;
        if (wide == 0 || high == 0 || (x == 0 && y == 0))
        {
            return (default, false);
        }

        double part = Math.Sqrt((x * x / (wide * wide)) + (y * y / (high * high)));
        (wide, high) = part > 1 ? (wide * part, high * part) : (wide, high);
        double rest = Math.Sqrt(Math.Max(0, 1 / Math.Pow(Math.Min(part, 1), 2) - 1)) * (isLarge == isPositive ? -1 : 1);
        double middleX = rest * wide * y / high, middleY = -rest * high * x / wide;
        double start = Math.Atan2((y - middleY) / high, (x - middleX) / wide), end = Math.Atan2((-y - middleY) / high, (-x - middleX) / wide);
        double swing = end - start;
        swing += isPositive && swing < 0 ? 2 * Math.PI : !isPositive && swing > 0 ? -2 * Math.PI : 0;
        return (new Arc(middleX + ((from.X + to.X) / 2), middleY + ((from.Y + to.Y) / 2), wide, high, start, swing), true);
    }
}
