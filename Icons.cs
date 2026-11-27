using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WpfPath = System.Windows.Shapes.Path;

namespace PopMiMi;

internal static class Icons
{
    internal static readonly Geometry Copy = Parse("M5.5 5.5H13A1 1 0 0 1 14 6.5V13.5A1 1 0 0 1 13 14.5H5.5A1 1 0 0 1 4.5 13.5V6.5A1 1 0 0 1 5.5 5.5ZM2.5 10.5V2.5A1 1 0 0 1 3.5 1.5H10.5");
    internal static readonly Geometry Paste = Parse("M5.5 2.5H4A1 1 0 0 0 3 3.5V13.5A1 1 0 0 0 4 14.5H12A1 1 0 0 0 13 13.5V3.5A1 1 0 0 0 12 2.5H10.5M6 1.5H10A0.5 0.5 0 0 1 10.5 2V3.5A0.5 0.5 0 0 1 10 4H6A0.5 0.5 0 0 1 5.5 3.5V2A0.5 0.5 0 0 1 6 1.5Z");
    internal static readonly Geometry Check = Parse("M3 8.5L6.5 12L13 4.5");
    internal static readonly Geometry Explain = Parse("M8 1.5V3M8 13V14.5M3 8H1.5M14.5 8H13M12.6 3.4L11.5 4.5M4.5 11.5L3.4 12.6M12.6 12.6L11.5 11.5M4.5 4.5L3.4 3.4M6.2 10.8C5.5 10.2 5 9.2 5 8A3 3 0 1 1 11 8C11 9.2 10.5 10.2 9.8 10.8H6.2Z");
    internal static readonly Geometry Translate = Parse("M2 4H9M5.5 2V4M3.5 4C4 6.8 5.8 9.2 8.2 10.8M7.5 4C7 6.8 5.2 9.2 2.8 10.8M9 14L11.5 7.5L14 14M9.8 12H13.2");
    internal static readonly Geometry Rewrite = Parse("M10.5 2.5L13.5 5.5L5.5 13.5H2.5V10.5L10.5 2.5ZM8.8 4.2L11.8 7.2M2.5 5.5L3.5 3.5L5.5 2.5L3.5 1.5L2.5 0.5");
    internal static readonly Geometry Correct = Parse("M2.5 8.5L6 12L13.5 4M2.5 14H13.5");
    internal static readonly Geometry Settings = Parse("M8 5.5A2.5 2.5 0 1 0 8 10.5A2.5 2.5 0 1 0 8 5.5ZM8 1.5V3M8 13V14.5M1.5 8H3M13 8H14.5M3.4 3.4L4.5 4.5M11.5 11.5L12.6 12.6M12.6 3.4L11.5 4.5M4.5 11.5L3.4 12.6");
    internal static readonly Geometry Retry = Parse("M13.5 4.5V2M13.5 4.5H11M13.2 6.2A5.5 5.5 0 1 1 11.8 3.2L13.5 4.5");
    internal static readonly Geometry Stop = Parse("M4.5 4.5H11.5A1 1 0 0 1 12.5 5.5V10.5A1 1 0 0 1 11.5 11.5H4.5A1 1 0 0 1 3.5 10.5V5.5A1 1 0 0 1 4.5 4.5Z");
    internal static readonly Geometry Pin = Parse("M9.5 2.5L13.5 6.5L11.5 8.5L11 11L5 5L7.5 4.5L9.5 2.5ZM8 8L2.5 13.5");
    internal static readonly Geometry Eye = Parse("M1.5 8C3 4.8 5.3 3.5 8 3.5C10.7 3.5 13 4.8 14.5 8C13 11.2 10.7 12.5 8 12.5C5.3 12.5 3 11.2 1.5 8ZM8 6A2 2 0 1 0 8 10A2 2 0 1 0 8 6Z");
    internal static readonly Geometry EyeOff = Parse("M2 2L14 14M6.5 3.7A7 7 0 0 1 8 3.5C10.7 3.5 13 4.8 14.5 8C13.9 9.3 13 10.4 12 11.2M4.3 4.8C3.1 5.6 2.2 6.7 1.5 8C3 11.2 5.3 12.5 8 12.5C9.2 12.5 10.3 12.2 11.2 11.7");
    internal static readonly Geometry ChevronDown = Parse("M4 6L8 10L12 6");
    internal static readonly Geometry ChevronUp = Parse("M4 10L8 6L12 10");
    internal static readonly Geometry AlertCircle = Parse("M8 1.5A6.5 6.5 0 1 0 8 14.5A6.5 6.5 0 1 0 8 1.5ZM8 5V8.5M8 11V11.2");
    internal static readonly Geometry Lock = Parse("M4.5 7.5H11.5A1 1 0 0 1 12.5 8.5V13.5A1 1 0 0 1 11.5 14.5H4.5A1 1 0 0 1 3.5 13.5V8.5A1 1 0 0 1 4.5 7.5ZM5.5 7.5V5A2.5 2.5 0 0 1 10.5 5V7.5");

    internal static readonly Geometry Add = Parse("M8 3V13M3 8H13");
    internal static readonly Geometry Link = Parse("M6 10L10 6M5.5 7L3 9.5A2.5 2.5 0 0 0 6.5 13L9 10.5M7 5.5L9.5 3A2.5 2.5 0 0 1 13 6.5L10.5 9");
    internal static readonly Geometry Model = Parse("M2.5 3H13.5V7H2.5ZM2.5 9H13.5V13H2.5ZM5 5H5.1M5 11H5.1");
    internal static readonly Geometry Sparkle = Parse("M8 2L9.5 6.5L14 8L9.5 9.5L8 14L6.5 9.5L2 8L6.5 6.5Z");

    private static Geometry Parse(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    internal static UIElement Create(Geometry geometry, double size = 14, string brushKey = "Brush.Ink", double strokeThickness = 1.5)
    {
        var path = new WpfPath
        {
            Data = geometry,
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = false
        };
        path.SetResourceReference(WpfPath.StrokeProperty, brushKey);

        var canvas = new Canvas { Width = 16, Height = 16 };
        canvas.Children.Add(path);

        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = canvas,
            IsHitTestVisible = false
        };
    }
}
