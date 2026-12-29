using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PptEase.Host
{
    public sealed partial class Connect
    {
        private static string CompleteRibbonIcons(string xml)
        {
            xml = global::PptEase.Localization.L.Ribbon(xml);
            return Regex.Replace(xml, @"<(?:button|toggleButton|dynamicMenu|menu)\b[^>]*?/>", delegate(Match match)
            {
                string command = match.Value;
                if (command.Contains("imageMso=") || command.Contains("getImage=")) return command;
                string image = command.Contains("UnlockTagged") ? "UnlockObject" :
                    command.Contains("ApplyDocumentFont") ? "FontDialogPowerPoint" :
                    command.Contains("ApplyTemplateStyle") ? "SlideLayoutGallery" : "SelectionPane";
                return command.Substring(0, command.Length - 2) + " imageMso=\"" + image + "\"/>";
            });
        }

        // Office supplies the main command icons. In the control gallery the
        // silhouettes also describe the handle and the allowed directions.
        public object GetCheckboxIcon(object control) { return ControlPicture("peShapeCheckbox"); }
        public object GetControlIcon(object control)
        {
            try { dynamic item = control; return ControlPicture((string)item.Id); }
            catch { return null; }
        }

        private static object ControlPicture(string id)
        {
            Color stroke = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(69, 72, 78);
            Color highlight = SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(192, 62, 29);
            using (var bitmap = new Bitmap(64, 64))
            using (var g = Graphics.FromImage(bitmap))
            using (var line = new Pen(stroke, 1.4f))
            using (var accent = new Pen(highlight, 2.3f))
            using (var handle = new SolidBrush(highlight))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(2, 2);
                accent.StartCap = accent.EndCap = LineCap.Round;
                accent.LineJoin = LineJoin.Round;
                switch (id)
                {
                    case "peShapeSlider":
                        g.DrawLine(line, 2, 16, 30, 16);
                        g.DrawLine(accent, 3, 16, 19, 16);
                        g.FillEllipse(handle, 16, 12, 8, 8);
                        break;
                    case "peShapeCheckbox":
                        g.DrawRectangle(line, 5, 5, 22, 22);
                        g.DrawLines(accent, new[] { new Point(10,16), new Point(14,20), new Point(22,11) });
                        break;
                    case "peShapePad":
                    case "peShapeDisk":
                        if (id == "peShapePad") g.DrawRectangle(line, 4, 4, 24, 24);
                        else g.DrawEllipse(line, 3, 3, 26, 26);
                        line.Width = 0.9f;
                        g.DrawLine(line, 8, 16, 24, 16);
                        g.DrawLine(line, 16, 8, 16, 24);
                        g.FillEllipse(handle, 17, 8, 7, 7);
                        break;
                    default: return null;
                }
                return StylePicture.FromImage(bitmap);
            }
        }
    }
}
