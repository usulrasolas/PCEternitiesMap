using Avalonia.Data.Converters;
using Avalonia.Media;

namespace EternitiesMap.App.Controls;

/// <summary>Converters for binding view-model values that are typed loosely to keep view-models free of Avalonia.</summary>
public static class Converters
{
    /// <summary>A view-model image object (an <see cref="IImage"/> at runtime) as an image source; anything else shows nothing.</summary>
    public static readonly IValueConverter AsImage = new FuncValueConverter<object?, IImage?>(v => v as IImage);

    /// <summary>True for a count above zero.</summary>
    public static readonly IValueConverter IsPositive = new FuncValueConverter<int, bool>(n => n > 0);
}
