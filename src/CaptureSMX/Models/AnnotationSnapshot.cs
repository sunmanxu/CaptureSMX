using System.Collections.Generic;

namespace CaptureSMX
{
    public enum AnnotationKind { Rect, Ellipse, Line, Arrow, Pen, Highlighter, Text, Number, Mosaic }

    public sealed class AnnotationPoint
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    /// <summary>
    /// Serializable annotation data stored in image-relative pixel coordinates so it can be
    /// re-edited after saving to disk or pinning to the screen.
    /// </summary>
    public sealed class AnnotationSnapshot
    {
        public AnnotationKind Kind { get; set; }
        public double StartX { get; set; }
        public double StartY { get; set; }
        public double EndX { get; set; }
        public double EndY { get; set; }
        public List<AnnotationPoint> Points { get; set; } = new();
        public string Text { get; set; } = "";
        public string Label { get; set; } = "";
        public string ColorHex { get; set; } = "#FF5A5A";
        public double Thickness { get; set; } = 3;
        public double FontSize { get; set; } = 24;
    }
}
