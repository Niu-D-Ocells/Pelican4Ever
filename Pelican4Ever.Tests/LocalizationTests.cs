using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pelican4Ever.Core.Localization;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class LocalizationTests
    {
        private static readonly Regex TokenRegex = new(@"\{\{([a-zA-Z0-9_]+)\}\}", RegexOptions.Compiled);

        private static string FindI18nPath(string fileName)
        {
            // Busca desde la carpeta de ejecución de tests hacia arriba hasta encontrar Pelican4Ever/i18n/
            string current = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(current))
            {
                string candidate = Path.Combine(current, "Pelican4Ever", "i18n", fileName);
                if (File.Exists(candidate))
                    return candidate;

                string candidateDirect = Path.Combine(current, "..", "..", "..", "..", "Pelican4Ever", "i18n", fileName);
                if (File.Exists(candidateDirect))
                    return Path.GetFullPath(candidateDirect);

                DirectoryInfo? parent = Directory.GetParent(current);
                if (parent == null) break;
                current = parent.FullName;
            }

            throw new FileNotFoundException($"No se pudo encontrar {fileName} para las pruebas de i18n.");
        }

        private static Dictionary<string, string> LoadJson(string fileName)
        {
            string path = FindI18nPath(fileName);
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? throw new InvalidOperationException($"El archivo {fileName} no contiene un objeto JSON válido.");
        }

        /// <summary>Ficheros de idioma que debe mantener el mod: inglés (default), español y chino simplificado.</summary>
        private static readonly string[] LocaleFiles = { "default.json", "es.json", "zh-CN.json" };

        [Fact]
        public void DefaultAndEs_HaveIdenticalKeys()
        {
            var en = LoadJson("default.json");
            var es = LoadJson("es.json");

            var missingInEs = en.Keys.Except(es.Keys).ToList();
            var missingInEn = es.Keys.Except(en.Keys).ToList();

            Assert.Empty(missingInEs);
            Assert.Empty(missingInEn);
        }

        [Fact]
        public void AllLocales_HaveIdenticalKeys()
        {
            var reference = LoadJson(LocaleFiles[0]);

            foreach (string file in LocaleFiles.Skip(1))
            {
                var other = LoadJson(file);

                Assert.Empty(reference.Keys.Except(other.Keys));
                Assert.Empty(other.Keys.Except(reference.Keys));
            }
        }

        [Fact]
        public void AllLocales_HaveMatchingTokens()
        {
            var reference = LoadJson(LocaleFiles[0]);

            foreach (string file in LocaleFiles.Skip(1))
            {
                var other = LoadJson(file);

                foreach (var kvp in reference)
                {
                    var expected = TokenRegex.Matches(kvp.Value).Select(m => m.Groups[1].Value).OrderBy(s => s).ToList();
                    var actual = TokenRegex.Matches(other[kvp.Key]).Select(m => m.Groups[1].Value).OrderBy(s => s).ToList();

                    Assert.Equal(expected, actual);
                }
            }
        }

        [Fact]
        public void TokenInterpolator_ReplacesAnonymousObjectProperties()
        {
            string template = "Hola {{name}}, tienes {{gold}}g.";
            string result = TokenInterpolator.Interpolate(template, new { name = "Robin", gold = 500 });
            Assert.Equal("Hola Robin, tienes 500g.", result);
        }

        [Fact]
        public void TokenInterpolator_ReplacesDictionaryEntries()
        {
            string template = "Hello {{user}}, status: {{status}}.";
            var dict = new Dictionary<string, object?> { ["user"] = "Alex", ["status"] = "Active" };
            string result = TokenInterpolator.Interpolate(template, dict);
            Assert.Equal("Hello Alex, status: Active.", result);
        }

        [Fact]
        public void DictionaryTranslationProvider_ResolvesAndFallsBack()
        {
            var enDict = new Dictionary<string, string>
            {
                ["greeting"] = "Hello {{name}}!",
                ["common.ok"] = "OK"
            };
            var esDict = new Dictionary<string, string>
            {
                ["greeting"] = "¡Hola {{name}}!"
            };

            var enProvider = new DictionaryTranslationProvider(enDict);
            var esProvider = new DictionaryTranslationProvider(esDict, enProvider);

            Assert.Equal("¡Hola Clint!", esProvider.Get("greeting", new { name = "Clint" }));
            Assert.Equal("OK", esProvider.Get("common.ok"));
            Assert.Equal("unknown.key", esProvider.Get("unknown.key"));
        }

        [Fact]
        public void CoreI18n_SwitchingProvider_ChangesResolvedLanguage()
        {
            var original = CoreI18n.Current;
            try
            {
                var en = new DictionaryTranslationProvider(LoadJson("default.json"));
                var es = new DictionaryTranslationProvider(LoadJson("es.json"));

                CoreI18n.Current = en;
                Assert.Equal("closed", CoreI18n.Get("residence.permission.closed"));
                Assert.Equal("You rested while you were away: +25 Energy.", CoreI18n.Get("bed_logout.offline_rest", new { gained = 25 }));

                CoreI18n.Current = es;
                Assert.Equal("cerrada", CoreI18n.Get("residence.permission.closed"));
                Assert.Equal("Has descansado mientras no estabas: +25 de energía.", CoreI18n.Get("bed_logout.offline_rest", new { gained = 25 }));
            }
            finally
            {
                CoreI18n.Current = original;
            }
        }

        [Fact]
        public void Modules_ResolveCorrectlyInBothLanguages()
        {
            var en = new DictionaryTranslationProvider(LoadJson("default.json"));
            var es = new DictionaryTranslationProvider(LoadJson("es.json"));

            // Festivals
            Assert.Equal("Let's begin! (ready: 3)", en.Get("festival.signup.start_choice", new { count = 3 }));
            Assert.Equal("¡Empecemos! (apuntados: 3)", es.Get("festival.signup.start_choice", new { count = 3 }));

            // Chat
            Assert.Equal("Type /l <message> or /local <message>", en.Get("chat.local_usage"));
            Assert.Equal("Escribe /l <mensaje> o /local <mensaje>", es.Get("chat.local_usage"));

            // Clock
            Assert.Equal("The valley is back to real time. It's 12:00.", en.Get("clock.reset", new { time = "12:00" }));
            Assert.Equal("El valle vuelve a la hora real. Son las 12:00.", es.Get("clock.reset", new { time = "12:00" }));

            // Bed Logout & Rollover
            Assert.Equal("A new day begins in 10 minutes. The game will be saved and you'll return to the title screen.", en.Get("rollover.warning_10min"));
            Assert.Equal("En 10 minutos empieza un nuevo día. Se guardará la partida y volverás a la pantalla de título.", es.Get("rollover.warning_10min"));

            // Security
            Assert.Equal("Welcome to the valley, Alex!", en.Get("security.pairing_success", new { alias = "Alex" }));
            Assert.Equal("¡Te damos la bienvenida al valle, Alex!", es.Get("security.pairing_success", new { alias = "Alex" }));

            // Badges & World UI (TASK-1906)
            Assert.Equal("Free farm (walk in to settle)", en.Get("badge.claim_slot"));
            Assert.Equal("Granja libre (entra para instalarte)", es.Get("badge.claim_slot"));
            Assert.Equal("My farm", en.Get("badge.my_slot"));
            Assert.Equal("Mi granja", es.Get("badge.my_slot"));
            Assert.Equal("Robin's farm", en.Get("badge.neighbor_slot", new { owner = "Robin" }));
            Assert.Equal("Granja de Robin", es.Get("badge.neighbor_slot", new { owner = "Robin" }));
            Assert.Equal("River Bend", en.Get("badge.annex_enter", new { name = "River Bend" }));
            Assert.Equal("Remanso Fluvial", es.Get("badge.annex_enter", new { name = "Remanso Fluvial" }));
            Assert.Equal("Annex for sale", en.Get("badge.annex_purchase"));
            Assert.Equal("Anexo en venta", es.Get("badge.annex_purchase"));
            Assert.Equal("No room for an annex", en.Get("badge.annex_unavailable"));
            Assert.Equal("Sin sitio para un anexo", es.Get("badge.annex_unavailable"));

            // Annex Rejections & HUD (TASK-1906)
            Assert.Equal("You don't have enough money.", en.Get("annex.rejection.insufficient_funds"));
            Assert.Equal("No tienes suficiente dinero.", es.Get("annex.rejection.insufficient_funds"));
            Assert.Equal("Only the farm's owner can buy an annex.", en.Get("annex.rejection.not_residence_owner"));
            Assert.Equal("Solo el dueño de la granja puede comprar un anexo.", es.Get("annex.rejection.not_residence_owner"));
            Assert.Equal("There's already an annex here.", en.Get("annex.rejection.already_exists"));
            Assert.Equal("Aquí ya hay un anexo.", es.Get("annex.rejection.already_exists"));

            // Cave Selection (TASK-1906)
            Assert.Equal("What would you like to do with your cave?", en.Get("cave.dialog_prompt"));
            Assert.Equal("¿Qué te gustaría hacer con tu cueva?", es.Get("cave.dialog_prompt"));
            Assert.Equal("Mushrooms", en.Get("cave.choice_mushrooms"));
            Assert.Equal("Setas", es.Get("cave.choice_mushrooms"));
            Assert.Equal("Fruit Bats", en.Get("cave.choice_bats"));
            Assert.Equal("Murciélagos de la fruta", es.Get("cave.choice_bats"));
            Assert.Equal("Your cave is ready to grow mushrooms.", en.Get("cave.selected_mushrooms"));
            Assert.Equal("Tu cueva está lista para cultivar setas.", es.Get("cave.selected_mushrooms"));

            // Location Names (TASK-1906)
            Assert.Equal("Main Farm", en.Get("location.host_farm"));
            Assert.Equal("Granja principal", es.Get("location.host_farm"));
            Assert.Equal("Bridge 2", en.Get("location.bridge", new { number = 2 }));
            Assert.Equal("Puente 2", es.Get("location.bridge", new { number = 2 }));
            Assert.Equal("Farm 01 Cave", en.Get("location.cave_slot", new { slot = "01" }));
            Assert.Equal("Cueva de la granja 01", es.Get("location.cave_slot", new { slot = "01" }));
            Assert.Equal("Farm 01 Cellar", en.Get("location.cellar_slot", new { slot = "01" }));
            Assert.Equal("Bodega de la granja 01", es.Get("location.cellar_slot", new { slot = "01" }));
            Assert.Equal("Farm 01 Greenhouse", en.Get("location.greenhouse_slot", new { slot = "01" }));
            Assert.Equal("Invernadero de la granja 01", es.Get("location.greenhouse_slot", new { slot = "01" }));
            Assert.Equal("East Annex (River Bend)", en.Get("location.annex_slot", new { side = "East", type = "River Bend" }));
            Assert.Equal("Anexo Este (Remanso Fluvial)", es.Get("location.annex_slot", new { side = "Este", type = "Remanso Fluvial" }));
        }

        [Fact]
        public void ConcurrencyKeys_ResolveInEnEsZhAndFallbackProvider()
        {
            var en = new DictionaryTranslationProvider(LoadJson("default.json"));
            var es = new DictionaryTranslationProvider(LoadJson("es.json"));
            var zh = new DictionaryTranslationProvider(LoadJson("zh-CN.json"));
            var fallback = new FallbackTranslationProvider();

            string[] keys =
            {
                "concurrency.location_full_hud",
                "concurrency.location_request_timeout_hud",
                "concurrency.bridge_full_redirect_home_hud",
                "concurrency.action_restricted_hud",
                "concurrency.occupancy_command_help",
                "concurrency.occupancy_disabled",
                "concurrency.occupancy_empty",
                "concurrency.occupancy_header"
            };

            foreach (string key in keys)
            {
                var tokens = new { location = "Town", current = 16, capacity = 16, bridge = "Bridge 1", limit = 24 };
                Assert.NotEqual(key, en.Get(key, tokens));
                Assert.NotEqual(key, es.Get(key, tokens));
                Assert.NotEqual(key, zh.Get(key, tokens));
                Assert.NotEqual(key, fallback.Get(key, tokens));
            }
        }

        [Fact]
        public void Zh_CN_ResolvesCoreStrings()
        {
            var zh = new DictionaryTranslationProvider(LoadJson("zh-CN.json"));

            Assert.Equal("不接待访客", zh.Get("residence.permission.closed"));
            Assert.Equal("只接待好友", zh.Get("residence.permission.friends_only"));
            Assert.Equal("欢迎所有人", zh.Get("residence.permission.open"));
            Assert.Equal("蘑菇", zh.Get("cave.choice_mushrooms"));
            Assert.Equal("果蝠", zh.Get("cave.choice_bats"));
            Assert.Equal("主农场", zh.Get("location.host_farm"));
            Assert.Equal("2 号桥梁", zh.Get("location.bridge", new { number = 2 }));
            Assert.Equal("输入 /l <消息> 或 /local <消息>", zh.Get("chat.local_usage"));
            Assert.Equal("10 分钟后新的一天就要开始了。游戏将会保存，你会回到标题画面。", zh.Get("rollover.warning_10min"));
            Assert.Equal("欢迎来到山谷，Alex！", zh.Get("security.pairing_success", new { alias = "Alex" }));
            Assert.Equal("你不在的时候得到了休息：+25 能量。", zh.Get("bed_logout.offline_rest", new { gained = 25 }));
        }

        [Fact]
        public void PlazaCatalogFormatter_ResolvesDynamicLanguageForLocationsAndDoors()
        {
            var original = CoreI18n.Current;
            try
            {
                var en = new DictionaryTranslationProvider(LoadJson("default.json"));
                var es = new DictionaryTranslationProvider(LoadJson("es.json"));

                CoreI18n.Current = en;
                Assert.Equal("Main Farm", PlazaCatalogFormatter.GetLocationDisplayName("Farm"));
                Assert.Equal("West Bridge", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_1"));
                Assert.Equal("Far West Bridge", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_2"));
                Assert.Equal("East Bridge (Blacksmith)", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_4"));
                Assert.Equal("East Bridge (Museum)", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_5"));
                Assert.Equal("West Bridge", en.Get("minecart.plaza_destination"));
                Assert.Equal("Farm 1, northwest of the Main Farm", PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_01"));
                Assert.Equal("Farm 5, northwest of West Bridge", PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_05"));

                CoreI18n.Current = es;
                Assert.Equal("Granja principal", PlazaCatalogFormatter.GetLocationDisplayName("Farm"));
                Assert.Equal("Puente Oeste", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_1"));
                Assert.Equal("Puente Oeste Lejano", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_2"));
                Assert.Equal("Puente Este (Herrería)", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_4"));
                Assert.Equal("Puente Este (Museo)", PlazaCatalogFormatter.GetLocationDisplayName("Pelican4Ever_Bridge_5"));
                Assert.Equal("Puente Oeste", es.Get("minecart.plaza_destination"));
                Assert.Equal("Granja 1, al noroeste de la Granja principal", PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_01"));
                Assert.Equal("Granja 5, al noroeste del Puente Oeste", PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_05"));
            }
            finally
            {
                CoreI18n.Current = original;
            }
        }

        [Fact]
        public void CatalogSharedOwners_ResolvesInEnEsZh()
        {
            var en = new DictionaryTranslationProvider(LoadJson("default.json"));
            var es = new DictionaryTranslationProvider(LoadJson("es.json"));
            var zh = new DictionaryTranslationProvider(LoadJson("zh-CN.json"));
            var tokens = new { owner = "Polvorón", tenant = "Aion" };

            Assert.Equal("Polvorón + Aion (tenant)", en.Get("catalog.shared_owners", tokens));
            Assert.Equal("Polvorón + Aion (inquilino)", es.Get("catalog.shared_owners", tokens));
            Assert.Equal("Polvorón + Aion（房客）", zh.Get("catalog.shared_owners", tokens));
        }

        [Fact]
        public void PlazaCatalogFormatter_DoorDescriptionIncludesRemappedSlotAlias()
        {
            var original = CoreI18n.Current;
            try
            {
                var en = new DictionaryTranslationProvider(LoadJson("default.json"));
                var es = new DictionaryTranslationProvider(LoadJson("es.json"));
                var zh = new DictionaryTranslationProvider(LoadJson("zh-CN.json"));

                CoreI18n.Current = en;
                Assert.Equal(
                    "Farm 2, northeast of the Main Farm (leads to Farm 06)",
                    PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_02", defaultSlotId: "Pelican4Ever_Farm_06"));
                Assert.Equal(
                    "Farm 2, northeast of the Main Farm",
                    PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_02", defaultSlotId: "Pelican4Ever_Farm_02"));

                CoreI18n.Current = es;
                Assert.Equal(
                    "Granja 2, al noreste de la Granja principal (lleva a la Granja 06)",
                    PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_02", defaultSlotId: "Pelican4Ever_Farm_06"));

                CoreI18n.Current = zh;
                Assert.Contains("06", PlazaCatalogFormatter.GetDoorDescription("Farm_Portal_02", defaultSlotId: "Pelican4Ever_Farm_06"));
            }
            finally
            {
                CoreI18n.Current = original;
            }
        }
    }
}
