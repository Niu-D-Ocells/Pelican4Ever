using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Pelican4Ever.Core.World;
using xTile;
using xTile.Dimensions;
using xTile.Layers;
using xTile.ObjectModel;
using xTile.Tiles;

namespace Pelican4Ever.Framework
{
    public static class MapCloneHelper
    {
        private static readonly FieldInfo? TileIndexPropertiesCacheField = typeof(TileIndexPropertyAccessor)
            .GetField("m_cache", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly HashSet<int> BridgeBuildingsTileIndices = new()
        {
            183, 184, 185, 211, 212, 283, 284, 809
        };

        public static TileSheet? GetOutdoorsTileSheet(Map? map)
        {
            if (map == null) return null;
            return map.GetTileSheet("untitled tile sheet")
                ?? map.GetTileSheet("outdoors")
                ?? map.TileSheets.FirstOrDefault(ts => ts.ImageSource.Contains("outdoors", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Crea una copia profunda e independiente de un mapa xTile, asegurando que ninguna modificación
        /// posterior afecte al asset original almacenado en la caché de SMAPI o del juego.
        /// </summary>
        public static Map CloneMap(Map source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            Map target = new Map(source.Id)
            {
                Description = source.Description
            };

            foreach (var prop in source.Properties)
            {
                target.Properties[prop.Key] = prop.Value;
            }

            CopyTileSheets(source, target);

            foreach (var layer in source.Layers)
            {
                var newLayer = new Layer(layer.Id, target, layer.LayerSize, layer.TileSize)
                {
                    Description = layer.Description,
                    Visible = layer.Visible
                };

                foreach (var prop in layer.Properties)
                {
                    newLayer.Properties[prop.Key] = prop.Value;
                }

                for (int x = 0; x < layer.LayerWidth; x++)
                {
                    for (int y = 0; y < layer.LayerHeight; y++)
                    {
                        var t = layer.Tiles[x, y];
                        if (t != null)
                        {
                            newLayer.Tiles[x, y] = CloneTile(t, newLayer, target);
                        }
                    }
                }
                target.AddLayer(newLayer);
            }

            return target;
        }

        /// <summary>
        /// Genera el mapa determinista para un mapa puente (35×30) recortando el viewport visible (10, 0, 35, 30)
        /// de Maps/BusStop, limpiando el autobús averiado y arbustos centrales, sellando el perímetro y tallando
        /// los pasos activos este y oeste con sus warps declarativos (TASK-1202).
        /// </summary>
        public static Map CreateBridgeMap(Map busStopSource, PlazaLocation bridgeLoc)
        {
            if (busStopSource == null)
                throw new ArgumentNullException(nameof(busStopSource));
            if (bridgeLoc == null)
                throw new ArgumentNullException(nameof(bridgeLoc));

            int width = bridgeLoc.Width;   // 35
            int height = bridgeLoc.Height; // 30
            int srcX = 10;
            int srcY = 0;

            Map target = new Map(bridgeLoc.Name)
            {
                Description = $"Plaza Bridge ({bridgeLoc.Name})"
            };

            // 1. Conservar Outdoors = "T" y eliminar propiedades que no aplican a la plaza
            foreach (var prop in busStopSource.Properties)
            {
                if (!string.Equals(prop.Key, "Warp", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(prop.Key, "Doors", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(prop.Key, "NPCWarp", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(prop.Key, "ViewportClamp", StringComparison.OrdinalIgnoreCase)
                    && !prop.Key.EndsWith("_Objects", StringComparison.OrdinalIgnoreCase))
                {
                    target.Properties[prop.Key] = prop.Value;
                }
            }

            target.Properties["Outdoors"] = "T";

            // 2. Copiar TileSheets
            CopyTileSheets(busStopSource, target);
            TileSheet? outdoorsSheet = GetOutdoorsTileSheet(target) ?? target.TileSheets.FirstOrDefault();

            // 3. Recortar 35×30 desde (10, 0) y limpiar Action/TouchAction de todos los tiles
            Size tileSize = busStopSource.Layers.Count > 0 ? busStopSource.Layers[0].TileSize : new Size(64, 64);
            foreach (var layer in busStopSource.Layers)
            {
                var newLayer = new Layer(layer.Id, target, new Size(width, height), layer.TileSize)
                {
                    Description = layer.Description,
                    Visible = layer.Visible
                };

                foreach (var prop in layer.Properties)
                {
                    newLayer.Properties[prop.Key] = prop.Value;
                }

                for (int x = 0; x < width; x++)
                {
                    int sx = srcX + x;
                    if (sx < 0 || sx >= layer.LayerWidth)
                        continue;

                    for (int y = 0; y < height; y++)
                    {
                        int sy = srcY + y;
                        if (sy < 0 || sy >= layer.LayerHeight)
                            continue;

                        var t = layer.Tiles[sx, sy];
                        if (t != null)
                        {
                            Tile cloned = CloneTile(t, newLayer, target);
                            cloned.Properties.Remove("Action");
                            cloned.Properties.Remove("TouchAction");
                            newLayer.Tiles[x, y] = cloned;
                        }
                    }
                }

                target.AddLayer(newLayer);
            }

            Layer backLayer = EnsureLayer(target, "Back", width, height, tileSize);
            Layer bldLayer = EnsureLayer(target, "Buildings", width, height, tileSize);
            Layer frontLayer = EnsureLayer(target, "Front", width, height, tileSize);
            Layer alwaysFrontLayer = EnsureLayer(target, "AlwaysFront", width, height, tileSize);
            EnsureLayer(target, "Paths", width, height, tileSize);

            Layer? bld2Layer = target.GetLayer("Buildings2");
            Layer? alwaysFront2Layer = target.GetLayer("AlwaysFront2");
            Layer? alwaysFront3Layer = target.GetLayer("AlwaysFront3");

            // 4. Despejar únicamente la franja del autobús averiado y la máquina de billetes (x = 7..19, y = 6..11)
            // en las capas elevadas, dejando 100% enteros y sin cortar los cerezos laterales (x = 0..7 y x = 28..34).
            for (int x = 7; x <= 19; x++)
            {
                for (int y = 6; y <= 11; y++)
                {
                    bldLayer.Tiles[x, y] = null;
                    if (bld2Layer != null) bld2Layer.Tiles[x, y] = null;
                    frontLayer.Tiles[x, y] = null;
                    alwaysFrontLayer.Tiles[x, y] = null;
                    if (alwaysFront2Layer != null) alwaysFront2Layer.Tiles[x, y] = null;
                    if (alwaysFront3Layer != null) alwaysFront3Layer.Tiles[x, y] = null;
                }
            }

            // 5. Sustituir la carretera pavimentada de asfalto (y = 6..10) y la acera gris (x = 4..19, y = 11)
            // por terreno salvaje soleado vanilla, manteniendo intacto el camino de tierra inferior (y = 22..25).
            if (outdoorsSheet != null)
            {
                // Borde norte de la antigua carretera (y = 5): si hubiera algún tile de carretera/acera, reemplazarlo
                for (int x = 0; x < width; x++)
                {
                    int? idx5 = backLayer.Tiles[x, 5]?.TileIndex;
                    if (idx5 is >= 1025 and <= 1085)
                    {
                        var (wildIdx, wildType) = TerrainTileClassifier.GetWildTerrainTile(x, 5);
                        var wildTile = new StaticTile(backLayer, outdoorsSheet, BlendMode.Alpha, wildIdx);
                        wildTile.Properties["Type"] = wildType;
                        backLayer.Tiles[x, 5] = wildTile;
                    }
                }

                // Carretera pavimentada (y = 6..10, x = 0..34)
                for (int x = 0; x < width; x++)
                {
                    for (int y = 6; y <= 10; y++)
                    {
                        var (wildIdx, wildType) = TerrainTileClassifier.GetWildTerrainTile(x, y);
                        var wildTile = new StaticTile(backLayer, outdoorsSheet, BlendMode.Alpha, wildIdx);
                        wildTile.Properties["Type"] = wildType;
                        backLayer.Tiles[x, y] = wildTile;

                        int? bldIdx = bldLayer.Tiles[x, y]?.TileIndex;
                        if (bldIdx is >= 1025 and <= 1085)
                        {
                            bldLayer.Tiles[x, y] = null;
                        }
                    }
                }

                // Acera de losas grises de hormigón (y = 11, x = 4..19)
                for (int x = 4; x <= 19; x++)
                {
                    var (wildIdx, wildType) = TerrainTileClassifier.GetWildTerrainTile(x, 11);
                    var wildTile = new StaticTile(backLayer, outdoorsSheet, BlendMode.Alpha, wildIdx);
                    wildTile.Properties["Type"] = wildType;
                    backLayer.Tiles[x, 11] = wildTile;
                }
            }

            // 6. Sellar los bordes perimetrales salvo las aperturas de portales y pasos activos
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    bool isBorder = x == 0 || x == width - 1 || y == 0 || y == height - 1;
                    if (!isBorder)
                        continue;

                    bool isOpening =
                        // Portales Norte (x = 8..9 y x = 25..26 en y = 0)
                        ((x == 8 || x == 9 || x == 25 || x == 26) && y == 0)
                        // Portales Sur (x = 8..9 y x = 25..26 en y = height - 1)
                        || ((x == 8 || x == 9 || x == 25 || x == 26) && y == height - 1)
                        // Paso Oeste activo (x = 0, y = 22..25)
                        || (x == 0 && bridgeLoc.West != null && y >= bridgeLoc.West.FirstRow && y < bridgeLoc.West.FirstRow + bridgeLoc.West.RowCount)
                        // Paso Este activo (x = width - 1, y = 22..25)
                        || (x == width - 1 && bridgeLoc.East != null && y >= bridgeLoc.East.FirstRow && y < bridgeLoc.East.FirstRow + bridgeLoc.East.RowCount);

                    if (isOpening)
                        continue;

                    if (bldLayer.Tiles[x, y] != null)
                        bldLayer.Tiles[x, y].Properties["Passable"] = "F";

                    if (backLayer.Tiles[x, y] != null)
                        backLayer.Tiles[x, y].Properties["Passable"] = "F";
                }
            }

            // Remate con vallas verticales de madera en los extremos este/oeste (y = 22..25) solo en los bordes donde NO hay paso activo,
            // y saneado de objetos multi-casilla verticales (vallas, arbustos y árboles en los bordes del recorte 35x30)
            if (outdoorsSheet != null)
            {
                if (bridgeLoc.West == null)
                {
                    SetTileIfValid(frontLayer, outdoorsSheet, 0, 21, VerticalMultiTileClassifier.FenceVerticalTopTileIndex);
                    for (int y = 22; y <= 25; y++)
                    {
                        int vTile = VerticalMultiTileClassifier.GetVerticalFenceBodyTile(y, 22, 25);
                        SetTileIfValid(bldLayer, outdoorsSheet, 0, y, vTile);
                        SetPassableIfValid(bldLayer, 0, y, false);
                    }
                }

                if (bridgeLoc.East == null)
                {
                    SetTileIfValid(frontLayer, outdoorsSheet, width - 1, 21, VerticalMultiTileClassifier.FenceVerticalTopTileIndex);
                    for (int y = 22; y <= 25; y++)
                    {
                        int vTile = VerticalMultiTileClassifier.GetVerticalFenceBodyTile(y, 22, 25);
                        SetTileIfValid(bldLayer, outdoorsSheet, width - 1, y, vTile);
                        SetPassableIfValid(bldLayer, width - 1, y, false);
                    }
                }

                SanitizeBridgeMultiTileObjects(backLayer, bldLayer, frontLayer, alwaysFrontLayer, alwaysFront2Layer, alwaysFront3Layer, outdoorsSheet);
            }

            // 7. Asegurar transitabilidad de los pasos activos Oeste y Este en el camino de tierra vanilla (y = 22..25)
            // manteniendo intactas las copas de árboles y remates de vallas en Front y AlwaysFront.
            if (bridgeLoc.West is { } west)
            {
                for (int x = 0; x <= 5; x++)
                {
                    for (int y = west.FirstRow; y < west.FirstRow + west.RowCount; y++)
                    {
                        bldLayer.Tiles[x, y] = null;

                        if (backLayer.Tiles[x, y] != null)
                        {
                            ClearBlockingAndWaterProperties(backLayer.Tiles[x, y]);
                            if (!backLayer.Tiles[x, y].Properties.ContainsKey("Type"))
                            {
                                backLayer.Tiles[x, y].Properties["Type"] = "Dirt";
                            }
                        }
                    }
                }
            }

            if (bridgeLoc.East is { } east)
            {
                for (int x = width - 6; x < width; x++)
                {
                    for (int y = east.FirstRow; y < east.FirstRow + east.RowCount; y++)
                    {
                        bldLayer.Tiles[x, y] = null;

                        if (backLayer.Tiles[x, y] != null)
                        {
                            ClearBlockingAndWaterProperties(backLayer.Tiles[x, y]);
                            if (!backLayer.Tiles[x, y].Properties.ContainsKey("Type"))
                            {
                                backLayer.Tiles[x, y].Properties["Type"] = "Dirt";
                            }
                        }
                    }
                }
            }

            // 7c. Limpiar remates Front/AlwaysFront huérfanos sobre las columnas de borde de los
            // pasos activos (copas recortadas por el Crop de BusStop ensucian el corredor).
            if (outdoorsSheet != null)
            {
                if (bridgeLoc.West is { } westPassage)
                    ClearPassageEdgeCanopies(width, bridgeLoc, westPassage.FirstRow, westPassage.RowCount, leftMost: true, frontLayer, alwaysFrontLayer, alwaysFront2Layer, alwaysFront3Layer);
                if (bridgeLoc.East is { } eastPassage)
                    ClearPassageEdgeCanopies(width, bridgeLoc, eastPassage.FirstRow, eastPassage.RowCount, leftMost: false, frontLayer, alwaysFrontLayer, alwaysFront2Layer, alwaysFront3Layer);
            }

            // 8. Escribir map.Properties["Warp"] con los pasos declarativos (TASK-1202 / TASK-1401)
            string passageWarps = PlazaTopologyVerifier.BuildPassageWarpString(bridgeLoc);
            if (!string.IsNullOrEmpty(passageWarps))
            {
                target.Properties["Warp"] = passageWarps;
            }

            // 9. TASK-1501: Conectar la vagoneta en (4, 3) con la red nativa de vagonetas y mantener libre la llegada en (4, 4)
            if (bldLayer.Tiles[MinecartPlazaLogic.BridgeMinecartTileX, MinecartPlazaLogic.BridgeMinecartTileY] is Tile minecartTile)
            {
                minecartTile.Properties["Action"] = MinecartPlazaLogic.GetBridgeMinecartAction(bridgeLoc.Name);
            }
            if (bldLayer.Tiles[MinecartPlazaLogic.BridgeArrivalTileX, MinecartPlazaLogic.BridgeArrivalTileY] != null)
            {
                bldLayer.Tiles[MinecartPlazaLogic.BridgeArrivalTileX, MinecartPlazaLogic.BridgeArrivalTileY] = null;
            }
            ClearBlockingAndWaterProperties(backLayer.Tiles[MinecartPlazaLogic.BridgeArrivalTileX, MinecartPlazaLogic.BridgeArrivalTileY]);

            return target;
        }


        /// <summary>
        /// Limpia las copas/remates de Front y AlwaysFront sin base en las columnas de borde de
        /// un paso activo del puente (objetos multi-casilla recortados por el Crop de BusStop).
        /// </summary>
        private static void ClearPassageEdgeCanopies(
            int width,
            PlazaLocation bridgeLoc,
            int firstRow,
            int rowCount,
            bool leftMost,
            Layer frontLayer,
            Layer alwaysFrontLayer,
            Layer? alwaysFront2Layer,
            Layer? alwaysFront3Layer)
        {
            int col0 = leftMost ? 0 : width - 2;
            int col1 = leftMost ? 1 : width - 1;

            for (int x = col0; x <= col1; x++)
            {
                for (int y = firstRow - 1; y < firstRow + rowCount + 1; y++)
                {
                    if (y < 0 || y >= bridgeLoc.Height)
                        continue;

                    frontLayer.Tiles[x, y] = null;
                    alwaysFrontLayer.Tiles[x, y] = null;
                    if (alwaysFront2Layer != null) alwaysFront2Layer.Tiles[x, y] = null;
                    if (alwaysFront3Layer != null) alwaysFront3Layer.Tiles[x, y] = null;
                }
            }
        }

        /// <summary>
        /// Sanea los objetos multi-casilla verticales (vallas, arbustos y árboles) en los bordes del recorte 35×30
        /// de <c>Maps/BusStop</c> para que ninguna base en <c>y = 0</c> quede decapitada sin <c>y - 1</c> y ningún
        /// remate en <c>Front</c> quede huérfano o incompleto.
        /// </summary>
        private static void SanitizeBridgeMultiTileObjects(
            Layer backLayer,
            Layer bldLayer,
            Layer frontLayer,
            Layer alwaysFrontLayer,
            Layer? alwaysFront2Layer,
            Layer? alwaysFront3Layer,
            TileSheet outdoorsSheet)
        {
            // 1. Esquina superior izquierda (x = 0..2, y = 0..2): sustituir los troncos truncados cuya copa caía en y < 0
            // por un arbusto 3×3 completo (Front y=0: 13..15, Front y=1: 38..40, Buildings y=2: 63..65),
            // eliminando el árbol cortado en x = 3 (y = 0..2) para dejar hierba limpia y sin cortes.
            for (int x = 0; x <= 2; x++)
            {
                SetTileIfValid(bldLayer, outdoorsSheet, x, 0, 351);
                SetPassableIfValid(bldLayer, x, 0, false);
                SetTileIfValid(bldLayer, outdoorsSheet, x, 1, 351);
                SetPassableIfValid(bldLayer, x, 1, false);
                SetTileIfValid(bldLayer, outdoorsSheet, x, 2, 63 + x);
                SetPassableIfValid(bldLayer, x, 2, false);

                for (int y = 0; y <= 2; y++)
                {
                    SetPassableIfValid(backLayer, x, y, false);
                }

                SetTileIfValid(frontLayer, outdoorsSheet, x, 0, 13 + x);
                SetTileIfValid(frontLayer, outdoorsSheet, x, 1, 38 + x);
                frontLayer.Tiles[x, 2] = null;

                alwaysFrontLayer.Tiles[x, 0] = null;
            }

            // Quitar el árbol cortado en x = 3 (y = 0..2)
            SetTileIfValid(bldLayer, outdoorsSheet, 3, 0, 351);
            SetPassableIfValid(bldLayer, 3, 0, false);
            bldLayer.Tiles[3, 1] = null;
            bldLayer.Tiles[3, 2] = null;
            frontLayer.Tiles[3, 0] = null;
            frontLayer.Tiles[3, 1] = null;
            alwaysFrontLayer.Tiles[3, 0] = null;
            if (alwaysFront2Layer != null) alwaysFront2Layer.Tiles[3, 0] = null;
            if (alwaysFront3Layer != null) alwaysFront3Layer.Tiles[3, 0] = null;

            frontLayer.Tiles[4, 0] = null;
            alwaysFrontLayer.Tiles[4, 0] = null;

            // 2. Borde izquierdo (x = 0..3, y = 6..15): limpiar los parches y taludes de la antigua carretera
            // (AlwaysFront[0..2, 9..10], Buildings[0..2, 6..15] y Back[0..3, 11]) y el roble partido verticalmente
            // en srcX = 10 (AlwaysFront3[0..1, 9..12], Front[0..1, 13]) para que el cerezo rosa (x = 0..4, y = 5..11)
            // descanse limpiamente sobre la pradera.
            for (int x = 0; x <= 5; x++)
            {
                for (int y = 11; y <= 16; y++)
                {
                    var (wildIdx, wildType) = TerrainTileClassifier.GetWildTerrainTile(x, y);
                    var wildTile = new StaticTile(backLayer, outdoorsSheet, BlendMode.Alpha, wildIdx);
                    wildTile.Properties["Type"] = wildType;
                    if (x == 0) wildTile.Properties["Passable"] = "F";
                    backLayer.Tiles[x, y] = wildTile;
                }
            }
            for (int x = 0; x <= 2; x++)
            {
                for (int y = 6; y <= 15; y++)
                {
                    bldLayer.Tiles[x, y] = null;
                }
                alwaysFrontLayer.Tiles[x, 9] = null;
                alwaysFrontLayer.Tiles[x, 10] = null;
            }
            SetTileIfValid(backLayer, outdoorsSheet, 0, 16, 376);
            SetPassableIfValid(backLayer, 0, 16, false);
            SetTileIfValid(backLayer, outdoorsSheet, 1, 16, 376);
            SetTileIfValid(bldLayer, outdoorsSheet, 2, 16, 444);
            if (alwaysFront3Layer != null)
            {
                for (int x = 0; x <= 1; x++)
                {
                    for (int y = 9; y <= 12; y++)
                    {
                        alwaysFront3Layer.Tiles[x, y] = null;
                    }
                }
            }
            frontLayer.Tiles[0, 13] = null;
            frontLayer.Tiles[1, 13] = null;

            SetTileIfValid(frontLayer, outdoorsSheet, 1, 9, 118);
            SetTileIfValid(frontLayer, outdoorsSheet, 2, 9, 119);

            // 3. Valla norte (x = 10..17, y = 0..1): unificar en y = 1 (base en Buildings y=1, remate en Front y=0)
            // para eliminar los postes decapitados en y = 0 (donde no existe y = -1), conservando AlwaysFront[14..17, 0] (copa del árbol).
            for (int x = 10; x <= 17; x++)
            {
                SetTileIfValid(bldLayer, outdoorsSheet, x, 0, 351);
                SetPassableIfValid(bldLayer, x, 0, false);
                if (x <= 13)
                {
                    alwaysFrontLayer.Tiles[x, 0] = null;
                }

                var (baseIdx, topIdx) = VerticalMultiTileClassifier.GetHorizontalFencePair(x, 10, 17);
                SetTileIfValid(bldLayer, outdoorsSheet, x, 1, baseIdx);
                SetTileIfValid(frontLayer, outdoorsSheet, x, 0, topIdx);
            }

            // 4. Esquinas derechas (34, 0) y (34, 29): eliminar base de árbol decapitada en y = 0 y cuarto de arbusto huérfano en y = 29
            SetTileIfValid(bldLayer, outdoorsSheet, 34, 0, 353);
            SetPassableIfValid(bldLayer, 34, 0, false);
            frontLayer.Tiles[34, 29] = null;
            alwaysFrontLayer.Tiles[34, 29] = null;

            // 5. Valla horizontal inferior (y = 26, remates en Front y = 25): completar los remates 359 omitidos en BusStop
            // en x = 1 y x = 32 y normalizar la continuidad en x = 2.
            SetTileIfValid(frontLayer, outdoorsSheet, 1, 25, VerticalMultiTileClassifier.FenceMidTopTileIndex);
            SetTileIfValid(bldLayer, outdoorsSheet, 2, 26, VerticalMultiTileClassifier.FenceMidBaseTileIndex);
            SetTileIfValid(frontLayer, outdoorsSheet, 2, 25, VerticalMultiTileClassifier.FenceMidTopTileIndex);
            SetTileIfValid(frontLayer, outdoorsSheet, 32, 25, VerticalMultiTileClassifier.FenceMidTopTileIndex);

            // 6. Copas huérfanas en la fila 0 del borde norte: cualquier remate de Front/AlwaysFront
            // sin base en Buildings[x, 1] es un fragmento truncado por el recorte (se dibuja con su
            // mitad superior fuera del mapa). Se elimina para dejar el borde limpio.
            for (int x = 0; x <= 34; x++)
            {
                if (bldLayer.Tiles[x, 1] != null)
                    continue;

                bool orphanFront = frontLayer.Tiles[x, 0] != null || alwaysFrontLayer.Tiles[x, 0] != null
                    || (alwaysFront2Layer != null) || (alwaysFront3Layer != null);
                if (!orphanFront)
                    continue;

                frontLayer.Tiles[x, 0] = null;
                alwaysFrontLayer.Tiles[x, 0] = null;
                if (alwaysFront2Layer != null) alwaysFront2Layer.Tiles[x, 0] = null;
                if (alwaysFront3Layer != null) alwaysFront3Layer.Tiles[x, 0] = null;
            }

            // 7. Bases truncadas en la fila 0 del borde norte (troncos/coronas cuya fila superior
            // quedaría fuera del mapa y se dibujan cortadas): se sustituyen por arbusto completo
            // 351 no transitable y se limpian los restos superpuestos de Front/AlwaysFront. Los
            // portales norte (x = 8..9 y 25..26) deben quedar COMPLETAMENTE abiertos: sin ninguna
            // base ni have del recorte en fila 0, para que los warps a las plazas funcionen y se vean limpios.
            bool IsNorthPortalColumn(int x) => x is 8 or 9 or 25 or 26;
            foreach (int x in new[] { 8, 9, 24, 25, 26, 27, 29, 30, 31, 32 })
            {
                if (IsNorthPortalColumn(x))
                {
                    bldLayer.Tiles[x, 0] = null;
                }
                else
                {
                    SetTileIfValid(bldLayer, outdoorsSheet, x, 0, 351);
                    SetPassableIfValid(bldLayer, x, 0, false);
                }

                frontLayer.Tiles[x, 0] = null;
                alwaysFrontLayer.Tiles[x, 0] = null;
                if (alwaysFront2Layer != null) alwaysFront2Layer.Tiles[x, 0] = null;
                if (alwaysFront3Layer != null) alwaysFront3Layer.Tiles[x, 0] = null;
            }
        }

        public static void GetEntranceOpeningAndCorridor(
            AnnexSide side,
            int width,
            int height,
            out HashSet<(int X, int Y)> openingBorderTiles,
            out HashSet<(int X, int Y)> corridorTiles,
            TilePoint? customEntrance = null)
        {
            openingBorderTiles = new HashSet<(int X, int Y)>();
            corridorTiles = new HashSet<(int X, int Y)>();

            AnnexWarpPoints pts = AnnexEntrance.For(side, width, height, null, customEntrance);
            int ex = pts.ReturnExitTile.X;
            int ey = pts.ReturnExitTile.Y;

            switch (side)
            {
                case AnnexSide.North:
                    // Entrada por el borde Sur del anexo (y = height - 1)
                    int o1 = ex;
                    int o2 = (ex < width - 1) ? ex + 1 : ex - 1;
                    openingBorderTiles.Add((o1, height - 1));
                    openingBorderTiles.Add((o2, height - 1));
                    for (int y = Math.Max(1, height - 6); y < height; y++)
                    {
                        corridorTiles.Add((o1, y));
                        corridorTiles.Add((o2, y));
                    }
                    break;

                case AnnexSide.South:
                    // Entrada por el borde Norte del anexo (y = 0)
                    int so1 = ex;
                    int so2 = (ex < width - 1) ? ex + 1 : ex - 1;
                    openingBorderTiles.Add((so1, 0));
                    openingBorderTiles.Add((so2, 0));
                    for (int y = 0; y <= Math.Min(height - 2, 5); y++)
                    {
                        corridorTiles.Add((so1, y));
                        corridorTiles.Add((so2, y));
                    }
                    break;

                case AnnexSide.East:
                    // Entrada por el borde Oeste del anexo (x = 0)
                    int eo1 = ey;
                    int eo2 = (ey < height - 1) ? ey + 1 : ey - 1;
                    openingBorderTiles.Add((0, eo1));
                    openingBorderTiles.Add((0, eo2));
                    for (int x = 0; x <= Math.Min(width - 2, 5); x++)
                    {
                        corridorTiles.Add((x, eo1));
                        corridorTiles.Add((x, eo2));
                    }
                    break;
            }
        }

        private static void SetTileIfValid(Layer? layer, TileSheet? sheet, int x, int y, int tileIndex)
        {
            if (layer != null && sheet != null && x >= 0 && x < layer.LayerWidth && y >= 0 && y < layer.LayerHeight)
            {
                layer.Tiles[x, y] = new StaticTile(layer, sheet, BlendMode.Alpha, tileIndex);
            }
        }

        private static void SetPassableIfValid(Layer? layer, int x, int y, bool passable)
        {
            if (layer != null && x >= 0 && x < layer.LayerWidth && y >= 0 && y < layer.LayerHeight && layer.Tiles[x, y] != null)
            {
                layer.Tiles[x, y].Properties["Passable"] = passable ? "T" : "F";
            }
        }

        private static Layer EnsureLayer(Map map, string layerId, int width, int height, Size tileSize)
        {
            Layer? existing = map.GetLayer(layerId);
            if (existing != null)
                return existing;

            var created = new Layer(layerId, map, new Size(width, height), tileSize);
            map.AddLayer(created);
            return created;
        }

        internal static void CopyTileSheets(Map source, Map target)
        {
            foreach (var sheet in source.TileSheets)
                CopyTileSheet(sheet, target, sheet.Id);
        }

        internal static void CopyTileSheet(TileSheet sheet, Map target, string id)
        {
            var newSheet = new TileSheet(id, target, sheet.ImageSource, sheet.SheetSize, sheet.TileSize)
            {
                Margin = sheet.Margin,
                Spacing = sheet.Spacing,
                Description = sheet.Description
            };
            foreach (var prop in sheet.Properties)
            {
                newSheet.Properties[prop.Key] = prop.Value;
            }

            if (TileIndexPropertiesCacheField?.GetValue(sheet.TileIndexProperties) is System.Collections.IDictionary sourceCache)
            {
                foreach (System.Collections.DictionaryEntry entry in sourceCache)
                {
                    int tileIndex = (int)entry.Key;
                    if (entry.Value is IPropertyCollection propCol)
                    {
                        foreach (var p in propCol)
                        {
                            newSheet.TileIndexProperties[tileIndex][p.Key] = p.Value;
                        }
                    }
                }
            }

            target.AddTileSheet(newSheet);
        }

        private static Tile CloneTile(Tile t, Layer newLayer, Map target) => CloneTile(t, newLayer, s => target.GetTileSheet(s.Id));

        internal static Tile CloneTile(Tile t, Layer newLayer, Func<TileSheet, TileSheet> sheetFor)
        {
            if (t is StaticTile st)
            {
                var newTile = new StaticTile(newLayer, sheetFor(st.TileSheet), st.BlendMode, st.TileIndex);
                foreach (var p in st.Properties)
                {
                    newTile.Properties[p.Key] = p.Value;
                }
                return newTile;
            }
            if (t is AnimatedTile at)
            {
                var frames = new StaticTile[at.TileFrames.Length];
                for (int f = 0; f < at.TileFrames.Length; f++)
                {
                    var frame = at.TileFrames[f];
                    var frameSheet = sheetFor(frame.TileSheet);
                    frames[f] = new StaticTile(newLayer, frameSheet, frame.BlendMode, frame.TileIndex);
                }
                var newTile = new AnimatedTile(newLayer, frames, at.FrameInterval);
                foreach (var p in at.Properties)
                {
                    newTile.Properties[p.Key] = p.Value;
                }
                return newTile;
            }

            return t.Clone(newLayer);
        }

        internal static void StripVanillaWarpTileProperties(Tile tile)
        {
            if (tile.Properties.TryGetValue("TouchAction", out var touchVal))
            {
                string s = touchVal.ToString();
                if (s.StartsWith("Warp", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("LoadMap", StringComparison.OrdinalIgnoreCase))
                {
                    tile.Properties.Remove("TouchAction");
                }
            }

            if (tile.Properties.TryGetValue("Action", out var actionVal))
            {
                string s = actionVal.ToString();
                if (s.StartsWith("Warp", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("LoadMap", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("Enter", StringComparison.OrdinalIgnoreCase))
                {
                    tile.Properties.Remove("Action");
                }
            }
        }


        internal static bool HasWaterProperty(Tile tile)
        {
            return tile.Properties.ContainsKey("Water") || tile.TileIndexProperties.ContainsKey("Water");
        }

        private static void ClearBlockingAndWaterProperties(Tile tile)
        {
            tile.Properties.Remove("Passable");
            tile.Properties.Remove("Water");
            tile.Properties.Remove("NoSpawn");
        }

        /// <summary>
        /// Talla los dos pasos al este de Maps/Town (Este-Herrería y=81..82 y Este-Museo y=92..93)
        /// y añade los warps hacia Pelican4Ever_Bridge_4 y Pelican4Ever_Bridge_5 (ADR-0010, TASK-2406).
        /// </summary>
        public static void CarveTownEastGates(Map townMap)
        {
            if (townMap == null)
                throw new ArgumentNullException(nameof(townMap));

            Layer? backLayer = townMap.GetLayer("Back");
            if (backLayer == null)
                return;

            int width = backLayer.LayerWidth;
            int startX = 111;
            if (startX >= width)
                return;

            Layer? bldLayer = townMap.GetLayer("Buildings");
            Layer? bld2Layer = townMap.GetLayer("Buildings2");
            Layer? frontLayer = townMap.GetLayer("Front");
            Layer? alwaysFrontLayer = townMap.GetLayer("AlwaysFront");
            Layer? alwaysFront2Layer = townMap.GetLayer("AlwaysFront2");
            Layer? alwaysFront3Layer = townMap.GetLayer("AlwaysFront3");

            TileSheet? grassSheet = backLayer.Tiles[109, HostPlazaLayout.TownEastBlacksmithGateFirstRow]?.TileSheet
                ?? GetOutdoorsTileSheet(townMap)
                ?? townMap.TileSheets.FirstOrDefault();

            void CarveCorridor(int firstRow, int rowCount)
            {
                for (int y = firstRow; y < firstRow + rowCount; y++)
                {
                    if (y < 0 || y >= backLayer.LayerHeight)
                        continue;

                    for (int x = startX; x < width; x++)
                    {
                        if (grassSheet != null)
                        {
                            SetGrassTile(backLayer, grassSheet, x, y, 175);
                        }
                        if (bldLayer != null) bldLayer.Tiles[x, y] = null;
                        if (bld2Layer != null) bld2Layer.Tiles[x, y] = null;
                        if (frontLayer != null) frontLayer.Tiles[x, y] = null;
                        if (alwaysFrontLayer != null) alwaysFrontLayer.Tiles[x, y] = null;
                        if (alwaysFront2Layer != null) alwaysFront2Layer.Tiles[x, y] = null;
                        if (alwaysFront3Layer != null) alwaysFront3Layer.Tiles[x, y] = null;
                    }
                }
            }

            CarveCorridor(HostPlazaLayout.TownEastBlacksmithGateFirstRow, HostPlazaLayout.TownEastBlacksmithGateRowCount);
            CarveCorridor(HostPlazaLayout.TownEastMuseumGateFirstRow, HostPlazaLayout.TownEastMuseumGateRowCount);

            string existingWarp = townMap.Properties.TryGetValue("Warp", out var wp) ? wp?.ToString() ?? string.Empty : string.Empty;
            var additions = new List<string>();
            void AddWarp(int x, int y, string target, int tx, int ty)
            {
                string entry = $"{x} {y} {target} {tx} {ty}";
                if (!existingWarp.Contains(entry, StringComparison.OrdinalIgnoreCase))
                    additions.Add(entry);
            }

            AddWarp(width, HostPlazaLayout.TownEastBlacksmithGateFirstRow, HostPlazaLayout.BridgeName(4), 1, 23);
            AddWarp(width, HostPlazaLayout.TownEastBlacksmithGateFirstRow + 1, HostPlazaLayout.BridgeName(4), 1, 24);
            AddWarp(width, HostPlazaLayout.TownEastMuseumGateFirstRow, HostPlazaLayout.BridgeName(5), 1, 23);
            AddWarp(width, HostPlazaLayout.TownEastMuseumGateFirstRow + 1, HostPlazaLayout.BridgeName(5), 1, 24);

            if (additions.Count > 0)
            {
                townMap.Properties["Warp"] = string.IsNullOrWhiteSpace(existingWarp)
                    ? string.Join(" ", additions)
                    : $"{existingWarp.TrimEnd()} {string.Join(" ", additions)}";
            }

            // Retoques hechos en Tiled sobre Town_Pelican4Ever.tmx (traslado del gate noreste a y=66..67,
            // cierre de y=81..82 y corredor este del Museo y=92..93 sin muros invisibles).
            TileSheet? landscapeSheet = townMap.GetTileSheet("Landscape") ?? grassSheet;
            foreach (TownRetouch r in TownRetouches.All)
            {
                if (r.TileIndex is not { } tileIndex)
                {
                    Layer? layer = townMap.GetLayer(r.Layer);
                    if (layer != null && r.X >= 0 && r.X < layer.LayerWidth && r.Y >= 0 && r.Y < layer.LayerHeight)
                        layer.Tiles[r.X, r.Y] = null;
                    continue;
                }

                TileSheet? sheet = string.IsNullOrEmpty(r.TileSheetId)
                    ? landscapeSheet
                    : townMap.GetTileSheet(r.TileSheetId);
                if (sheet != null)
                    ApplyHandRetouchedTile(townMap, sheet, r.Layer, r.X, r.Y, tileIndex);
            }

            // Sellar en el borde este las casillas abiertas inmediatamente debajo del gate noreste (y=68..69)
            // para evitar salir del borde sin warp fuera de las filas 66..67.
            int eastEdgeX = width - 1;
            for (int y = HostPlazaLayout.TownEastBlacksmithGateFirstRow + HostPlazaLayout.TownEastBlacksmithGateRowCount;
                 y <= HostPlazaLayout.TownEastBlacksmithGateFirstRow + HostPlazaLayout.TownEastBlacksmithGateRowCount + 1;
                 y++)
            {
                if (y >= 0 && y < backLayer.LayerHeight && backLayer.Tiles[eastEdgeX, y] is { } edgeTile)
                    edgeTile.Properties["Passable"] = "F";
            }
        }

        internal static void ApplyHandRetouchedTile(Map map, TileSheet sheet, string layerName, int x, int y, int tileIndex)
        {
            Layer? layer = map.GetLayer(layerName);
            if (layer == null || x < 0 || x >= layer.LayerWidth || y < 0 || y >= layer.LayerHeight)
                return;

            // Como en Tiled: se cambia el gráfico y se conservan las propiedades de la casilla (p. ej. Type=Dirt, Passable=F)
            Tile? previous = layer.Tiles[x, y];
            var tile = new StaticTile(layer, sheet, BlendMode.Alpha, tileIndex);
            if (previous != null)
            {
                foreach (var property in previous.Properties)
                    tile.Properties[property.Key] = property.Value;
            }
            layer.Tiles[x, y] = tile;
        }

        private static void SetGrassTile(Layer backLayer, TileSheet outdoorsSheet, int x, int y, int tileIndex = TerrainTileClassifier.SunnyGrassTileIndex)
        {
            if (x >= 0 && x < backLayer.LayerWidth && y >= 0 && y < backLayer.LayerHeight)
            {
                var gt = new StaticTile(backLayer, outdoorsSheet, BlendMode.Alpha, tileIndex);
                gt.Properties["Type"] = "Grass";
                backLayer.Tiles[x, y] = gt;
            }
        }
    }
}
