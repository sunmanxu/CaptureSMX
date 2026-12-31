using System;
using System.Windows;
using System.Windows.Media;

namespace CaptureSMX.UI
{
    public sealed class CaptureSurface : FrameworkElement
    {
        public Action<DrawingContext> DrawAction { get; set; }

        public CaptureSurface()
        {
            Focusable = true;
            ClipToBounds = true;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            DrawAction?.Invoke(drawingContext);
        }

        public void Redraw() => InvalidateVisual();
    }
}
