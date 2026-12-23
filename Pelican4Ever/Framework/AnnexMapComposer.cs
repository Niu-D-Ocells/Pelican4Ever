using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Pelican4Ever.Core.World;
using Pelican4Ever.Modules;
using xTile;
using xTile.Dimensions;
using xTile.Layers;
using xTile.Tiles;

namespace Pelican4Ever.Framework
{
    /// <summary>
    /// Monta el mapa 40×32 de un anexo a partir de su plano <see cref="AnnexMosaic"/> (ADR-0009).
    /// Cada casilla copia la pila completa de capas de una casilla vanilla, así que un tronco conserva su copa y cada
    /// elemento sigue en su capa. El borde lo cierran acantilados, setos, vallas y agua del propio mosaico: este código
    /// no levanta muros invisibles.
    /// </summary>
    public static class AnnexMapComposer
    {
        private static readonly string[] LayerOrder =
        {
            "Back", "Back2", "Back3", "Buildings", "Buildings2", "Buildings3", "Paths",
            "Front", "Front2", "AlwaysFront", "AlwaysFront2", "AlwaysFront3"
        };

        private static readonly string[] RequiredLayers = { "Back", "Buildings", "Paths", "Front", "AlwaysFront" };

        /// <summary>Propiedades del mapa vanilla que no valen en el anexo porque apuntan a coordenadas de la granja completa.</summary>
        private static readonly HashSet<string> ExcludedMapProperties = new(StringComparer.OrdinalIgnoreCase)
        {
            "Warp", "SpouseAreaLocation", "GrandpaShrineLocation", "FarmHouseEntry", "ShippingBinLocation", "PetBowlLocation",
            "GreenhouseLocation", "WarpTotemEntry", "SpawnMountainFarmOreRect", "SpawnForestFarmForage", "FarmFishLocationOverride",
            "BrookSounds"
        };

        /// <param name="template">Tipo de anexo.</param>
        /// <param name="side">Lado de la residencia por el que se accede.</param>
        /// <param name="loadMap">Carga un mapa vanilla por su asset (<c>Maps/Farm</c>). No se modifica ninguno.</param>
        public static Map Compose(AnnexTemplate template, AnnexSide side, Func<string, Map> loadMap)
        {
            AnnexMosaic mosaic = AnnexMosaic.For(template.Id, side);
            AnnexWindowLayout layout = template.GetWindowLayoutForSide(side);
            Dictionary<string, Map> sources = mosaic.SourceMaps.ToDictionary(m => m, m => loadMap("Maps/" + m), StringComparer.Ordinal);
            Map baseMap = loadMap(template.SourceVanillaMap);

            var target = new Map($"Pelican4Ever_Annex_{template.Id}_{side}") { Description = $"Annex {template.DisplayName} ({side})" };
            SetMapProperties(target, baseMap, template, layout, mosaic);

            MapCloneHelper.CopyTileSheets(baseMap, target);
            foreach (Map source in sources.Values)
                AddMissingTileSheets(source, target);

            Size tileSize = baseMap.Layers[0].TileSize;
            foreach (string id in LayerOrder)
            {
                if (RequiredLayers.Contains(id) || sources.Values.Any(m => m.GetLayer(id) != null))
                    target.AddLayer(new Layer(id, target, new Size(AnnexMosaic.Width, AnnexMosaic.Height), tileSize));
            }

            CopyCells(mosaic, sources, target);
            foreach (AnnexMosaicTile tile in mosaic.Tiles)
            {
                Layer layer = target.GetLayer(tile.Layer);
                layer.Tiles[tile.X, tile.Y] = tile.Sheet == null
                    ? null
                    : new StaticTile(layer, FindSheet(target, tile.Sheet) ?? throw new InvalidOperationException($"Falta la hoja {tile.Sheet} en {target.Id}."), BlendMode.Alpha, tile.Index);
            }

            bool[,] reachable = CloseWaterAndPockets(target, AnnexEntrance.For(template, side).EntryTile);
            ProtectEntrance(target, side, layout);
            CleanPaths(target, layout, reachable);
            return target;
        }

        private static void SetMapProperties(Map target, Map baseMap, AnnexTemplate template, AnnexWindowLayout layout, AnnexMosaic mosaic)
        {
            foreach (var prop in baseMap.Properties)
            {
                if (!ExcludedMapProperties.Contains(prop.Key))
                    target.Properties[prop.Key] = prop.Value;
            }

            target.Properties["Outdoors"] = "T";
            target.Properties["SpouseAreaLocation"] = "2 2";
            target.Properties["GrandpaShrineLocation"] = "2 2";
            target.Properties["FarmHouseEntry"] = "20 15";
            target.Properties["ShippingBinLocation"] = "2 2";
            target.Properties["PetBowlLocation"] = "4 2";
            target.Properties["GreenhouseLocation"] = "10 10";

            if ((layout.MountainOreArea ?? template.Behavior.MountainOreArea) is { } oreArea)
                target.Properties["SpawnMountainFarmOreRect"] = oreArea.ToMapProperty();
            if (template.Behavior.ForestForage)
                target.Properties["SpawnForestFarmForage"] = "T";
            if (!string.IsNullOrWhiteSpace(template.FishLocationOverride))
                target.Properties["FarmFishLocationOverride"] = template.FishLocationOverride;
            foreach ((string key, string value) in mosaic.Properties)
                target.Properties[key] = value;
        }

        private static void CopyCells(AnnexMosaic mosaic, IReadOnlyDictionary<string, Map> sources, Map target)
        {
            // Las hojas se emparejan por imagen: cada mapa vanilla les pone su propio Id.
            var sheets = sources.Values.SelectMany(m => m.TileSheets).ToDictionary(s => s, s => FindSheet(target, ImageName(s))!);
            foreach (Layer layer in target.Layers)
            {
                for (int y = 0; y < AnnexMosaic.Height; y++)
                {
                    for (int x = 0; x < AnnexMosaic.Width; x++)
                    {
                        AnnexMosaicSource cell = mosaic[x, y];
                        Tile? tile = sources[cell.Map].GetLayer(layer.Id)?.Tiles[x + cell.OffsetX, y + cell.OffsetY];
                        if (tile == null)
                            continue;

                        Tile clone = MapCloneHelper.CloneTile(tile, layer, s => sheets[s]);
                        // Una misma hoja puede declarar propiedades por índice distintas en cada mapa: las que falten van en la casilla.
                        foreach (var prop in tile.TileIndexProperties)
                        {
                            if (!clone.TileIndexProperties.ContainsKey(prop.Key) && !clone.Properties.ContainsKey(prop.Key))
                                clone.Properties[prop.Key] = prop.Value;
                        }

                        MapCloneHelper.StripVanillaWarpTileProperties(clone);
                        layer.Tiles[x, y] = clone;
                    }
                }
            }
        }

        private static void AddMissingTileSheets(Map source, Map target)
        {
            foreach (TileSheet sheet in source.TileSheets)
            {
                if (FindSheet(target, ImageName(sheet)) == null)
                    MapCloneHelper.CopyTileSheet(sheet, target, target.GetTileSheet(sheet.Id) == null ? sheet.Id : "z_" + ImageName(sheet));
            }
        }

        private static string ImageName(TileSheet sheet) => Path.GetFileNameWithoutExtension(sheet.ImageSource.Replace('\\', '/'));

        private static TileSheet? FindSheet(Map map, string image)
        {
            return map.TileSheets.FirstOrDefault(s => string.Equals(ImageName(s), image, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Vanilla solo marca como intransitable parte de su agua; aquí se completa sin tocar los puentes. Los claros de detrás
        /// del decorado, a los que nunca se llega, se cierran para que no brote ni se construya nada en ellos.
        /// </summary>
        private static bool[,] CloseWaterAndPockets(Map map, TilePoint entry)
        {
            Layer back = map.GetLayer("Back");
            Layer buildings = map.GetLayer("Buildings");
            bool[,] passable = AnnexReviewModule.BuildPassableGrid(map);
            for (int x = 0; x < AnnexMosaic.Width; x++)
            {
                for (int y = 0; y < AnnexMosaic.Height; y++)
                {
                    if (passable[x, y] && buildings.Tiles[x, y] == null && MapCloneHelper.HasWaterProperty(back.Tiles[x, y]))
                    {
                        back.Tiles[x, y].Properties["Passable"] = "F";
                        passable[x, y] = false;
                    }
                }
            }

            bool[,] reachable = AnnexValidationLogic.Reachable(passable, entry);
            for (int x = 0; x < AnnexMosaic.Width; x++)
            {
                for (int y = 0; y < AnnexMosaic.Height; y++)
                {
                    if (passable[x, y] && !reachable[x, y])
                        back.Tiles[x, y].Properties["Passable"] = "F";
                }
            }

            return reachable;
        }

        /// <summary>La boca y su corredor no admiten edificios ni brotes.</summary>
        private static void ProtectEntrance(Map map, AnnexSide side, AnnexWindowLayout layout)
        {
            MapCloneHelper.GetEntranceOpeningAndCorridor(side, AnnexMosaic.Width, AnnexMosaic.Height, out var opening, out var corridor, layout.EntranceTile);
            Layer back = map.GetLayer("Back");
            foreach ((int x, int y) in opening.Union(corridor))
            {
                back.Tiles[x, y].Properties["Buildable"] = "F";
                back.Tiles[x, y].Properties["NoSpawn"] = "All";
            }
        }

        /// <summary>
        /// La capa Paths siembra árboles, maleza, arbustos y tocones al cargar. Solo se conservan los marcadores que caben enteros
        /// en suelo alcanzable; los tocones renovables van exactamente donde los declara la plantilla.
        /// </summary>
        private static void CleanPaths(Map map, AnnexWindowLayout layout, bool[,] reachable)
        {
            Layer paths = map.GetLayer("Paths");
            Layer back = map.GetLayer("Back");
            for (int x = 0; x < AnnexMosaic.Width; x++)
            {
                for (int y = 0; y < AnnexMosaic.Height; y++)
                {
                    if (paths.Tiles[x, y] is not { } marker)
                        continue;

                    (int width, int height) = marker.TileIndex switch
                    {
                        19 or 20 or 21 => (2, 2),   // roca, tronco y tocón grandes
                        24 => (3, 1),               // arbustos grande y mediano
                        25 => (2, 1),
                        _ => (1, 1)
                    };
                    bool fits = !(marker.TileIndex == 21 && layout.RenewableStumpTiles != null);
                    for (int i = x; fits && i < x + width; i++)
                    {
                        for (int j = y; fits && j < y + height; j++)
                            fits = i < AnnexMosaic.Width && j < AnnexMosaic.Height && reachable[i, j] && !back.Tiles[i, j].Properties.ContainsKey("NoSpawn");
                    }

                    if (!fits)
                        paths.Tiles[x, y] = null;
                }
            }

            foreach (TilePoint stump in layout.RenewableStumpTiles ?? Array.Empty<TilePoint>())
                paths.Tiles[stump.X, stump.Y] = new StaticTile(paths, FindSheet(map, "paths"), BlendMode.Alpha, 21);
        }
    }
}
