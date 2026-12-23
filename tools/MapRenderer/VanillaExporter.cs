using System.Text.Json;
using xTile;
using xTile.Layers;
using xTile.ObjectModel;
using xTile.Tiles;

namespace MapRenderer;

/// <summary>
/// Subcomando <c>exportvanilla</c>: vuelca a JSON compacto los mapas exteriores vanilla y sus hojas a PNG.
/// Es el corpus del que aprende <c>tools/TileAdvisor</c>. La salida deriva de activos del juego: no se versiona.
/// </summary>
public static class VanillaExporter
{
    private static readonly string[] DefaultMaps =
    {
        "Farm", "Farm_Fishing", "Farm_Foraging", "Farm_Mining", "Farm_Combat", "Farm_FourCorners", "Farm_Ranching",
        "Farm_Island", "Forest", "Mountain", "Town", "BusStop", "Backwoods", "Railroad", "Woods", "Beach",
        "Island_W", "Island_S", "Island_N", "Island_E", "Island_SE",
    };

    public static int Run(string[] args)
    {
        string outDir = args.Length >= 2 && args[0] == "--out" ? Path.GetFullPath(args[1]) : throw new ArgumentException("Uso: exportvanilla --out <dir>");
        Directory.CreateDirectory(outDir);
        var content = new XnbContent(TmxExporter.ResolveContentDir(TmxExporter.FindRepoRoot()));
        var sheets = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in DefaultMaps)
        {
            Map map = content.LoadMap("Maps/" + name);
            WriteJson(map, Path.Combine(outDir, name + ".json"), sheets);
            Console.WriteLine($"[OK] {name} {map.Layers[0].LayerWidth}x{map.Layers[0].LayerHeight} [{string.Join(",", map.Layers.Select(l => l.Id))}]");
        }

        ExportSheets(content, sheets, outDir);
        return 0;
    }

    internal static void ExportSheets(XnbContent content, IEnumerable<string> sheets, string outDir)
    {
        string[] seasons = { "spring", "summer", "fall", "winter" };
        foreach (string sheet in sheets.SelectMany(s => s.StartsWith("spring_", StringComparison.OrdinalIgnoreCase) ? seasons.Select(n => n + s[6..]) : new[] { s }))
        {
            try { content.ExportTexturePng("Maps/" + sheet, Path.Combine(outDir, sheet + ".png")); }
            catch (Exception ex) { Console.WriteLine($"[AVISO] hoja {sheet}: {ex.Message}"); }
        }
    }

    /// <summary>Casilla = [hoja, índice, propiedades de casilla | null]; las propiedades por índice van en cada hoja.</summary>
    internal static void WriteJson(Map map, string path, ISet<string> sheets)
    {
        var sheetList = new List<object>();
        var sheetIndex = new Dictionary<TileSheet, int>();
        foreach (TileSheet s in map.TileSheets)
        {
            string image = Path.GetFileNameWithoutExtension(s.ImageSource.Replace('\\', '/').Split('/').Last());
            sheets.Add(image);
            var props = new Dictionary<string, Dictionary<string, string>>();
            for (int i = 0; i < s.TileCount; i++)
            {
                if (s.TileIndexProperties[i] is { Count: > 0 } p)
                    props[i.ToString()] = p.ToDictionary(k => k.Key, v => v.Value.ToString());
            }

            sheetIndex[s] = sheetList.Count;
            sheetList.Add(new { id = s.Id, image, cols = s.SheetSize.Width, rows = s.SheetSize.Height, props });
        }

        var layers = new Dictionary<string, object>();
        foreach (Layer l in map.Layers)
        {
            var cells = new object?[l.LayerWidth * l.LayerHeight];
            for (int y = 0; y < l.LayerHeight; y++)
            for (int x = 0; x < l.LayerWidth; x++)
            {
                Tile? t = l.Tiles[x, y];
                if (t == null) continue;
                Dictionary<string, string>? tp = t.Properties.Count == 0 ? null : t.Properties.ToDictionary(k => k.Key, v => v.Value.ToString());
                TileSheet ts = t is AnimatedTile a ? a.TileFrames[0].TileSheet : t.TileSheet;
                int ti = t is AnimatedTile b ? b.TileFrames[0].TileIndex : t.TileIndex;
                cells[y * l.LayerWidth + x] = tp == null ? new object[] { sheetIndex[ts], ti } : new object[] { sheetIndex[ts], ti, tp };
            }

            layers[l.Id] = cells;
        }

        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            width = map.Layers[0].LayerWidth,
            height = map.Layers[0].LayerHeight,
            props = map.Properties.ToDictionary(k => k.Key, v => v.Value.ToString()),
            sheets = sheetList,
            layers,
        }));
    }
}
