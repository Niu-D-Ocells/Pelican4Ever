using System;
using System.Collections.Generic;

namespace Pelican4Ever.Core.Economy
{
    /// <summary>
    /// Constantes y reglas puras de colocación, apariencia y acción para el Puesto del Mercado Vecinal (3×2).
    /// </summary>
    public static class MarketStallPlacementLogic
    {
        public const string BuildingId = "Pelican4Ever_MarketStall";
        public const string ActionId = "Pelican4Ever_Market";
        public const string TownLocationName = "Town";

        public const string TextureAssetPrefix = "Mods/Pelican4Ever.SVRTMP/MarketStall_";
        public const string StockOverlayAssetKey = "Mods/Pelican4Ever.SVRTMP/MarketStall_StockOverlay";
        public const string GlowOverlayAssetKey = "Mods/Pelican4Ever.SVRTMP/MarketStall_Glow";

        public const int FootprintWidth = 3;
        public const int FootprintHeight = 2;
        public const int SpriteWidthPx = 48;
        public const int SpriteHeightPx = 64;

        public const int DefaultBuildDays = 2;
        public const int DefaultBuildCostGold = 500;
        public const int DefaultBuildWood = 100;
        public const int DefaultBuildStone = 25;

        /// <summary>
        /// Zona reservada en Pelican Town (tiles 61..65, Y 67..71), desplazada +5 en X y -1 en Y
        /// respecto al antiguo descampado (56..60, 68..72), con el puesto 3×2 centrado en (62..64, 68..69).
        /// </summary>
        public const int TownZoneMinX = 61;
        public const int TownZoneMaxX = 65;
        public const int TownZoneMinY = 67;
        public const int TownZoneMaxY = 71;

        public const int TownStallTileX = 62;
        public const int TownStallTileY = 68;

        /// <summary>Lata aplastada vanilla (<c>Town:47</c>) que cae dentro de la huella y debe limpiarse.</summary>
        public const int TownLitterTileX = 63;
        public const int TownLitterTileY = 68;

        public const int NightLanternStartTime = 1800;
        public const int NightLanternEndTime = 600;

        public static IReadOnlyList<(int X, int Y)> GetTownFootprintTiles()
        {
            var tiles = new List<(int X, int Y)>(FootprintWidth * FootprintHeight);
            for (int y = 0; y < FootprintHeight; y++)
            {
                for (int x = 0; x < FootprintWidth; x++)
                    tiles.Add((TownStallTileX + x, TownStallTileY + y));
            }
            return tiles;
        }

        public static IReadOnlyList<(int X, int Y)> GetTownActionTiles()
        {
            int frontY = TownStallTileY + FootprintHeight - 1;
            var tiles = new List<(int X, int Y)>(FootprintWidth);
            for (int x = 0; x < FootprintWidth; x++)
                tiles.Add((TownStallTileX + x, frontY));
            return tiles;
        }

        public static bool IsTownStallTile(string? locationName, int tileX, int tileY)
        {
            if (!string.Equals(locationName, TownLocationName, StringComparison.OrdinalIgnoreCase))
                return false;

            return tileX >= TownStallTileX
                && tileX < TownStallTileX + FootprintWidth
                && tileY >= TownStallTileY
                && tileY < TownStallTileY + FootprintHeight;
        }

        public static bool IsTownActionTile(string? locationName, int tileX, int tileY)
        {
            if (!string.Equals(locationName, TownLocationName, StringComparison.OrdinalIgnoreCase))
                return false;

            int frontY = TownStallTileY + FootprintHeight - 1;
            return tileX >= TownStallTileX
                && tileX < TownStallTileX + FootprintWidth
                && tileY == frontY;
        }

        public static bool IsTownZoneTile(string? locationName, int tileX, int tileY)
        {
            if (!string.Equals(locationName, TownLocationName, StringComparison.OrdinalIgnoreCase))
                return false;

            return tileX >= TownZoneMinX
                && tileX <= TownZoneMaxX
                && tileY >= TownZoneMinY
                && tileY <= TownZoneMaxY;
        }

        /// <summary>Indica si una acción de mapa o <c>ActionTile</c> corresponde al Mercado Vecinal.</summary>
        public static bool IsMarketAction(string? actionString)
        {
            if (string.IsNullOrWhiteSpace(actionString))
                return false;

            string trimmed = actionString.Trim();
            int spaceIdx = trimmed.IndexOf(' ');
            string token = spaceIdx >= 0 ? trimmed.Substring(0, spaceIdx) : trimmed;
            return string.Equals(token, ActionId, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Indica si se permite construir el puesto en una ubicación exterior dada (Granja Host y residencias privadas).</summary>
        public static bool CanBuildInLocation(string? locationName)
        {
            if (string.IsNullOrWhiteSpace(locationName))
                return false;

            return string.Equals(locationName, "Farm", StringComparison.OrdinalIgnoreCase)
                || locationName.StartsWith("Pelican4Ever_Farm_", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Determina si el farolillo del puesto debe iluminarse a la hora de juego indicada.</summary>
        public static bool ShouldShowNightLantern(int timeOfDay) =>
            timeOfDay >= NightLanternStartTime || timeOfDay < NightLanternEndTime;

        /// <summary>Normaliza la estación del juego a una clave válida de sprite.</summary>
        public static string NormalizeSeasonKey(string? seasonName)
        {
            if (string.IsNullOrWhiteSpace(seasonName))
                return "spring";

            return seasonName.Trim().ToLowerInvariant() switch
            {
                "spring" => "spring",
                "summer" => "summer",
                "fall" or "autumn" => "fall",
                "winter" => "winter",
                _ => "spring"
            };
        }

        public static string GetSeasonalTextureAssetKey(string? seasonName) =>
            $"{TextureAssetPrefix}{NormalizeSeasonKey(seasonName)}";

        /// <summary>
        /// Convierte una coordenada de esquina superior izquierda de huella (<c>3×2</c>) al origen superior izquierdo
        /// de dibujo del sprite <c>48×64</c> (alineado por la base de la huella).
        /// </summary>
        public static (int DrawTileX, int DrawTileY) GetSpriteTopLeftTile(int footprintTileX, int footprintTileY)
        {
            int overhangTiles = (SpriteHeightPx / 16) - FootprintHeight;
            return (footprintTileX, footprintTileY - overhangTiles);
        }
    }
}
