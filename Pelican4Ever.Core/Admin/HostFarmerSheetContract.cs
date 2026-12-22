using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Pelican4Ever.Core.Admin
{
    /// <summary>
    /// Ficha de un granjero para <c>GET /api/v1/host/farmer?playerId=N</c> (TASK-3018).
    ///
    /// Problema real: la ficha privada de Discord (Yuki, «My Farmer») sólo veía lo que
    /// publica <c>/players</c> —presencia, descanso y saciedad— y prometía oro y
    /// habilidades que nadie exponía. El host sí tiene el <c>Farmer</c> de cada jugador,
    /// conectado o no; esta ficha lo publica en lectura, de un jugador cada vez.
    /// </summary>
    public sealed class HostFarmerSheetDto
    {
        public long PlayerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsOnline { get; set; }

        /// <summary>Oro del jugador; con cartera compartida es la de todo el equipo.</summary>
        public int Money { get; set; }
        public bool SharedWallet { get; set; }
        public long TotalMoneyEarned { get; set; }

        public int Stamina { get; set; }
        public int MaxStamina { get; set; }
        public int Health { get; set; }
        public int MaxHealth { get; set; }

        public List<HostFarmerSkillDto> Skills { get; set; } = new();
        public List<HostItemStackDto> Inventory { get; set; } = new();
        public int InventoryCapacity { get; set; }
        public List<HostFriendshipDto> Friendships { get; set; } = new();
        public List<HostQuestDto> Quests { get; set; } = new();
        public HostFarmerStatsDto Stats { get; set; } = new();
        public int UnreadMail { get; set; }
        public HostFarmerAppearanceDto Appearance { get; set; } = new();
    }

    /// <summary>Una habilidad con su nivel base (sin buffs), experiencia y profesiones elegidas.</summary>
    public sealed class HostFarmerSkillDto
    {
        public string Name { get; set; } = string.Empty;
        public int Level { get; set; }
        public int Experience { get; set; }
        public List<string> Professions { get; set; } = new();
    }

    /// <summary>Una pila de objetos: casilla, identificador cualificado, nombre visible, cantidad y calidad (0, 1, 2, 4).</summary>
    public sealed class HostItemStackDto
    {
        public int Slot { get; set; }
        public string ItemId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Stack { get; set; }
        public int Quality { get; set; }
        public int Category { get; set; }
    }

    /// <summary>Amistad con un vecino: puntos, corazones (250 puntos cada uno) y estado.</summary>
    public sealed class HostFriendshipDto
    {
        public string Npc { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int Points { get; set; }
        public int Hearts { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    /// <summary>Una misión del diario: título y días que le quedan si es con plazo.</summary>
    public sealed class HostQuestDto
    {
        public string Title { get; set; } = string.Empty;
        public int? DaysLeft { get; set; }
    }

    /// <summary>Estadísticas seleccionadas del jugador (las mismas que enseña la pestaña del juego).</summary>
    public sealed class HostFarmerStatsDto
    {
        public long DaysPlayed { get; set; }
        public long ItemsShipped { get; set; }
        public long FishCaught { get; set; }
        public long MonstersKilled { get; set; }
        public long GeodesCracked { get; set; }
    }

    /// <summary>Colores del aspecto en <c>#RRGGBB</c>, para dibujar el retrato fuera del juego.</summary>
    public sealed class HostFarmerAppearanceDto
    {
        public string HairColor { get; set; } = string.Empty;
        public string PantsColor { get; set; } = string.Empty;
        public string EyeColor { get; set; } = string.Empty;
        public int SkinIndex { get; set; }
        public bool IsMale { get; set; }
    }

    /// <summary>
    /// Cofres de la residencia de un jugador para <c>GET /api/v1/host/farmer/chests?playerId=N</c> (TASK-3018).
    /// Sólo los de su residencia (granja, cueva, bodega, invernadero, edificios y anexos), que comparte con su co-residente.
    /// </summary>
    public sealed class HostFarmerChestsDto
    {
        public long PlayerId { get; set; }
        public string ResidenceSlotId { get; set; } = string.Empty;
        public List<HostChestDto> Chests { get; set; } = new();

        /// <summary>Cofres que había y no caben en la respuesta (por el tope <see cref="FarmerSheetLogic.MaxChests"/>).</summary>
        public int OmittedChests { get; set; }
    }

    public sealed class HostChestDto
    {
        public string LocationName { get; set; } = string.Empty;
        public int TileX { get; set; }
        public int TileY { get; set; }
        public string Kind { get; set; } = "Chest";
        public string Color { get; set; } = string.Empty;
        public int Capacity { get; set; }
        public List<HostItemStackDto> Items { get; set; } = new();
    }

    /// <summary>Lógica pura de la ficha: nombres de profesiones, corazones, colores, topes y orden.</summary>
    public static class FarmerSheetLogic
    {
        /// <summary>Tope de cofres por respuesta: una granja muy llena no debe tener el hilo del juego ocupado.</summary>
        public const int MaxChests = 48;

        /// <summary>Puntos de amistad por corazón en Stardew Valley 1.6.</summary>
        public const int PointsPerHeart = 250;

        /// <summary>Habilidades en el orden de <c>Farmer.experiencePoints</c>.</summary>
        public static readonly IReadOnlyList<string> SkillNames = new[] { "Farming", "Fishing", "Foraging", "Mining", "Combat", "Luck" };

        private static readonly IReadOnlyDictionary<int, string> ProfessionNames = new Dictionary<int, string>
        {
            [0] = "Rancher", [1] = "Tiller", [2] = "Coopmaster", [3] = "Shepherd", [4] = "Artisan", [5] = "Agriculturist",
            [6] = "Fisher", [7] = "Trapper", [8] = "Angler", [9] = "Pirate", [10] = "Mariner", [11] = "Luremaster",
            [12] = "Forester", [13] = "Gatherer", [14] = "Lumberjack", [15] = "Tapper", [16] = "Botanist", [17] = "Tracker",
            [18] = "Miner", [19] = "Geologist", [20] = "Blacksmith", [21] = "Prospector", [22] = "Excavator", [23] = "Gemologist",
            [24] = "Fighter", [25] = "Scout", [26] = "Brute", [27] = "Defender", [28] = "Acrobat", [29] = "Desperado",
        };

        /// <summary>Habilidad a la que pertenece una profesión vanilla (seis por habilidad), o -1.</summary>
        public static int SkillOfProfession(int professionId)
        {
            if (professionId < 0 || professionId > 29)
                return -1;
            // Seis profesiones por habilidad y en el mismo orden que `experiencePoints`:
            // granja (0–5), pesca (6–11), recolección (12–17), minería (18–23) y combate (24–29).
            return professionId / 6;
        }

        /// <summary>Nombre inglés de una profesión vanilla; las de otros mods salen como <c>Profession #N</c>.</summary>
        public static string ProfessionName(int professionId)
        {
            return ProfessionNames.TryGetValue(professionId, out string? name)
                ? name
                : "Profession #" + professionId.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Construye las seis habilidades a partir de niveles, experiencia y profesiones del jugador.</summary>
        public static List<HostFarmerSkillDto> BuildSkills(IReadOnlyList<int> levels, IReadOnlyList<int> experience, IEnumerable<int> professions)
        {
            var list = new List<HostFarmerSkillDto>();
            var byskill = (professions ?? Enumerable.Empty<int>()).Distinct().ToLookup(SkillOfProfession);
            for (int i = 0; i < SkillNames.Count; i++)
            {
                list.Add(new HostFarmerSkillDto
                {
                    Name = SkillNames[i],
                    Level = i < levels.Count ? Math.Max(0, levels[i]) : 0,
                    Experience = i < experience.Count ? Math.Max(0, experience[i]) : 0,
                    Professions = byskill[i].OrderBy(p => p).Select(ProfessionName).ToList(),
                });
            }
            // Profesiones ajenas a las cinco habilidades vanilla (mods de habilidades): que no se pierdan.
            foreach (int extra in byskill[-1].OrderBy(p => p))
                list[SkillNames.Count - 1].Professions.Add(ProfessionName(extra));
            return list;
        }

        /// <summary>Corazones completos (0–14) a partir de los puntos de amistad.</summary>
        public static int Hearts(int points) => Math.Max(0, points) / PointsPerHeart;

        /// <summary>Amistades ordenadas de más a menos puntos, desempatadas por nombre para que la respuesta sea estable.</summary>
        public static List<HostFriendshipDto> SortFriendships(IEnumerable<HostFriendshipDto> friendships)
        {
            return friendships
                .Where(f => f != null && !string.IsNullOrWhiteSpace(f.Npc))
                .OrderByDescending(f => f.Points)
                .ThenBy(f => f.Npc, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>Color RGB en <c>#RRGGBB</c>.</summary>
        public static string HexColor(byte r, byte g, byte b)
        {
            return "#" + r.ToString("X2", CultureInfo.InvariantCulture) + g.ToString("X2", CultureInfo.InvariantCulture)
                + b.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Recorta la lista de cofres al tope y la ordena por ubicación y casilla, para que dos lecturas
        /// seguidas de la misma granja salgan iguales. Devuelve cuántos quedaron fuera.
        /// </summary>
        public static int CapChests(List<HostChestDto> chests)
        {
            chests.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.LocationName, b.LocationName);
                if (c != 0) return c;
                c = a.TileY.CompareTo(b.TileY);
                return c != 0 ? c : a.TileX.CompareTo(b.TileX);
            });
            int omitted = Math.Max(0, chests.Count - MaxChests);
            if (omitted > 0)
                chests.RemoveRange(MaxChests, omitted);
            return omitted;
        }

        /// <summary>
        /// Ubicaciones fijas de una residencia además de sus edificios: la granja del hueco, su cueva,
        /// su bodega, su invernadero y sus anexos.
        /// </summary>
        public static IReadOnlyList<string> ResidenceLocationNames(string farmSlotId, string cellarName, string greenhouseName, IEnumerable<string> annexIds)
        {
            var names = new List<string>();
            if (string.IsNullOrWhiteSpace(farmSlotId))
                return names;
            names.Add(farmSlotId);
            names.Add(farmSlotId + "_Cave");
            if (!string.IsNullOrWhiteSpace(cellarName)) names.Add(cellarName);
            if (!string.IsNullOrWhiteSpace(greenhouseName)) names.Add(greenhouseName);
            names.AddRange((annexIds ?? Enumerable.Empty<string>()).Where(a => !string.IsNullOrWhiteSpace(a)));
            return names.Distinct(StringComparer.Ordinal).ToList();
        }

        /// <summary>Lee <c>playerId</c> del query string. Devuelve false si falta o no es un entero.</summary>
        public static bool TryParsePlayerId(string? raw, out long playerId)
        {
            return long.TryParse((raw ?? string.Empty).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out playerId)
                && playerId != 0;
        }
    }
}
