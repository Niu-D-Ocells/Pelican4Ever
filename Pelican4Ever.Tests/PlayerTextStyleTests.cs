using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pelican4Ever.Core.Localization;
using Pelican4Ever.Core.Networking;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    /// <summary>
    /// Vigila las reglas comprobables de <c>docs/estilo-textos.md</c> (issue #38) sobre los textos que ve el jugador.
    /// </summary>
    public class PlayerTextStyleTests
    {
        private static readonly Dictionary<string, Regex> Banned = new()
        {
            ["default.json"] = Words(@"\b(servers?|clients?|hosts?|hud|mods?|sync\w*|rollover|checkpoint|devices?|pairing|paired|offline|online|plots?|parcels?|residences?|portals?|slots?)\b"),
            ["es.json"] = Words(@"\b(servidor(es)?|clientes?|host|anfitri[oó]n|hud|mods?|sincroni\w*|dispositivos?|empareja\w*|offline|online|parcelas?|residencias?|portal(es)?|ranuras?)\b"),
            ["zh-CN.json"] = Words("服务器|客户端|主机|模组|同步|设备|配对|离线|在线|地块|传送门|存档点|精力|金币")
        };

        /// <summary>Comandos que se escriben tal cual y no cuentan como prosa.</summary>
        private static readonly Regex Command = new(@"/[a-z]+", RegexOptions.IgnoreCase);

        /// <summary>«Cliente del año» y «valued customer» son la voz de Joja, no jerga de red.</summary>
        private static readonly HashSet<string> Exempt = new() { "joja_contract.grand.title" };

        private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        [Theory]
        [InlineData("default.json")]
        [InlineData("es.json")]
        [InlineData("zh-CN.json")]
        public void Texts_HaveNoTechnicalJargon(string file)
        {
            var offenders = Load(file)
                .Where(t => !Exempt.Contains(t.Key))
                .Select(t => (t.Key, Match: Banned[file].Match(Command.Replace(Regex.Replace(t.Value, @"\{\{.*?\}\}", ""), ""))))
                .Where(t => t.Match.Success)
                .Select(t => $"{t.Key}: «{t.Match.Value}»");

            Assert.Empty(offenders);
        }

        [Theory]
        [InlineData("default.json")]
        [InlineData("es.json")]
        [InlineData("zh-CN.json")]
        public void Texts_OnlyUseSymbolsTheGameFontsCanDraw(string file)
        {
            var offenders = Load(file)
                .SelectMany(t => t.Value.EnumerateRunes().Where(IsUndrawable).Select(r => $"{t.Key}: U+{r.Value:X4}"));

            Assert.Empty(offenders);
        }

        [Theory]
        [InlineData("default.json")]
        [InlineData("es.json")]
        [InlineData("zh-CN.json")]
        public void Texts_HaveNoBracketTagsOrBanners(string file)
        {
            Assert.Empty(Load(file).Where(t => t.Value.Contains("===") || t.Value.Contains('[') || t.Value.Contains(']')).Select(t => t.Key));
        }

        [Fact]
        public void FallbackProvider_MatchesSpanishTexts()
        {
            var fallback = new FallbackTranslationProvider();
            var different = Load("es.json")
                .Where(t => fallback.Get(t.Key) is string text && text != t.Key && text != t.Value)
                .Select(t => t.Key);

            Assert.Empty(different);
        }

        [Fact]
        public void EveryDoorInTheCatalogHasATranslatedDescription()
        {
            using JsonDocument doors = JsonDocument.Parse(File.ReadAllText(RepoFile("Pelican4Ever", "assets", "doors.json")));
            JsonElement list = doors.RootElement.ValueKind == JsonValueKind.Array
                ? doors.RootElement
                : doors.RootElement.EnumerateObject().First(p => p.Value.ValueKind == JsonValueKind.Array).Value;
            var expected = list.EnumerateArray().Select(d => $"door.{d.GetProperty("DoorId").GetString()}.description").ToList();

            Assert.Equal(64, expected.Count);
            foreach (string file in Banned.Keys)
                Assert.Empty(expected.Except(Load(file).Keys));
        }

        /// <summary>Texto escrito a mano en una llamada que lo enseña en pantalla o lo manda a otro jugador.</summary>
        private static readonly Regex HardCodedText = new(
            @"(drawObjectDialogue|drawDialogueBox|showRedMessage|showGlobalMessage|new HUDMessage|QuestionDialog\.Ask|DisconnectConnectionById|BroadcastToAllPlayers|drawTextWithShadow|DrawDoorBadge)\((b, |e\.SpriteBatch, |connectionId, |kv\.Key, )?\$?""[^""]*\p{L}{3}"
            + @"|new Response\(""\w+"", \$?"""
            + @"|name => """,
            RegexOptions.Compiled);

        [Fact]
        public void ModCode_HasNoHardCodedPlayerTexts()
        {
            string mod = Path.GetDirectoryName(RepoFile("Pelican4Ever", "manifest.json"))!;
            var offenders = new[] { "Modules", "UI", "Framework" }
                .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(mod, folder), "*.cs", SearchOption.AllDirectories))
                .SelectMany(file => File.ReadLines(file).Select((line, i) => (Where: $"{Path.GetFileName(file)}:{i + 1}", line)))
                .Where(t => HardCodedText.IsMatch(t.line))
                .Select(t => $"{t.Where} {t.line.Trim()}");

            Assert.Empty(offenders);
        }

        [Theory]
        [InlineData("Standard", "Granja estándar")]
        [InlineData("FourCorners", "Granja de cuatro esquinas")]
        [InlineData("Beach", "Granja en la playa")]
        public void FarmType_IsShownByNameAndNeverByIdentifier(string farmType, string expected)
            => Assert.Equal(expected, PlazaCatalogFormatter.GetFarmTypeName(farmType));

        [Theory]
        [InlineData("entry.version", "Pelican 4Ever 0.7.4 -> 0.7.5")]
        [InlineData("entry.required", "Nature.NatureInTheValley 1.3.4, spacechase0.SpaceCore 1.28.4")]
        public void RejectionDetails_SurviveTranslation(string key, string details)
        {
            Assert.Contains(key, EntryReasonText.Keys);
            string english = Load("default.json")[key];
            string sent = english.Replace(EntryReasonText.CodeToken, details);
            Assert.True(EntryReasonText.TryMatch(english, sent, out string code));
            Assert.Equal(details, code);
            foreach (string file in Banned.Keys)
                Assert.Contains(details, Load(file)[key].Replace(EntryReasonText.CodeToken, code));
        }

        [Fact]
        public void RejectionDetails_LimitTheListAndOmitPeerInput()
        {
            var problems = new[]
            {
                new ClientModProblem("One", "1.0", null),
                new ClientModProblem("Two", "2.0", "untrusted"),
                new ClientModProblem("Three", "3.0", null),
                new ClientModProblem("Four", "4.0", null)
            };
            Assert.Equal("One 1.0, Two 2.0, Three 3.0 (+1)", EntryReasonText.RequiredVersions(problems));
        }

        [Fact]
        public void EntryReasons_AreRecognisedInEveryLanguage()
        {
            foreach (string file in Banned.Keys)
            {
                Dictionary<string, string> texts = Load(file);
                foreach (string key in EntryReasonText.Keys)
                {
                    string sent = texts[key].Replace(EntryReasonText.CodeToken, "a1b2c3d4e5f6");
                    Assert.True(EntryReasonText.TryMatch(texts[key], sent, out string code), $"{file}: {key}");
                    Assert.Equal(texts[key].Contains(EntryReasonText.CodeToken) ? "a1b2c3d4e5f6" : "", code);
                }
            }

            Assert.False(EntryReasonText.TryMatch("{{code}}: hola", ": hola", out _));
            Assert.False(EntryReasonText.TryMatch("Hola.", "Otro motivo.", out _));
        }

        /// <summary>Emoji, dingbats y corchetes chinos: las fuentes del juego los dejan en blanco o como «?».</summary>
        private static bool IsUndrawable(Rune r)
            => r.Value is (>= 0x2190 and <= 0x2BFF) or 0x300C or 0x300D or 0xFE0F or >= 0x1F000;

        private static Dictionary<string, string> Load(string file)
            => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(RepoFile("Pelican4Ever", "i18n", file)))!;

        private static string RepoFile(params string[] parts)
        {
            for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
                if (File.Exists(candidate))
                    return candidate;
            }

            throw new FileNotFoundException(string.Join('/', parts));
        }
    }
}
