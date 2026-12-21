using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.Economy;
using Pelican4Ever.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.GameData.Buildings;
using xTile;
using xTile.Dimensions;
using xTile.Layers;
using xTile.Tiles;
using Rect = Microsoft.Xna.Framework.Rectangle;

namespace Pelican4Ever.Modules
{
    public sealed partial class CommunityMarketModule
    {
        private const string MarketStallSheetKey = MarketStallPlacementLogic.TextureAssetPrefix + "Sheet";
        private const string TownStallTileSheetId = "z_Pelican4Ever_MarketStall";
        private const string TownStallTileSheetAssetPrefix = "Maps/z_Pelican4Ever_MarketStall_";
        private const string TownLightSourceId = "Pelican4Ever_MarketStall_Town";
        private const string BuildingLightSourcePrefix = "Pelican4Ever_MarketStall_Bld_";

        private static Texture2D? cachedStockOverlay;
        private static Texture2D? cachedGlowOverlay;
        private static string? lastAppliedTownSeason;

        private static int lastSeenActiveListingCount;
        private static bool hasUnseenMarketNotice;

        private void RegisterAssets(ModContext ctx)
        {
            ctx.Helper.Events.Content.AssetRequested += OnAssetRequested;
            ctx.Helper.Events.Display.RenderedWorld += OnRenderedWorld;
            ctx.Helper.Events.Player.Warped += (_, _) => EnsureMarketNightLights();
            ctx.Helper.Events.GameLoop.TimeChanged += (_, _) => EnsureMarketNightLights();
            ctx.Helper.Events.GameLoop.DayStarted += (_, _) => EnsureTownStallSeasonSynced();
            ctx.Helper.Events.GameLoop.SaveLoaded += (_, _) =>
            {
                InvalidateCachedTextures();
                lastAppliedTownSeason = null;
                ctx.Helper.GameContent.InvalidateCache("Data/Buildings");
                EnsureTownStallSeasonSynced(forceReload: true);
                EnsureMarketNightLights();
            };
            ctx.Helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
            {
                InvalidateCachedTextures();
                lastAppliedTownSeason = null;
                lastSeenActiveListingCount = 0;
                hasUnseenMarketNotice = false;
            };

            ctx.Patch(
                "GameLocation.performAction.MarketStall",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(GameLocation), nameof(GameLocation.performAction),
                    new[] { typeof(string[]), typeof(Farmer), typeof(Location) }),
                prefix: new HarmonyMethod(typeof(CommunityMarketModule), nameof(Prefix_Location_PerformAction)));

            ctx.Patch(
                "GameLocation.draw.MarketStallOverlays",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(GameLocation), nameof(GameLocation.draw),
                    new[] { typeof(SpriteBatch) }),
                postfix: new HarmonyMethod(typeof(CommunityMarketModule), nameof(Postfix_Location_Draw)));
        }

        private static void InvalidateCachedTextures()
        {
            cachedStockOverlay = null;
            cachedGlowOverlay = null;
        }

        private static void EnsureTownStallSeasonSynced(bool forceReload = false)
        {
            if (context == null)
                return;

            string season = MarketStallPlacementLogic.NormalizeSeasonKey(Game1.currentSeason);
            if (!forceReload && string.Equals(lastAppliedTownSeason, season, StringComparison.OrdinalIgnoreCase))
                return;

            lastAppliedTownSeason = season;
            context.Helper.GameContent.InvalidateCache("Maps/Town");

            try
            {
                if (Game1.getLocationFromName(MarketStallPlacementLogic.TownLocationName) is GameLocation town)
                    town.reloadMap();
            }
            catch (Exception ex)
            {
                context.Monitor.Log($"[CommunityMarket] No se pudo recargar el mapa de Town para el puesto estacional ({season}): {ex.Message}", LogLevel.Warn);
            }
        }

        private static void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
        {
            if (e.NameWithoutLocale.IsEquivalentTo(MarketStallSheetKey))
            {
                e.LoadFromModFile<Texture2D>("assets/market/market_stall_sheet.png", AssetLoadPriority.Medium);
                return;
            }

            if (e.NameWithoutLocale.IsEquivalentTo(MarketStallPlacementLogic.StockOverlayAssetKey))
            {
                e.LoadFromModFile<Texture2D>("assets/market/market_stall_stock_overlay.png", AssetLoadPriority.Medium);
                return;
            }

            if (e.NameWithoutLocale.IsEquivalentTo(MarketStallPlacementLogic.GlowOverlayAssetKey))
            {
                e.LoadFromModFile<Texture2D>("assets/market/market_stall_glow.png", AssetLoadPriority.Medium);
                return;
            }

            foreach (string season in new[] { "spring", "summer", "fall", "winter" })
            {
                if (e.NameWithoutLocale.IsEquivalentTo(MarketStallPlacementLogic.TextureAssetPrefix + season)
                    || e.NameWithoutLocale.IsEquivalentTo(TownStallTileSheetAssetPrefix + season))
                {
                    string file = $"assets/market/market_stall_{season}.png";
                    e.LoadFromModFile<Texture2D>(file, AssetLoadPriority.Medium);
                    return;
                }
            }

            if (e.NameWithoutLocale.IsEquivalentTo("Data/Buildings"))
            {
                e.Edit(asset =>
                {
                    var data = asset.AsDictionary<string, BuildingData>().Data;
                    data[MarketStallPlacementLogic.BuildingId] = BuildMarketStallBuildingData();
                }, AssetEditPriority.Default);
                return;
            }

            // Edición incondicional de Maps/Town (independiente de FarmSlotCount):
            // integra el puesto como tiles reales en Front (alero y=66..67) y Buildings (huella sólida y=68..69)
            // para colisión y orden Y 100% nativos de Stardew Valley.
            if (e.NameWithoutLocale.IsEquivalentTo("Maps/Town"))
            {
                e.Edit(asset => ApplyTownMarketStall(asset.AsMap().Data), AssetEditPriority.Late);
            }
        }

        private static BuildingData BuildMarketStallBuildingData()
        {
            var cfg = context?.Config;
            int buildDays = cfg?.MarketStallBuildDays ?? MarketStallPlacementLogic.DefaultBuildDays;
            int buildCost = cfg?.MarketStallBuildCostGold ?? MarketStallPlacementLogic.DefaultBuildCostGold;
            int buildWood = cfg?.MarketStallBuildWood ?? MarketStallPlacementLogic.DefaultBuildWood;
            int buildStone = cfg?.MarketStallBuildStone ?? MarketStallPlacementLogic.DefaultBuildStone;

            var materials = new List<BuildingMaterial>();
            if (buildWood > 0)
                materials.Add(new BuildingMaterial { ItemId = "(O)388", Amount = buildWood });
            if (buildStone > 0)
                materials.Add(new BuildingMaterial { ItemId = "(O)390", Amount = buildStone });

            var actionTiles = new List<BuildingActionTile>(MarketStallPlacementLogic.FootprintWidth);
            int frontRelY = MarketStallPlacementLogic.FootprintHeight - 1;
            for (int rx = 0; rx < MarketStallPlacementLogic.FootprintWidth; rx++)
            {
                actionTiles.Add(new BuildingActionTile
                {
                    Id = $"Pelican4Ever_MarketStall_Action_{rx}",
                    Tile = new Point(rx, frontRelY),
                    Action = MarketStallPlacementLogic.ActionId
                });
            }

            return new BuildingData
            {
                Name = I18n.Get("market.stall.name"),
                NameForGeneralType = I18n.Get("market.stall.name"),
                Description = I18n.Get("market.stall.description"),
                Texture = MarketStallSheetKey,
                SourceRect = new Rect(0, 0, MarketStallPlacementLogic.SpriteWidthPx, MarketStallPlacementLogic.SpriteHeightPx),
                SeasonOffset = new Point(MarketStallPlacementLogic.SpriteWidthPx, 0),
                Size = new Point(MarketStallPlacementLogic.FootprintWidth, MarketStallPlacementLogic.FootprintHeight),
                DrawShadow = true,
                FadeWhenBehind = true,
                AllowsFlooringUnderneath = true,
                Builder = "Robin",
                BuildDays = buildDays,
                BuildCost = buildCost,
                BuildMaterials = materials,
                DefaultAction = MarketStallPlacementLogic.ActionId,
                ActionTiles = actionTiles,
                BuildMenuDrawOffset = new Point(0, 8),
                Metadata = new Dictionary<string, string>
                {
                    ["Pelican4Ever.MarketStall"] = "true"
                }
            };
        }

        private static void ApplyTownMarketStall(Map townMap)
        {
            Layer? buildings = townMap.GetLayer("Buildings");
            Layer? front = townMap.GetLayer("Front");
            Layer? alwaysFront = townMap.GetLayer("AlwaysFront");
            if (buildings == null || front == null)
                return;

            string season = MarketStallPlacementLogic.NormalizeSeasonKey(Game1.currentSeason);
            string imageSource = TownStallTileSheetAssetPrefix + season;

            TileSheet? stallSheet = townMap.GetTileSheet(TownStallTileSheetId);
            if (stallSheet == null)
            {
                stallSheet = new TileSheet(
                    TownStallTileSheetId,
                    townMap,
                    imageSource,
                    new Size(MarketStallPlacementLogic.FootprintWidth, MarketStallPlacementLogic.SpriteHeightPx / 16),
                    new Size(16, 16));
                townMap.AddTileSheet(stallSheet);
            }
            else if (!string.Equals(stallSheet.ImageSource, imageSource, StringComparison.OrdinalIgnoreCase))
            {
                stallSheet.ImageSource = imageSource;
            }

            // 1. Limpiar basura vanilla (lata Town:47 en (63,68)) y cualquier tile previo en la zona del alero
            var (drawX, drawY) = MarketStallPlacementLogic.GetSpriteTopLeftTile(
                MarketStallPlacementLogic.TownStallTileX,
                MarketStallPlacementLogic.TownStallTileY);
            int spriteRows = MarketStallPlacementLogic.SpriteHeightPx / 16; // 4 filas (0..3)
            int cols = MarketStallPlacementLogic.FootprintWidth;            // 3 columnas (0..2)

            if (InBounds(buildings, MarketStallPlacementLogic.TownLitterTileX, MarketStallPlacementLogic.TownLitterTileY))
                buildings.Tiles[MarketStallPlacementLogic.TownLitterTileX, MarketStallPlacementLogic.TownLitterTileY] = null;

            for (int r = 0; r < spriteRows; r++)
            {
                int ty = drawY + r;
                for (int c = 0; c < cols; c++)
                {
                    int tx = drawX + c;
                    if (alwaysFront != null && InBounds(alwaysFront, tx, ty))
                        alwaysFront.Tiles[tx, ty] = null;
                }
            }

            // 2. Filas superiores del sprite (0..1 -> y=66..67) en Front: el jugador pasa por detrás del alero.
            //    Filas inferiores (2..3 -> y=68..69) en Buildings SIN propiedad "Passable":
            //    IMPORTANTE en Stardew 1.6: la mera existencia de la clave "Passable" (incluso "F")
            //    en Tile.Properties hace la casilla TRANSITABLE en GameLocation.isCollidingPosition.
            int frontRelY = MarketStallPlacementLogic.FootprintHeight - 1;
            for (int r = 0; r < spriteRows; r++)
            {
                int ty = drawY + r;
                bool isFootprint = r >= 2;
                Layer targetLayer = isFootprint ? buildings : front;

                for (int c = 0; c < cols; c++)
                {
                    int tx = drawX + c;
                    if (!InBounds(targetLayer, tx, ty))
                        continue;

                    int tileIndex = r * cols + c;
                    var tile = new StaticTile(targetLayer, stallSheet, BlendMode.Alpha, tileIndex);
                    tile.Properties.Remove("Passable");

                    if (isFootprint)
                    {
                        // Limpiar Front en la huella para que no se solape nada encima del mostrador
                        if (InBounds(front, tx, ty))
                            front.Tiles[tx, ty] = null;

                        if (r - 2 == frontRelY)
                            tile.Properties["Action"] = MarketStallPlacementLogic.ActionId;
                    }

                    targetLayer.Tiles[tx, ty] = tile;
                }
            }
        }

        private static bool InBounds(Layer layer, int x, int y) =>
            x >= 0 && x < layer.LayerWidth && y >= 0 && y < layer.LayerHeight;

        public static bool Prefix_Location_PerformAction(
            GameLocation __instance,
            string[] action,
            Farmer who,
            Location tileLocation,
            ref bool __result)
        {
            _ = __instance;
            _ = tileLocation;

            if (context == null || who == null || !who.IsLocalPlayer || action == null || action.Length == 0)
                return true;

            if (!MarketStallPlacementLogic.IsMarketAction(action[0]))
                return true;

            OpenMarketMenu();
            __result = true;
            return false;
        }

        /// <summary>
        /// Dibuja el overlay de mercancía y el brillo del farol dentro del pase <c>FrontToBack</c> del mundo,
        /// respetando el orden Y nativo respecto a jugadores y NPCs.
        /// </summary>
        public static void Postfix_Location_Draw(GameLocation __instance, SpriteBatch b)
        {
            try
            {
                if (!Context.IsWorldReady || context == null || __instance == null || Game1.isFestival() || !ReferenceEquals(__instance, Game1.currentLocation))
                    return;

                bool hasActiveStock = HasAnyActiveListings();
                bool showLantern = MarketStallPlacementLogic.ShouldShowNightLantern(Game1.timeOfDay);
                if (!hasActiveStock && !showLantern)
                    return;

                if (string.Equals(__instance.NameOrUniqueName, MarketStallPlacementLogic.TownLocationName, StringComparison.OrdinalIgnoreCase))
                {
                    var (dx, dy) = MarketStallPlacementLogic.GetSpriteTopLeftTile(
                        MarketStallPlacementLogic.TownStallTileX,
                        MarketStallPlacementLogic.TownStallTileY);
                    Vector2 worldTopLeft = new(dx * 64f, dy * 64f);
                    float baseDepth = ((MarketStallPlacementLogic.TownStallTileY + MarketStallPlacementLogic.FootprintHeight) * 64f) / 10000f;
                    DrawStallWorldOverlays(b, worldTopLeft, baseDepth, hasActiveStock, showLantern);
                }

                if (__instance.buildings != null && __instance.buildings.Count > 0)
                {
                    foreach (Building building in __instance.buildings)
                    {
                        if (building == null
                            || !string.Equals(building.buildingType.Value, MarketStallPlacementLogic.BuildingId, StringComparison.Ordinal)
                            || building.daysOfConstructionLeft.Value > 0)
                            continue;

                        var (dx, dy) = MarketStallPlacementLogic.GetSpriteTopLeftTile(building.tileX.Value, building.tileY.Value);
                        Vector2 worldTopLeft = new(dx * 64f, dy * 64f);
                        float baseDepth = ((building.tileY.Value + MarketStallPlacementLogic.FootprintHeight) * 64f) / 10000f;
                        DrawStallWorldOverlays(b, worldTopLeft, baseDepth, hasActiveStock, showLantern);
                    }
                }
            }
            catch
            {
                // Nunca interrumpir el dibujado del mundo por un overlay cosmético.
            }
        }

        private static void OnRenderedWorld(object? sender, RenderedWorldEventArgs e)
        {
            if (!Context.IsWorldReady || context == null || Game1.currentLocation == null || Game1.isFestival())
                return;

            if (!ShouldShowMarketNotice())
                return;

            GameLocation loc = Game1.currentLocation;

            if (string.Equals(loc.NameOrUniqueName, MarketStallPlacementLogic.TownLocationName, StringComparison.OrdinalIgnoreCase))
            {
                var (dx, dy) = MarketStallPlacementLogic.GetSpriteTopLeftTile(
                    MarketStallPlacementLogic.TownStallTileX,
                    MarketStallPlacementLogic.TownStallTileY);
                DrawMarketNoticeBubble(e.SpriteBatch, new Vector2(dx * 64f, dy * 64f));
            }

            if (loc.buildings != null && loc.buildings.Count > 0)
            {
                foreach (Building building in loc.buildings)
                {
                    if (building == null
                        || !string.Equals(building.buildingType.Value, MarketStallPlacementLogic.BuildingId, StringComparison.Ordinal)
                        || building.daysOfConstructionLeft.Value > 0)
                        continue;

                    var (dx, dy) = MarketStallPlacementLogic.GetSpriteTopLeftTile(building.tileX.Value, building.tileY.Value);
                    DrawMarketNoticeBubble(e.SpriteBatch, new Vector2(dx * 64f, dy * 64f));
                }
            }
        }

        private static void DrawStallWorldOverlays(
            SpriteBatch b,
            Vector2 worldTopLeft,
            float baseDepth,
            bool hasActiveStock,
            bool showLantern)
        {
            Vector2 localPos = Game1.GlobalToLocal(Game1.viewport, worldTopLeft);

            if (hasActiveStock && GetStockOverlayTexture() is Texture2D stock)
            {
                b.Draw(
                    stock,
                    localPos,
                    new Rect(0, 0, MarketStallPlacementLogic.SpriteWidthPx, MarketStallPlacementLogic.SpriteHeightPx),
                    Color.White,
                    0f,
                    Vector2.Zero,
                    4f,
                    SpriteEffects.None,
                    baseDepth + 1E-05f);
            }

            if (showLantern && GetGlowOverlayTexture() is Texture2D glow)
            {
                b.Draw(
                    glow,
                    localPos,
                    new Rect(0, 0, MarketStallPlacementLogic.SpriteWidthPx, MarketStallPlacementLogic.SpriteHeightPx),
                    Color.White,
                    0f,
                    Vector2.Zero,
                    4f,
                    SpriteEffects.None,
                    baseDepth + 2E-05f);
            }
        }

        private static void DrawMarketNoticeBubble(SpriteBatch b, Vector2 worldTopLeft)
        {
            float bounce = 4f * (float)Math.Round(Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250.0), 2);
            Vector2 bubblePos = Game1.GlobalToLocal(
                Game1.viewport,
                new Vector2(worldTopLeft.X + 76f, worldTopLeft.Y - 46f + bounce));

            b.Draw(
                Game1.mouseCursors,
                bubblePos,
                new Rect(141, 465, 20, 24),
                Color.White * 0.9f,
                0f,
                Vector2.Zero,
                3.2f,
                SpriteEffects.None,
                0.98f);

            b.Draw(
                Game1.mouseCursors,
                bubblePos + new Vector2(18f, 16f),
                new Rect(193, 373, 9, 10),
                Color.White,
                0f,
                Vector2.Zero,
                3.2f,
                SpriteEffects.None,
                0.99f);
        }

        private static Texture2D? GetStockOverlayTexture()
        {
            if (cachedStockOverlay != null && !cachedStockOverlay.IsDisposed)
                return cachedStockOverlay;
            try
            {
                cachedStockOverlay = context?.Helper.GameContent.Load<Texture2D>(MarketStallPlacementLogic.StockOverlayAssetKey);
                return cachedStockOverlay;
            }
            catch
            {
                return null;
            }
        }

        private static Texture2D? GetGlowOverlayTexture()
        {
            if (cachedGlowOverlay != null && !cachedGlowOverlay.IsDisposed)
                return cachedGlowOverlay;
            try
            {
                cachedGlowOverlay = context?.Helper.GameContent.Load<Texture2D>(MarketStallPlacementLogic.GlowOverlayAssetKey);
                return cachedGlowOverlay;
            }
            catch
            {
                return null;
            }
        }

        private static bool HasAnyActiveListings() =>
            context != null && context.WorldState.MarketListings.Any(l => l.IsReserved && !l.IsSold);

        private static bool ShouldShowMarketNotice() =>
            hasUnseenMarketNotice || GetPendingMarketGoldForLocalPlayer() > 0;

        internal static void MarkMarketNoticeSeen()
        {
            hasUnseenMarketNotice = false;
            lastSeenActiveListingCount = context?.WorldState.MarketListings.Count(l => l.IsReserved && !l.IsSold && l.SellerId != Game1.player.UniqueMultiplayerID) ?? 0;
        }

        internal static void UpdateUnseenListingNotice()
        {
            if (context == null || !Context.IsWorldReady)
                return;

            int activeFromOthers = context.WorldState.MarketListings.Count(l => l.IsReserved && !l.IsSold && l.SellerId != Game1.player.UniqueMultiplayerID);
            if (activeFromOthers > lastSeenActiveListingCount)
                hasUnseenMarketNotice = true;
            lastSeenActiveListingCount = activeFromOthers;
        }

        private static void EnsureMarketNightLights()
        {
            if (!Context.IsWorldReady || Game1.currentLocation == null)
                return;

            GameLocation loc = Game1.currentLocation;
            bool shouldLight = MarketStallPlacementLogic.ShouldShowNightLantern(Game1.timeOfDay);

            var staleKeys = Game1.currentLightSources.Keys
                .Where(k => k.Equals(TownLightSourceId, StringComparison.Ordinal)
                    || k.StartsWith(BuildingLightSourcePrefix, StringComparison.Ordinal))
                .ToList();
            foreach (string key in staleKeys)
                Game1.currentLightSources.Remove(key);

            if (!shouldLight || Game1.isFestival())
                return;

            if (string.Equals(loc.NameOrUniqueName, MarketStallPlacementLogic.TownLocationName, StringComparison.OrdinalIgnoreCase))
            {
                var (dx, dy) = MarketStallPlacementLogic.GetSpriteTopLeftTile(
                    MarketStallPlacementLogic.TownStallTileX,
                    MarketStallPlacementLogic.TownStallTileY);
                Vector2 lanternWorldPos = new(dx * 64f + 44.5f * 4f, dy * 64f + 30.5f * 4f);
                Game1.currentLightSources[TownLightSourceId] = new LightSource(
                    TownLightSourceId,
                    LightSource.lantern,
                    lanternWorldPos,
                    2.2f,
                    LightSource.LightContext.None,
                    0L,
                    loc.NameOrUniqueName);
            }

            if (loc.buildings != null)
            {
                foreach (Building building in loc.buildings)
                {
                    if (building == null
                        || !string.Equals(building.buildingType.Value, MarketStallPlacementLogic.BuildingId, StringComparison.Ordinal)
                        || building.daysOfConstructionLeft.Value > 0)
                        continue;

                    var (dx, dy) = MarketStallPlacementLogic.GetSpriteTopLeftTile(building.tileX.Value, building.tileY.Value);
                    Vector2 lanternWorldPos = new(dx * 64f + 44.5f * 4f, dy * 64f + 30.5f * 4f);
                    string id = $"{BuildingLightSourcePrefix}{building.tileX.Value}_{building.tileY.Value}";
                    Game1.currentLightSources[id] = new LightSource(
                        id,
                        LightSource.lantern,
                        lanternWorldPos,
                        2.2f,
                        LightSource.LightContext.None,
                        0L,
                        loc.NameOrUniqueName);
                }
            }
        }
    }
}
