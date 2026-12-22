using System.Collections.Generic;
using System.Linq;
using Pelican4Ever.Core.Admin;
using Xunit;

namespace Pelican4Ever.Tests
{
    /// <summary>
    /// TASK-3018: la ficha del granjero que lee Yuki. Lo que se prueba aquí es lo que, mal hecho,
    /// enseñaría a un jugador datos equivocados o haría variar la respuesta entre dos lecturas.
    /// </summary>
    public class FarmerSheetLogicTests
    {
        [Fact]
        public void Las_profesiones_van_a_su_habilidad_y_por_su_nombre()
        {
            List<HostFarmerSkillDto> skills = FarmerSheetLogic.BuildSkills(
                new[] { 10, 6, 5, 10, 3, 0 },
                new[] { 15000, 4000, 2500, 15000, 900, 0 },
                new[] { 0, 4, 18, 23, 6 });

            Assert.Equal(new[] { "Farming", "Fishing", "Foraging", "Mining", "Combat", "Luck" }, skills.Select(s => s.Name));
            Assert.Equal(new[] { "Rancher", "Artisan" }, skills[0].Professions);
            Assert.Equal(new[] { "Fisher" }, skills[1].Professions);
            Assert.Empty(skills[2].Professions);
            Assert.Equal(new[] { "Miner", "Gemologist" }, skills[3].Professions);
            Assert.Equal(10, skills[3].Level);
            Assert.Equal(15000, skills[3].Experience);
        }

        [Fact]
        public void Una_profesion_de_otro_mod_no_se_pierde_ni_se_inventa_su_nombre()
        {
            List<HostFarmerSkillDto> skills = FarmerSheetLogic.BuildSkills(new int[6], new int[6], new[] { 77, 24, 77 });
            Assert.Equal(new[] { "Fighter" }, skills[4].Professions);
            Assert.Equal(new[] { "Profession #77" }, skills[5].Professions);
        }

        [Fact]
        public void Niveles_y_experiencia_negativos_o_ausentes_quedan_en_cero()
        {
            List<HostFarmerSkillDto> skills = FarmerSheetLogic.BuildSkills(new[] { -1 }, new[] { -50 }, new int[0]);
            Assert.All(skills, s => { Assert.Equal(0, s.Level); Assert.Equal(0, s.Experience); });
            Assert.Equal(6, skills.Count);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(249, 0)]
        [InlineData(250, 1)]
        [InlineData(1520, 6)]
        [InlineData(3500, 14)]
        [InlineData(-30, 0)]
        public void Los_corazones_son_completos_a_250_puntos(int points, int hearts)
        {
            Assert.Equal(hearts, FarmerSheetLogic.Hearts(points));
        }

        [Fact]
        public void Las_amistades_salen_de_mas_a_menos_y_estables_ante_empates()
        {
            var sorted = FarmerSheetLogic.SortFriendships(new[]
            {
                new HostFriendshipDto { Npc = "Robin", Points = 500 },
                new HostFriendshipDto { Npc = "Abigail", Points = 500 },
                new HostFriendshipDto { Npc = "Leah", Points = 2000 },
                new HostFriendshipDto { Npc = " ", Points = 9999 },
            });
            Assert.Equal(new[] { "Leah", "Abigail", "Robin" }, sorted.Select(f => f.Npc));
        }

        [Fact]
        public void Los_cofres_se_ordenan_y_se_recortan_diciendo_cuantos_faltan()
        {
            var chests = Enumerable.Range(0, FarmerSheetLogic.MaxChests + 5)
                .Select(i => new HostChestDto { LocationName = i % 2 == 0 ? "B" : "A", TileX = i, TileY = 100 - i })
                .ToList();
            int omitted = FarmerSheetLogic.CapChests(chests);
            Assert.Equal(5, omitted);
            Assert.Equal(FarmerSheetLogic.MaxChests, chests.Count);
            Assert.Equal("A", chests[0].LocationName);
            Assert.True(chests.Zip(chests.Skip(1)).All(p =>
                string.CompareOrdinal(p.First.LocationName, p.Second.LocationName) < 0
                || (p.First.LocationName == p.Second.LocationName && p.First.TileY <= p.Second.TileY)));
        }

        [Fact]
        public void La_residencia_abarca_granja_cueva_bodega_invernadero_y_anexos_sin_repetir()
        {
            IReadOnlyList<string> names = FarmerSheetLogic.ResidenceLocationNames(
                "Pelican4Ever_Farm_02", "Cellar_02", "Greenhouse_02", new[] { "Annex_02_W", "", "Annex_02_W" });
            Assert.Equal(new[] { "Pelican4Ever_Farm_02", "Pelican4Ever_Farm_02_Cave", "Cellar_02", "Greenhouse_02", "Annex_02_W" }, names);
            Assert.Empty(FarmerSheetLogic.ResidenceLocationNames("", "x", "y", new[] { "z" }));
        }

        [Theory]
        [InlineData("-1375562964767351794", true, -1375562964767351794)]
        [InlineData(" 42 ", true, 42)]
        [InlineData("0", false, 0)]
        [InlineData("abc", false, 0)]
        [InlineData(null, false, 0)]
        [InlineData("1e5", false, 0)]
        public void El_playerId_del_query_se_valida(string? raw, bool ok, long expected)
        {
            Assert.Equal(ok, FarmerSheetLogic.TryParsePlayerId(raw, out long id));
            if (ok) Assert.Equal(expected, id);
        }

        [Fact]
        public void Los_colores_salen_en_hex_de_seis_cifras()
        {
            Assert.Equal("#0A0BFF", FarmerSheetLogic.HexColor(10, 11, 255));
        }

        [Fact]
        public void Las_rutas_de_la_ficha_son_de_lectura()
        {
            foreach (string path in new[] { "/api/v1/host/farmer", "/api/v1/host/farmer/chests" })
            {
                HostApiRouteSpec? route = HostApiCatalog.MatchRoute("GET", path + "?playerId=5");
                Assert.NotNull(route);
                Assert.False(route!.MutatesGameState);
                Assert.Null(HostApiCatalog.MatchRoute("POST", path));
            }
        }
    }
}
