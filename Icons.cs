using System.Windows.Media;

namespace VoiceDeskStudio;

/// <summary>Lucide icon geometries (ISC License, lucide-static 0.469.0), drawn on a 24 × 24 grid.</summary>
public static class Icons
{
    private static Geometry P(params string[] parts)
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var part in parts)
        {
            var figure = Geometry.Parse(part);
            if (figure is PathGeometry path)
                foreach (var item in path.Figures) group.Children.Add(new PathGeometry(new[] { item }));
            else group.Children.Add(figure);
        }
        group.Freeze();
        return group;
    }

    public static readonly Geometry House = P(@"M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8", @"M3 10a2 2 0 0 1 .709-1.528l7-5.999a2 2 0 0 1 2.582 0l7 5.999A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z");
    public static readonly Geometry Mic = P(@"M12 2a3 3 0 0 0-3 3v7a3 3 0 0 0 6 0V5a3 3 0 0 0-3-3Z", @"M19 10v2a7 7 0 0 1-14 0v-2", @"M 12.0 19.0 L 12.0 22.0");
    public static readonly Geometry MicOff = P(@"M 2.0 2.0 L 22.0 22.0", @"M18.89 13.23A7.12 7.12 0 0 0 19 12v-2", @"M5 10v2a7 7 0 0 0 12 5", @"M15 9.34V5a3 3 0 0 0-5.68-1.33", @"M9 9v3a3 3 0 0 0 5.12 2.12", @"M 12.0 19.0 L 12.0 22.0");
    public static readonly Geometry AudioLines = P(@"M2 10v3", @"M6 6v11", @"M10 3v18", @"M14 8v7", @"M18 5v13", @"M22 10v3");
    public static readonly Geometry History = P(@"M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8", @"M3 3v5h5", @"M12 7v5l4 2");
    public static readonly Geometry FileText = P(@"M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z", @"M14 2v4a2 2 0 0 0 2 2h4", @"M10 9H8", @"M16 13H8", @"M16 17H8");
    public static readonly Geometry BookOpen = P(@"M12 7v14", @"M3 18a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h5a4 4 0 0 1 4 4 4 4 0 0 1 4-4h5a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1h-6a3 3 0 0 0-3 3 3 3 0 0 0-3-3z");
    public static readonly Geometry ChartNoAxesColumn = P(@"M 18.0 20.0 L 18.0 10.0", @"M 12.0 20.0 L 12.0 4.0", @"M 6.0 20.0 L 6.0 14.0");
    public static readonly Geometry Settings = P(@"M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z", @"M 9.0 12.0 a 3.0 3.0 0 1 0 6.0 0 a 3.0 3.0 0 1 0 -6.0 0 Z");
    public static readonly Geometry Info = P(@"M 2.0 12.0 a 10.0 10.0 0 1 0 20.0 0 a 10.0 10.0 0 1 0 -20.0 0 Z", @"M12 16v-4", @"M12 8h.01");
    public static readonly Geometry Plus = P(@"M5 12h14", @"M12 5v14");
    public static readonly Geometry Search = P(@"M 3.0 11.0 a 8.0 8.0 0 1 0 16.0 0 a 8.0 8.0 0 1 0 -16.0 0 Z", @"m21 21-4.3-4.3");
    public static readonly Geometry Trash2 = P(@"M3 6h18", @"M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6", @"M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2", @"M 10.0 11.0 L 10.0 17.0", @"M 14.0 11.0 L 14.0 17.0");
    public static readonly Geometry Play = P(@"M 6 3 L 20 12 L 6 21 L 6 3 Z");
    public static readonly Geometry Pause = P(@"M 15.0 4.0 H 17.0 A 1.0 1.0 0 0 1 18.0 5.0 V 19.0 A 1.0 1.0 0 0 1 17.0 20.0 H 15.0 A 1.0 1.0 0 0 1 14.0 19.0 V 5.0 A 1.0 1.0 0 0 1 15.0 4.0 Z", @"M 7.0 4.0 H 9.0 A 1.0 1.0 0 0 1 10.0 5.0 V 19.0 A 1.0 1.0 0 0 1 9.0 20.0 H 7.0 A 1.0 1.0 0 0 1 6.0 19.0 V 5.0 A 1.0 1.0 0 0 1 7.0 4.0 Z");
    public static readonly Geometry Square = P(@"M 5.0 3.0 H 19.0 A 2.0 2.0 0 0 1 21.0 5.0 V 19.0 A 2.0 2.0 0 0 1 19.0 21.0 H 5.0 A 2.0 2.0 0 0 1 3.0 19.0 V 5.0 A 2.0 2.0 0 0 1 5.0 3.0 Z");
    public static readonly Geometry Copy = P(@"M 10.0 8.0 H 20.0 A 2.0 2.0 0 0 1 22.0 10.0 V 20.0 A 2.0 2.0 0 0 1 20.0 22.0 H 10.0 A 2.0 2.0 0 0 1 8.0 20.0 V 10.0 A 2.0 2.0 0 0 1 10.0 8.0 Z", @"M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2");
    public static readonly Geometry Check = P(@"M20 6 9 17l-5-5");
    public static readonly Geometry CheckCheck = P(@"M18 6 7 17l-5-5", @"m22 10-7.5 7.5L13 16");
    public static readonly Geometry X = P(@"M18 6 6 18", @"m6 6 12 12");
    public static readonly Geometry ChevronRight = P(@"m9 18 6-6-6-6");
    public static readonly Geometry ChevronDown = P(@"m6 9 6 6 6-6");
    public static readonly Geometry ChevronUp = P(@"m18 15-6-6-6 6");
    public static readonly Geometry ArrowLeft = P(@"m12 19-7-7 7-7", @"M19 12H5");
    public static readonly Geometry ArrowRight = P(@"M5 12h14", @"m12 5 7 7-7 7");
    public static readonly Geometry Upload = P(@"M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4", @"M 17 8 L 12 3 L 7 8", @"M 12.0 3.0 L 12.0 15.0");
    public static readonly Geometry Download = P(@"M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4", @"M 7 10 L 12 15 L 17 10", @"M 12.0 15.0 L 12.0 3.0");
    public static readonly Geometry FolderOpen = P(@"m6 14 1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2");
    public static readonly Geometry RefreshCw = P(@"M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8", @"M21 3v5h-5", @"M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16", @"M8 16H3v5");
    public static readonly Geometry Archive = P(@"M 3.0 3.0 H 21.0 A 1.0 1.0 0 0 1 22.0 4.0 V 7.0 A 1.0 1.0 0 0 1 21.0 8.0 H 3.0 A 1.0 1.0 0 0 1 2.0 7.0 V 4.0 A 1.0 1.0 0 0 1 3.0 3.0 Z", @"M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8", @"M10 12h4");
    public static readonly Geometry RotateCcw = P(@"M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8", @"M3 3v5h5");
    public static readonly Geometry Save = P(@"M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z", @"M17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7", @"M7 3v4a1 1 0 0 0 1 1h7");
    public static readonly Geometry SlidersHorizontal = P(@"M 21.0 4.0 L 14.0 4.0", @"M 10.0 4.0 L 3.0 4.0", @"M 21.0 12.0 L 12.0 12.0", @"M 8.0 12.0 L 3.0 12.0", @"M 21.0 20.0 L 16.0 20.0", @"M 12.0 20.0 L 3.0 20.0", @"M 14.0 2.0 L 14.0 6.0", @"M 8.0 10.0 L 8.0 14.0", @"M 16.0 18.0 L 16.0 22.0");
    public static readonly Geometry Languages = P(@"m5 8 6 6", @"m4 14 6-6 2-3", @"M2 5h12", @"M7 2h1", @"m22 22-5-10-5 10", @"M14 18h6");
    public static readonly Geometry Keyboard = P(@"M10 8h.01", @"M12 12h.01", @"M14 8h.01", @"M16 12h.01", @"M18 8h.01", @"M6 8h.01", @"M7 16h10", @"M8 12h.01", @"M 4.0 4.0 H 20.0 A 2.0 2.0 0 0 1 22.0 6.0 V 18.0 A 2.0 2.0 0 0 1 20.0 20.0 H 4.0 A 2.0 2.0 0 0 1 2.0 18.0 V 6.0 A 2.0 2.0 0 0 1 4.0 4.0 Z");
    public static readonly Geometry ShieldCheck = P(@"M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z", @"m9 12 2 2 4-4");
    public static readonly Geometry Clock = P(@"M 2.0 12.0 a 10.0 10.0 0 1 0 20.0 0 a 10.0 10.0 0 1 0 -20.0 0 Z", @"M 12 6 L 12 12 L 16 14");
    public static readonly Geometry Volume2 = P(@"M11 4.702a.705.705 0 0 0-1.203-.498L6.413 7.587A1.4 1.4 0 0 1 5.416 8H3a1 1 0 0 0-1 1v6a1 1 0 0 0 1 1h2.416a1.4 1.4 0 0 1 .997.413l3.383 3.384A.705.705 0 0 0 11 19.298z", @"M16 9a5 5 0 0 1 0 6", @"M19.364 18.364a9 9 0 0 0 0-12.728");
    public static readonly Geometry FileAudio = P(@"M17.5 22h.5a2 2 0 0 0 2-2V7l-5-5H6a2 2 0 0 0-2 2v3", @"M14 2v4a2 2 0 0 0 2 2h4", @"M2 19a2 2 0 1 1 4 0v1a2 2 0 1 1-4 0v-4a6 6 0 0 1 12 0v4a2 2 0 1 1-4 0v-1a2 2 0 1 1 4 0");
    public static readonly Geometry Ellipsis = P(@"M 11.0 12.0 a 1.0 1.0 0 1 0 2.0 0 a 1.0 1.0 0 1 0 -2.0 0 Z", @"M 18.0 12.0 a 1.0 1.0 0 1 0 2.0 0 a 1.0 1.0 0 1 0 -2.0 0 Z", @"M 4.0 12.0 a 1.0 1.0 0 1 0 2.0 0 a 1.0 1.0 0 1 0 -2.0 0 Z");
    public static readonly Geometry Minus = P(@"M5 12h14");
    public static readonly Geometry PanelTop = P(@"M 5.0 3.0 H 19.0 A 2.0 2.0 0 0 1 21.0 5.0 V 19.0 A 2.0 2.0 0 0 1 19.0 21.0 H 5.0 A 2.0 2.0 0 0 1 3.0 19.0 V 5.0 A 2.0 2.0 0 0 1 5.0 3.0 Z", @"M3 9h18");
    public static readonly Geometry ExternalLink = P(@"M15 3h6v6", @"M10 14 21 3", @"M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6");
    public static readonly Geometry CircleHelp = P(@"M 2.0 12.0 a 10.0 10.0 0 1 0 20.0 0 a 10.0 10.0 0 1 0 -20.0 0 Z", @"M9.09 9a3 3 0 0 1 5.83 1c0 2-3 3-3 3", @"M12 17h.01");
    public static readonly Geometry TriangleAlert = P(@"m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3", @"M12 9v4", @"M12 17h.01");
    public static readonly Geometry Type = P(@"M 4 7 L 4 4 L 20 4 L 20 7", @"M 9.0 20.0 L 15.0 20.0", @"M 12.0 4.0 L 12.0 20.0");
    public static readonly Geometry List = P(@"M3 12h.01", @"M3 18h.01", @"M3 6h.01", @"M8 12h13", @"M8 18h13", @"M8 6h13");
    public static readonly Geometry PictureInPicture2 = P(@"M21 9V6a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2v10c0 1.1.9 2 2 2h4", @"M 14.0 13.0 H 20.0 A 2.0 2.0 0 0 1 22.0 15.0 V 18.0 A 2.0 2.0 0 0 1 20.0 20.0 H 14.0 A 2.0 2.0 0 0 1 12.0 18.0 V 15.0 A 2.0 2.0 0 0 1 14.0 13.0 Z");
    public static readonly Geometry Undo2 = P(@"M9 14 4 9l5-5", @"M4 9h10.5a5.5 5.5 0 0 1 5.5 5.5a5.5 5.5 0 0 1-5.5 5.5H11");
    public static readonly Geometry CircleDot = P(@"M 2.0 12.0 a 10.0 10.0 0 1 0 20.0 0 a 10.0 10.0 0 1 0 -20.0 0 Z", @"M 11.0 12.0 a 1.0 1.0 0 1 0 2.0 0 a 1.0 1.0 0 1 0 -2.0 0 Z");
    public static readonly Geometry Loader = P(@"M12 2v4", @"m16.2 7.8 2.9-2.9", @"M18 12h4", @"m16.2 16.2 2.9 2.9", @"M12 18v4", @"m4.9 19.1 2.9-2.9", @"M2 12h4", @"m4.9 4.9 2.9 2.9");
    public static readonly Geometry Circle = P(@"M 2.0 12.0 a 10.0 10.0 0 1 0 20.0 0 a 10.0 10.0 0 1 0 -20.0 0 Z");
}
