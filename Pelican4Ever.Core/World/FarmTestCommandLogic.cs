using System;
using System.Globalization;

namespace Pelican4Ever.Core.World
{
    /// <summary>Destino de un comando de prueba: una residencia, uno de sus anexos o la granja principal.</summary>
    public readonly record struct FarmTestTarget(string? ResidenceSlotId, AnnexSide? AnnexSide, bool IsHostFarm)
    {
        /// <summary>Nombre de la ubicación: <c>Farm</c>, <c>Pelican4Ever_Farm_NN</c> o <c>Pelican4Ever_Annex_NN_Lado</c>.</summary>
        public string LocationName => IsHostFarm
            ? "Farm"
            : AnnexSide is { } side ? ServerWorldState.BuildAnnexId(ResidenceSlotId!, side) : ResidenceSlotId!;
    }

    /// <summary>Punto de llegada de <c>p4e_farm_tp</c>.</summary>
    public enum FarmTestEntry { House, North, South, East, Cave }

    /// <summary>Qué genera <c>p4e_farm_spawn</c>.</summary>
    public enum FarmTestSpawn { Forage, Ores, Crate, Monsters }

    /// <summary>Clima que fija <c>p4e_weather</c>.</summary>
    public enum FarmTestWeather { Sun, Rain, Storm }

    /// <summary>Fecha que fija <c>p4e_date</c>: índice de estación vanilla (0 primavera … 3 invierno), día y año.</summary>
    public readonly record struct FarmTestDate(int SeasonIndex, string SeasonKey, int Day, int Year)
    {
        /// <summary>Días desde el día 1 de primavera del año 1 (0), como <c>WorldDate.TotalDays</c>.</summary>
        public int TotalDays => (Year - 1) * 112 + SeasonIndex * 28 + (Day - 1);
    }

    /// <summary>Valor que fijan <c>p4e_energy</c>/<c>p4e_health</c>: un número o la barra llena.</summary>
    public readonly record struct FarmTestVital(bool Full, int Value);

    /// <summary>Fase que fija <c>p4e_crop</c>: una fase numérica o el cultivo listo para cosechar.</summary>
    public readonly record struct FarmTestCropPhase(bool Ready, int Phase);

    /// <summary>Análisis de argumentos de los comandos de prueba de residencias (TASK-607).</summary>
    public static class FarmTestCommandLogic
    {
        /// <summary>Índices de <c>Farmer.experiencePoints</c>.</summary>
        public static readonly string[] SkillNames = { "farming", "fishing", "foraging", "mining", "combat", "luck" };

        /// <summary>
        /// Interpreta <c>host</c>, <c>03</c>, <c>3</c>, <c>Pelican4Ever_Farm_03</c>, <c>03/North</c> o <c>Pelican4Ever_Annex_03_North</c>.
        /// </summary>
        public static bool TryParseTarget(string? text, out FarmTestTarget target)
        {
            target = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string value = text.Trim();
            if (value.Equals("host", StringComparison.OrdinalIgnoreCase) || value.Equals("Farm", StringComparison.OrdinalIgnoreCase))
            {
                target = new FarmTestTarget(null, null, true);
                return true;
            }

            string? sidePart = null;
            if (value.StartsWith(LocationCullingLogic.AnnexPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = value.Substring(LocationCullingLogic.AnnexPrefix.Length);
                int underscore = rest.LastIndexOf('_');
                if (underscore <= 0)
                    return false;
                value = rest.Substring(0, underscore);
                sidePart = rest.Substring(underscore + 1);
            }
            else
            {
                int slash = value.IndexOf('/');
                if (slash >= 0)
                {
                    sidePart = value.Substring(slash + 1);
                    value = value.Substring(0, slash);
                }
            }

            if (value.StartsWith(LocationCullingLogic.FarmPrefix, StringComparison.OrdinalIgnoreCase))
                value = value.Substring(LocationCullingLogic.FarmPrefix.Length);

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1 || number > 99)
                return false;

            AnnexSide? side = null;
            if (sidePart != null)
            {
                if (!Enum.TryParse(sidePart, ignoreCase: true, out AnnexSide parsed) || !Enum.IsDefined(typeof(AnnexSide), parsed))
                    return false;
                side = parsed;
            }

            target = new FarmTestTarget($"{LocationCullingLogic.FarmPrefix}{number:00}", side, false);
            return true;
        }

        /// <summary>Plantilla de residencia por id, sin distinguir mayúsculas; acepta "Meadowlands" como Pradera.</summary>
        public static bool TryParseFarmType(string? text, out string templateId)
        {
            templateId = string.Empty;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string value = text.Trim();
            if (FarmGrassLogic.IsMeadowlands(value))
                value = "Ranching";

            foreach (string id in FarmTemplateCatalog.Templates.Keys)
            {
                if (string.Equals(id, value, StringComparison.OrdinalIgnoreCase))
                {
                    templateId = id;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Índice de habilidad (0 agricultura … 5 suerte) por su nombre en inglés.</summary>
        public static bool TryParseSkill(string? text, out int skillIndex)
        {
            skillIndex = string.IsNullOrWhiteSpace(text)
                ? -1
                : Array.FindIndex(SkillNames, n => n.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));
            return skillIndex >= 0;
        }

        /// <summary>Experiencia mínima de cada nivel (réplica de <c>Farmer.getBaseExperienceForLevel</c>; nivel 0 = 0).</summary>
        public static int ExperienceForLevel(int level) => level switch
        {
            <= 0 => 0,
            1 => 100,
            2 => 380,
            3 => 770,
            4 => 1300,
            5 => 2150,
            6 => 3300,
            7 => 4800,
            8 => 6900,
            9 => 10000,
            _ => 15000,
        };

        /// <summary>Lee un entero acotado; si falta el texto devuelve <paramref name="fallback"/>.</summary>
        public static bool TryParseCount(string? text, int fallback, int min, int max, out int count)
        {
            count = fallback;
            if (string.IsNullOrWhiteSpace(text))
                return true;
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out count) && count >= min && count <= max;
        }

        public static bool TryParseEntry(string? text, out FarmTestEntry entry) => TryParseEnum(text, out entry);

        public static bool TryParseSpawn(string? text, out FarmTestSpawn spawn) => TryParseEnum(text, out spawn);

        public static bool TryParseWeather(string? text, out FarmTestWeather weather) => TryParseEnum(text, out weather);

        /// <summary>Nombre del clima vanilla (<c>Game1.weather_*</c>).</summary>
        public static string VanillaWeatherId(FarmTestWeather weather) => weather switch
        {
            FarmTestWeather.Rain => "Rain",
            FarmTestWeather.Storm => "Storm",
            _ => "Sun",
        };

        /// <summary>Claves de estación vanilla en orden (primavera … invierno).</summary>
        public static readonly string[] SeasonKeys = { "spring", "summer", "fall", "winter" };

        /// <summary>
        /// Interpreta la fecha de <c>p4e_date &lt;season&gt; &lt;day&gt; [year]</c>. La estación admite la clave
        /// vanilla y el nombre en español; sin año se conserva <paramref name="currentYear"/>.
        /// </summary>
        public static bool TryParseDate(string? seasonText, string? dayText, string? yearText, int currentYear, out FarmTestDate date)
        {
            date = default;
            int seasonIndex = ParseSeasonIndex(seasonText);
            if (seasonIndex < 0)
                return false;
            if (!TryParseCount(dayText, fallback: 0, min: 1, max: 28, out int day) || dayText == null)
                return false;

            int year = currentYear;
            if (!string.IsNullOrWhiteSpace(yearText)
                && (!int.TryParse(yearText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out year) || year < 1 || year > 999))
                return false;
            if (year < 1)
                return false;

            date = new FarmTestDate(seasonIndex, SeasonKeys[seasonIndex], day, year);
            return true;
        }

        /// <summary>Índice de estación (0–3) por clave vanilla o nombre en español; -1 si no se reconoce.</summary>
        public static int ParseSeasonIndex(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return -1;

            return text.Trim().ToLowerInvariant() switch
            {
                "spring" or "primavera" => 0,
                "summer" or "verano" => 1,
                "fall" or "autumn" or "otoño" or "otono" => 2,
                "winter" or "invierno" => 3,
                _ => -1,
            };
        }

        /// <summary>
        /// Interpreta el valor de <c>p4e_energy</c>/<c>p4e_health</c>: <c>full</c> (o <c>lleno</c>/<c>llena</c>)
        /// o un entero no negativo. El recorte al máximo del jugador lo hace el módulo.
        /// </summary>
        public static bool TryParseVital(string? text, out FarmTestVital vital)
        {
            vital = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string value = text.Trim();
            if (value.Equals("full", StringComparison.OrdinalIgnoreCase)
                || value.Equals("lleno", StringComparison.OrdinalIgnoreCase)
                || value.Equals("llena", StringComparison.OrdinalIgnoreCase))
            {
                vital = new FarmTestVital(Full: true, Value: 0);
                return true;
            }

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number > 100000)
                return false;

            vital = new FarmTestVital(Full: false, Value: number);
            return true;
        }

        /// <summary>
        /// Valida un id de correo para <c>p4e_mail</c>: un solo token de letras, dígitos, <c>_</c>, <c>-</c> o
        /// <c>.</c> (ids vanilla y de mods), sin prefijos internos de difusión (<c>%</c>).
        /// </summary>
        public static bool TryParseMailId(string? text, out string mailId)
        {
            mailId = string.Empty;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string value = text.Trim();
            if (value.Length > 128 || value[0] is '.' or '-' or '_')
                return false;
            foreach (char c in value)
            {
                if (!char.IsLetterOrDigit(c) && c is not ('_' or '-' or '.'))
                    return false;
            }

            mailId = value;
            return true;
        }

        /// <summary>Lee una casilla <c>&lt;x&gt; &lt;y&gt;</c> no negativa; el módulo comprueba los límites del mapa.</summary>
        public static bool TryParseTile(string? xText, string? yText, out int x, out int y)
        {
            x = 0;
            y = 0;
            return TryParseCoordinate(xText, out x) && TryParseCoordinate(yText, out y);
        }

        private static bool TryParseCoordinate(string? text, out int value)
        {
            value = 0;
            return !string.IsNullOrWhiteSpace(text)
                && int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && value <= 10000;
        }

        /// <summary>
        /// Normaliza el id de semilla de <c>p4e_crop</c>: acepta <c>472</c> y <c>(O)472</c> y devuelve el id sin
        /// cualificar que espera el constructor de <c>Crop</c>. No comprueba que la semilla exista.
        /// </summary>
        public static bool TryParseSeedId(string? text, out string seedId)
        {
            seedId = string.Empty;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string value = text.Trim();
            if (value.StartsWith("(O)", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(3);
            if (value.Length == 0 || value.Length > 64)
                return false;
            foreach (char c in value)
            {
                if (!char.IsLetterOrDigit(c) && c is not ('_' or '-' or '.'))
                    return false;
            }

            seedId = value;
            return true;
        }

        /// <summary>Interpreta la fase de <c>p4e_crop</c>: un entero no negativo o <c>ready</c> (listo para cosechar).</summary>
        public static bool TryParseCropPhase(string? text, out FarmTestCropPhase phase)
        {
            phase = default;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string value = text.Trim();
            if (value.Equals("ready", StringComparison.OrdinalIgnoreCase)
                || value.Equals("full", StringComparison.OrdinalIgnoreCase)
                || value.Equals("maduro", StringComparison.OrdinalIgnoreCase))
            {
                phase = new FarmTestCropPhase(Ready: true, Phase: 0);
                return true;
            }

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number > 100)
                return false;

            phase = new FarmTestCropPhase(Ready: false, Phase: number);
            return true;
        }

        private static bool TryParseEnum<T>(string? text, out T value) where T : struct, Enum
        {
            value = default;
            return !string.IsNullOrWhiteSpace(text)
                && !int.TryParse(text, out _)
                && Enum.TryParse(text.Trim(), ignoreCase: true, out value)
                && Enum.IsDefined(typeof(T), value);
        }
    }
}
