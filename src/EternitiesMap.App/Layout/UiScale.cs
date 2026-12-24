using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace EternitiesMap.App.Layout;

/// <summary>
/// Scale for screens whose content has fixed sizes (the start menu, the error card): 1 up to 1920×1080, then
/// growing with the window so text stays readable from across the room on a 4K TV at 100 % OS scaling.
/// The board scales its own tokens (BoardView.ApplyScale) and does not use this.
/// </summary>
public static class UiScale
{
    public const double ReferenceWidth = 1920;
    public const double ReferenceHeight = 1080;
    public const double Max = 3;

    /// <summary>
    /// The smaller of the height and width ratios against 1920×1080, never below 1 (small and portrait windows keep
    /// the base size and scroll instead) and never above <see cref="Max"/>.
    /// </summary>
    public static double For(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0 || double.IsNaN(size.Width) || double.IsNaN(size.Height)) return 1;
        return Math.Clamp(Math.Min(size.Height / ReferenceHeight, size.Width / ReferenceWidth), 1, Max);
    }

    /// <summary>Applies <see cref="For"/> to <paramref name="target"/> as a layout transform (so content reflows).</summary>
    public static void Apply(LayoutTransformControl target, Size size)
    {
        var scale = For(size);
        if (target.LayoutTransform is ScaleTransform current && current.ScaleX == scale) return;
        target.LayoutTransform = scale == 1 ? null : new ScaleTransform(scale, scale);
    }
}
