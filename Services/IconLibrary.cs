using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace BG3ModdingDashboard.Services;

public sealed record IconDefinition(string Id, string Label, string PathData);

public static class IconLibrary
{
    private static readonly IReadOnlyList<IconDefinition> Definitions = new List<IconDefinition>
    {
        new("dragon", "Sárkány / Játék", "M12 3 L15.5 6.5 L19 5 L18 9 L21 12 L17.5 13.5 L19 18 L15 16.5 L12 21 L9 16.5 L5 18 L6.5 13.5 L3 12 L6 9 L5 5 L8.5 6.5 Z M12 10 A2 2 0 1 0 12 14 A2 2 0 1 0 12 10 Z"),
        new("swords", "Kardok / Harc", "M14.5 17.5 L3 6 V3 H6 L17.5 14.5 M13 19 L19 13 M16 16 L20 20 M19 21 L21 19 M14.5 6.5 L18 3 H21 V6 L17.5 9.5 M5 14 L9 18 M7 17 L4 20 M3 19 L5 21"),
        new("wrench", "Toolkit / Eszköz", "M14.7 6.3 A1 1 0 0 0 14.7 7.7 L16.3 9.3 A1 1 0 0 0 17.7 9.3 L21.47 5.53 A6 6 0 0 1 13.53 13.47 L6.62 20.38 A2.12 2.12 0 0 1 3.62 17.38 L10.53 10.47 A6 6 0 0 1 18.47 2.53 Z"),
        new("layers", "Mod Manager", "M12 2 L2 7 L12 12 L22 7 Z M2 12 L12 17 L22 12 M2 17 L12 22 L22 17"),
        new("box", "Modpack / Csomag", "M21 8 V16 L12 21 L3 16 V8 L12 3 Z M3.3 7.3 L12 12 L20.7 7.3 M12 21 V12"),
        new("package", "Projektek", "M7.5 4.3 L16.5 9.4 M21 8 V16 L12 21 L3 16 V8 L12 3 Z M3.3 7.3 L12 12 L20.7 7.3 M12 21 V12"),
        new("cube", "3D Modell / Blender", "M12 2 L3 7 V17 L12 22 L21 17 V7 Z M12 22 V12 M21 7 L12 12 L3 7"),
        new("brush", "Képszerkesztő", "M9.06 11.9 L17.13 3.84 A2.85 2.85 0 1 1 21.16 7.87 L13.1 15.95 M7.07 14.94 C5.41 14.94 4.07 16.29 4.07 17.96 C4.07 19.29 1.57 19.48 2.07 19.98 C3.15 21.08 4.56 22 6.07 22 C8.27 22 10.07 20.2 10.07 17.96 C10.07 16.3 8.73 14.94 7.07 14.94 Z"),
        new("palette", "Art & Textúra", "M12 2 C6.5 2 2 6.5 2 12 C2 17.5 6.5 22 12 22 C12.93 22 13.65 21.25 13.65 20.31 C13.65 19.87 13.47 19.48 13.21 19.19 C12.92 18.9 12.77 18.54 12.77 18.06 C12.77 17.14 13.52 16.39 14.44 16.39 H16.44 C19.49 16.39 22 13.89 22 10.84 C21.97 6.01 17.46 2 12 2 Z M8.5 7 A1 1 0 1 0 8.5 9 A1 1 0 1 0 8.5 7 Z M14 6 A1 1 0 1 0 14 8 A1 1 0 1 0 14 6 Z M17.5 10 A1 1 0 1 0 17.5 12 A1 1 0 1 0 17.5 10 Z"),
        new("folder", "Mappa", "M20 20 H4 A2 2 0 0 1 2 18 V5 A2 2 0 0 1 4 3 H7.93 A2 2 0 0 1 9.6 3.9 L10.5 5.1 A2 2 0 0 0 12.1 6 H20 A2 2 0 0 1 22 8 V18 A2 2 0 0 1 20 20 Z"),
        new("folder_code", "Projekt mappa", "M20 20 H4 A2 2 0 0 1 2 18 V5 A2 2 0 0 1 4 3 H7.93 A2 2 0 0 1 9.6 3.9 L10.5 5.1 A2 2 0 0 0 12.1 6 H20 A2 2 0 0 1 22 8 V18 A2 2 0 0 1 20 20 Z M10 11 L8 13 L10 15 M14 15 L16 13 L14 11"),
        new("sparkles", "Spell / Varázslat", "M12 3 L10.1 8.8 L4.3 10.7 L3 12 L8.8 13.9 L10.7 19.7 L12 21 L13.9 15.2 L19.7 13.3 L21 12 L15.2 10.1 L13.3 4.3 Z M5 3 V7 M3 5 H7 M19 17 V21 M17 19 H21"),
        new("image", "Kép / Textúra", "M5 3 H19 A2 2 0 0 1 21 5 V19 A2 2 0 0 1 19 21 H5 A2 2 0 0 1 3 19 V5 A2 2 0 0 1 5 3 Z M9 7.5 A1.5 1.5 0 1 0 9 10.5 A1.5 1.5 0 1 0 9 7.5 Z M21 15 L17.9 11.9 A2 2 0 0 0 15.1 11.9 L6 21"),
        new("cloud", "Felhő / Drive", "M17.5 19 H9 A7 7 0 1 1 15.71 10 H17.5 A4.5 4.5 0 1 1 17.5 19 Z"),
        new("globe", "Web / Wiki", "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 Z M2 12 H22 M12 2 A14.5 14.5 0 0 0 12 22 M12 2 A14.5 14.5 0 0 1 12 22"),
        new("compass", "Iránytű / Egyéb", "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 Z M16.24 7.76 L14.12 14.12 L7.76 16.24 L9.88 9.88 Z"),
        new("terminal", "Konzol / Szkript", "M4 17 L10 11 L4 5 M12 19 H20"),
        new("scroll", "Tekercs / Dokumentum", "M8 21 H20 A2 2 0 0 0 22 19 V17 H10 V19 A2 2 0 1 1 6 19 V5 A2 2 0 1 0 2 5 V8 H6 M19 17 V5 A2 2 0 0 0 17 3 H4"),
        new("app", "Alkalmazás", "M6 3 H18 A3 3 0 0 1 21 6 V18 A3 3 0 0 1 18 21 H6 A3 3 0 0 1 3 18 V6 A3 3 0 0 1 6 3 Z M10 8 L16 12 L10 16 Z"),
    };

    private static readonly Dictionary<string, Geometry> GeometryCache = BuildCache();

    private static Dictionary<string, Geometry> BuildCache()
    {
        var dict = new Dictionary<string, Geometry>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in Definitions)
        {
            var geom = Geometry.Parse(def.PathData);
            geom.Freeze();
            dict[def.Id] = geom;
        }
        return dict;
    }

    public static IReadOnlyList<IconDefinition> All => Definitions;

    public static Geometry GetGeometry(string? iconId)
    {
        if (!string.IsNullOrWhiteSpace(iconId) && GeometryCache.TryGetValue(iconId.Trim(), out var geom))
        {
            return geom;
        }
        return GeometryCache["app"];
    }
}
