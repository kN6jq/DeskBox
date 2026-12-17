using System.Windows;

namespace DeskBox.Services;


public static class GridSnapRules
{
    public const double SnapThreshold = 12;
    public const double Gap = 8;

    
    
    
    
    public static (double Left, double Top) SnapAndAvoid(
        double left, double top, double width, double height,
        Rect bounds, IReadOnlyList<Rect> others,
        double threshold = SnapThreshold, double gap = Gap)
    {
        if (width <= 0 || height <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return (left, top);
        }

        
        if (Math.Abs(left - bounds.Left) <= threshold) left = bounds.Left;
        if (Math.Abs(top - bounds.Top) <= threshold) top = bounds.Top;
        if (Math.Abs(left + width - bounds.Right) <= threshold) left = bounds.Right - width;
        if (Math.Abs(top + height - bounds.Bottom) <= threshold) top = bounds.Bottom - height;

        
        foreach (var other in others)
        {
            if (Math.Abs(left - other.Left) <= threshold) left = other.Left;
            else if (Math.Abs(left + width - other.Left) <= threshold) left = other.Left - width;
            else if (Math.Abs(left - other.Right) <= threshold) left = other.Right;
            else if (Math.Abs(left + width - other.Right) <= threshold) left = other.Right - width;

            if (Math.Abs(top - other.Top) <= threshold) top = other.Top;
            else if (Math.Abs(top + height - other.Top) <= threshold) top = other.Top - height;
            else if (Math.Abs(top - other.Bottom) <= threshold) top = other.Bottom;
            else if (Math.Abs(top + height - other.Bottom) <= threshold) top = other.Bottom - height;
        }

        left = Math.Max(bounds.Left, Math.Min(left, bounds.Right - width));
        top = Math.Max(bounds.Top, Math.Min(top, bounds.Bottom - height));

        
        for (var iteration = 0; iteration < 12; iteration++)
        {
            var current = new Rect(left, top, width, height);
            Rect? hit = null;

            foreach (var other in others)
            {
                if (current.IntersectsWith(other))
                {
                    hit = other;
                    break;
                }
            }

            if (hit is null) break;

            var o = hit.Value;
            var candidates = new List<(double Left, double Top, double Distance)>
            {
                (o.Right + gap, top, o.Right + gap - left),
                (o.Left - gap - width, top, left - (o.Left - gap - width)),
                (left, o.Bottom + gap, o.Bottom + gap - top),
                (left, o.Top - gap - height, top - (o.Top - gap - height))
            };

            var valid = candidates
                .Where(c => c.Left >= bounds.Left && c.Top >= bounds.Top &&
                            c.Left + width <= bounds.Right && c.Top + height <= bounds.Bottom)
                .OrderBy(c => c.Distance)
                .ToList();

            if (valid.Count == 0) break;

            left = valid[0].Left;
            top = valid[0].Top;
        }

        return (left, top);
    }
}
