using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using PptEase.Shader;

namespace PptEase.Host
{
    public sealed partial class Connect
    {
        // PowerPoint uses points. Prefer an aligned slot below the component,
        // then its right side. Never reposition existing shapes to make room.
        private RectangleF InsertionBounds(List<ShapeHandle> shapes, float width, float height, ShapeHandle anchor)
        {
            float pageWidth = (float)app.ActivePresentation.PageSetup.SlideWidth;
            float pageHeight = (float)app.ActivePresentation.PageSetup.SlideHeight;
            float margin = Math.Min(18f, Math.Min(pageWidth, pageHeight) / 12f);
            float scale = Math.Min(1f, Math.Min((pageWidth-2*margin)/width, (pageHeight-2*margin)/height));
            width *= scale;
            height *= scale;
            float maxX = Math.Max(margin, pageWidth-margin-width);
            float maxY = Math.Max(margin, pageHeight-margin-height);
            float left = 72f, top = 72f;
            if (anchor != null)
            {
                left = (float)anchor.Shape.Left;
                top = (float)anchor.Shape.Top + (float)anchor.Shape.Height + 18f;
            }
            left = Math.Min(maxX, Math.Max(margin, left));
            top = Math.Min(maxY, Math.Max(margin, top));
            var occupied = new List<RectangleF>();
            var candidates = new List<PointF> { new PointF(left, top) };
            foreach (var item in shapes)
            {
                if (item.Depth != 0) continue;
                try
                {
                    dynamic s = item.Shape;
                    if ((int)s.Visible == 0) continue;
                    var rect = new RectangleF((float)s.Left, (float)s.Top, (float)s.Width, (float)s.Height);
                    if (rect.Width <= 0 || rect.Height <= 0) continue;
                    // A page-sized background is not a useful obstacle. Always
                    // avoid a full-page Shader if there is space next to it.
                    if (rect.Width >= pageWidth-.1f && rect.Height >= pageHeight-.1f &&
                        String.IsNullOrEmpty((string)s.Tags.Item(ShaderPayload.ManifestKey))) continue;
                    occupied.Add(rect);
                    candidates.Add(new PointF(rect.Left, rect.Bottom+12f));
                    candidates.Add(new PointF(rect.Right+12f, rect.Top));
                    candidates.Add(new PointF(rect.Left-width-12f, rect.Top));
                    candidates.Add(new PointF(rect.Left, rect.Top-height-12f));
                }
                catch { /* Unsupported Office objects do not block insertion. */ }
            }
            candidates.Add(new PointF(margin, margin));
            candidates.Add(new PointF(maxX, margin));
            candidates.Add(new PointF(margin, maxY));
            candidates.Add(new PointF(maxX, maxY));
            var best = new RectangleF(left, top, width, height);
            double bestOverlap = Double.MaxValue;
            foreach (var point in candidates.Select(p => new PointF(
                Math.Min(maxX, Math.Max(margin, p.X)), Math.Min(maxY, Math.Max(margin, p.Y))))
                .Distinct().OrderBy(p => Math.Abs(p.X-left)+Math.Abs(p.Y-top)))
            {
                var candidate = new RectangleF(point.X, point.Y, width, height);
                double overlap = 0;
                foreach (var existing in occupied)
                {
                    var intersection = RectangleF.Intersect(candidate, existing);
                    overlap += intersection.Width * intersection.Height;
                    if (overlap >= bestOverlap) break;
                }
                if (overlap == 0) return candidate;
                if (overlap < bestOverlap) { best = candidate; bestOverlap = overlap; }
            }
            return best;
        }

        private static double StoredFraction(ShaderComponent component, ShaderBinding binding)
        {
            double value = component.Parameters[binding.Parameter];
            return Math.Max(0, Math.Min(1, (value-binding.Minimum)/((double)binding.Maximum-binding.Minimum)));
        }

        private static void PositionControlThumb(object rail, object marker, ShaderComponent component, ShaderBinding binding)
        {
            dynamic track = rail, thumb = marker;
            double x = StoredFraction(component, binding), y = .5;
            if (binding.Checkbox) { thumb.TextFrame.TextRange.Text = x >= .5 ? "✓" : ""; return; }
            if (binding.Kind == "ShapePadX")
            {
                var vertical = component.Bindings.First(b => b.ShapeId == binding.ShapeId && b.Kind == "ShapePadY");
                y = StoredFraction(component, vertical);
                if (binding.Circular)
                {
                    double dx = x-.5, dy = y-.5;
                    double radius = Math.Sqrt(dx*dx+dy*dy);
                    if (radius > .5) { x = .5+dx*.5/radius; y = .5+dy*.5/radius; }
                }
            }
            float dxMax = Math.Max(0f, (float)track.Width-(float)thumb.Width);
            float dyMax = Math.Max(0f, (float)track.Height-(float)thumb.Height);
            thumb.Left = (float)track.Left + dxMax*(float)x;
            thumb.Top = (float)track.Top + dyMax*(float)(1-y);
        }
    }
}
