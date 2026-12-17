using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Web.Pages.OLC;

public static class OlcPlacement
{
    private const int Size = 12, MinWidth = 4;

    // Deltas are relative to the start of the gesture, not the last pointer event.
    public static OlcLayout Adjust(OlcDisplaySettings settings, OlcPanel panel, int dx, int dy, bool resize)
    {
        var original = OlcLayout.Resolve(settings);
        if (!settings.Visible(panel)) return original;
        var start = original[panel];
        var left = resize ? MinWidth - start.W : -start.X;
        var top = resize ? OlcLayout.MinHeight(panel) - start.H : -start.Y;
        var right = Size - start.X - start.W;
        var bottom = Size - start.Y - start.H;
        dx = Math.Clamp(dx, left, right);
        dy = Math.Clamp(dy, top, bottom);
        if (dx == 0 && dy == 0) return original;

        var neighbours = Enum.GetValues<OlcPanel>().Where(p => p != panel && settings.Visible(p)).ToArray();
        if (neighbours.Length > 2) return AdjustGroup(original, panel, neighbours, dx, dy, resize);
        var neededHeight = neighbours.Length == 0 ? 0 : neighbours.Max(OlcLayout.MinHeight);
        OlcBox? Target(int x, int y)
        {
            if ((x == 0 && y == 0) || x < left || x > right || y < top || y > bottom) return null;
            var box = resize ? start with { W = start.W + x, H = start.H + y }
                : start with { X = start.X + x, Y = start.Y + y };
            // Both neighbours can always share a full strip along one edge.
            return box.X >= MinWidth || box.X + box.W <= Size - MinWidth ||
                   box.Y >= neededHeight || box.Y + box.H <= Size - neededHeight ? box : null;
        }

        // If a gesture leaves no usable strip, snap to the nearest feasible cell.
        // Arrow keys may jump a blocked gap but never move in the opposite direction.
        var target = Target(dx, dy);
        for (var n = 1; target is null && n <= Size; n++)
        {
            if (!resize && dx != 0) target = Target(dx + Math.Sign(dx) * n, dy);
            if (!resize && dy != 0) target ??= Target(dx, dy + Math.Sign(dy) * n);
            if (n <= Math.Abs(dx)) target ??= Target(dx - Math.Sign(dx) * n, dy);
            if (n <= Math.Abs(dy)) target ??= Target(dx, dy - Math.Sign(dy) * n);
        }
        if (target is null) return original;
        var moved = original.With(panel, target);
        if (moved.IsValid(settings)) return moved;

        // Any two non-overlapping rectangles have a horizontal or vertical line
        // between them. Try each grid line in both orders, fitting each neighbour
        // independently on its side. No pixel search or cascading push off screen.
        var best = original;
        var least = int.MaxValue;
        void Consider(OlcPanel first, OlcPanel? second, int width, int height)
        {
            var (a, cost) = Fit(original[first], OlcLayout.MinHeight(first), target, 0, 0, width, height);
            if (a is null || cost >= least) return;
            if (second is not { } other)
            {
                best = moved.With(first, a);
                return;
            }
            var (b, extra) = Fit(original[other], OlcLayout.MinHeight(other), target,
                width == Size ? 0 : width, height == Size ? 0 : height, Size, Size);
            if (b is null || cost + extra >= least) return;
            least = cost + extra;
            best = moved.With(first, a).With(other, b);
        }
        if (neighbours.Length == 1) Consider(neighbours[0], null, Size, Size);
        else
        {
            foreach (var first in neighbours)
            {
                var second = neighbours[0] == first ? neighbours[1] : neighbours[0];
                for (var x = MinWidth; x <= Size - MinWidth; x++) Consider(first, second, x, Size);
                for (var y = OlcLayout.MinHeight(first); y <= Size - OlcLayout.MinHeight(second); y++)
                    Consider(first, second, Size, y);
            }
        }
        return best;
    }

    // On a crowded screen only the touched neighbours should move. Try to slide
    // them into a gap or trim their shared edge. A long drag exchanges slots.
    private static OlcLayout AdjustGroup(OlcLayout original, OlcPanel panel, OlcPanel[] neighbours,
        int dx, int dy, bool resize)
    {
        var start = original[panel];
        if (!resize)
        {
            var target = start with { X = start.X + dx, Y = start.Y + dy };
            var bestArea = 0;
            OlcLayout? swap = null;
            foreach (var other in neighbours)
            {
                var slot = original[other];
                if (!target.Overlaps(slot) || slot.H < OlcLayout.MinHeight(panel))
                    continue;
                var area = (Math.Min(target.X + target.W, slot.X + slot.W) - Math.Max(target.X, slot.X))
                    * (Math.Min(target.Y + target.H, slot.Y + slot.H) - Math.Max(target.Y, slot.Y));
                if (area <= bestArea) continue;
                var replacement = start;
                if (start.H < OlcLayout.MinHeight(other))
                {
                    // A reduced message may still have the unused rows of its original slot.
                    if (panel != OlcPanel.Message) continue;
                    var h = OlcLayout.MinHeight(other);
                    replacement = start with { H = h, Y = Math.Min(start.Y, Size - h) };
                    if (replacement.Overlaps(slot) ||
                        neighbours.Any(p => p != other && replacement.Overlaps(original[p]))) continue;
                }
                bestArea = area;
                var destination = panel == OlcPanel.Message && start.W <= slot.W && start.H <= slot.H
                    ? start with { X = slot.X, Y = slot.Y } : slot;
                swap = original.With(panel, destination).With(other, replacement);
            }
            if (bestArea * 2 >= start.W * start.H && swap is not null) return swap;
            return Place(target) ?? swap ?? original;
        }

        // Retreat from oversized requests one cell at a time. Never enlarge a
        // dimension the user reduced. At most 9 x 10 candidate sizes on this grid.
        var growX = Math.Max(0, dx);
        var growY = Math.Max(0, dy);
        for (var retreat = 0; retreat <= growX + growY; retreat++)
        for (var x = Math.Max(0, retreat - growY); x <= Math.Min(growX, retreat); x++)
        {
            var target = start with { W = start.W + dx - x, H = start.H + dy - (retreat - x) };
            if (Place(target) is { } placed) return placed;
        }
        return original;

        OlcLayout? Place(OlcBox target)
        {
            var result = original.With(panel, target);
            foreach (var other in neighbours)
            {
                var old = original[other];
                if (!old.Overlaps(target)) continue;

                // The old layout is disjoint. Push along the separating axis.
                var shifted = old.X >= start.X + start.W ? old with { X = target.X + target.W }
                    : old.X + old.W <= start.X ? old with { X = target.X - old.W }
                    : old.Y >= start.Y + start.H ? old with { Y = target.Y + target.H }
                    : old with { Y = target.Y - old.H };
                if (shifted.X >= 0 && shifted.Y >= 0 && shifted.X + shifted.W <= Size && shifted.Y + shifted.H <= Size
                    && !neighbours.Any(p => p != other && result[p].Overlaps(shifted)))
                {
                    result = result.With(other, shifted);
                    continue;
                }
                var (fit, _) = Fit(old, OlcLayout.MinHeight(other), target, old.X, old.Y, old.X + old.W, old.Y + old.H);
                if (fit is null) return null;
                result = result.With(other, fit);
            }
            return result;
        }
    }

    private static (OlcBox? Box, int Cost) Fit(OlcBox old, int minHeight, OlcBox obstacle,
        int left, int top, int right, int bottom)
    {
        OlcBox? best = null;
        var least = int.MaxValue;
        void TryRegion(int l, int t, int r, int b)
        {
            var w = Math.Min(old.W, r - l);
            var h = Math.Min(old.H, b - t);
            if (w < MinWidth || h < minHeight) return;
            var x = Math.Clamp(old.X, l, r - w);
            var y = Math.Clamp(old.Y, t, b - h);
            // Prefer a small shift to losing usable rows or columns.
            var cost = Math.Abs(x - old.X) + Math.Abs(y - old.Y) + 3 * (old.W - w + old.H - h);
            if (cost >= least) return;
            least = cost;
            best = new(x, y, w, h);
        }
        TryRegion(left, top, Math.Min(right, obstacle.X), bottom);
        TryRegion(Math.Max(left, obstacle.X + obstacle.W), top, right, bottom);
        TryRegion(left, top, right, Math.Min(bottom, obstacle.Y));
        TryRegion(left, Math.Max(top, obstacle.Y + obstacle.H), right, bottom);
        return (best, least);
    }
}
