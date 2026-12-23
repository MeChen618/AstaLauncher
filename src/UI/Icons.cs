using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AstaPSLauncher.UI
{
    public static class Icons
    {
        // Clean HoYoPlay-style minimalist SVG Path strings (24x24 viewbox)
        public const string AstaEmblem = "M12,2 L14.6,8.6 L21.5,9.2 L16.2,13.8 L17.9,20.8 L12,17.1 L6.1,20.8 L7.8,13.8 L2.5,9.2 L9.4,8.6 Z";
        public const string HexGear = "M12,2.5 L20,7.1 L20,16.9 L12,21.5 L4,16.9 L4,7.1 Z M12,8.5 A3.5,3.5 0 1,0 12,15.5 A3.5,3.5 0 1,0 12,8.5 Z";
        public const string Minimize = "M5,12 L19,12";
        public const string FullscreenEnter = "M4,9 V4 H9 M15,4 H20 V9 M20,15 V20 H15 M9,20 H4 V15";
        public const string FullscreenExit = "M9,4 V9 H4 M20,9 H15 V4 M15,20 V15 H20 M4,15 H9 V20";
        public const string Close = "M6,6 L18,18 M18,6 L6,18";
        public const string MenuBars = "M4,7 L20,7 M4,12 L20,12 M4,17 L20,17";
        public const string Grid4 = "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z";
        public const string Pause = "M8,6 H10.5 V18 H8 Z M13.5,6 H16 V18 H13.5 Z";
        public const string Play = "M8,5.5 L18.5,12 L8,18.5 Z";
        public const string SparkleMedia = "M12,2 L13.8,8.2 L20,10 L13.8,11.8 L12,18 L10.2,11.8 L4,10 L10.2,8.2 Z M19,15 L19.8,17.5 L22,18.3 L19.8,19.1 L19,21.5 L18.2,19.1 L16,18.3 L18.2,17.5 Z";
        public const string Terminal = "M3,5 H21 V19 H3 Z M6.5,9.5 L10,12 L6.5,14.5 M12,15 H17";
        public const string ShieldPatch = "M12,2.5 L19.5,5.5 V11.5 C19.5,16.2 16.3,19.9 12,21.5 C7.7,19.9 4.5,16.2 4.5,11.5 V5.5 Z M9.5,12 L11.3,13.8 L15,10";
        public const string FolderSearch = "M3,6.5 C3,5.4 3.9,4.5 5,4.5 H9.5 L11.5,6.5 H19 C20.1,6.5 21,7.4 21,8.5 V17.5 C21,18.6 20.1,19.5 19,19.5 H5 C3.9,19.5 3,18.6 3,17.5 Z";
        public const string ServerRack = "M4,4 H20 V9 H4 Z M4,11 H20 V16 H4 Z M7,6.5 H7.1 M7,13.5 H7.1 M9,19.5 H15 M12,16 V19.5";
        public const string RestoreUndo = "M5,10 A7,7 0 1,1 7.2,17.5 M5,5 V10 H10";
        public const string HelpCircle = "M12,2.5 A9.5,9.5 0 1,0 12,21.5 A9.5,9.5 0 1,0 12,2.5 Z M9.6,9.2 C9.6,7.8 10.7,6.8 12.1,6.8 C13.5,6.8 14.5,7.7 14.5,9 C14.5,10.2 13.7,10.8 12.7,11.5 C12.1,11.9 11.9,12.4 11.9,13.2 M12,16.3 V16.5";
        public const string Download = "M12,4 V15 M7.5,10.5 L12,15 L16.5,10.5 M5,19 H19";
        public const string CloudDownload = "M6.5,18.5 H17.5 C19.7,18.5 21.5,16.8 21.5,14.7 C21.5,12.8 20.1,11.2 18.2,10.9 C17.7,7.5 14.8,5 11.3,5 C7.5,5 4.4,8 4.3,11.8 C2.9,12.4 2,13.8 2,15.4 C2,17.1 3.4,18.5 5.2,18.5 Z M12,10 V15.5 M9.5,13 L12,15.5 L14.5,13";
        public const string Clock = "M12,3 A9,9 0 1,0 12,21 A9,9 0 1,0 12,3 Z M12,7.5 V12.5 L15.5,14.5";

        public static Path CreateStrokeIcon(string pathData, double size, Brush stroke, double thickness)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(pathData);
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            p.Stroke = stroke;
            p.StrokeThickness = thickness;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Fill = Brushes.Transparent;
            p.SnapsToDevicePixels = true;
            return p;
        }

        public static Path CreateFillIcon(string pathData, double size, Brush fill)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(pathData);
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            p.Fill = fill;
            p.SnapsToDevicePixels = true;
            return p;
        }
    }
}
