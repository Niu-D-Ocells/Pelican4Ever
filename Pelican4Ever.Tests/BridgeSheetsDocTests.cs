using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    /// <summary>
    /// Las fichas de <c>docs/puentes.md</c> (issue #48) deben coincidir con <see cref="HostPlazaLayout"/>,
    /// <c>doors.json</c> y la topología que se publica a Voyager.
    /// </summary>
    public class BridgeSheetsDocTests
    {
        private const int Slots = HostPlazaLayout.MaxFarmSlotCount;
        private static readonly int[] ValidSlotCounts = Enumerable.Range(1, 16).Concat(new[] { 32, 64 }).ToArray();

        private static IEnumerable<PlazaLocation> Bridges =>
            HostPlazaLayout.Chain(Slots).Where(l => HostPlazaLayout.TryParseBridgeNumber(l.Name, out _));

        [Fact]
        public void PassagesTable_MatchesHostPlazaLayout()
        {
            using JsonDocument i18n = JsonDocument.Parse(File.ReadAllText(RepoFile("Pelican4Ever", "i18n", "es.json")));
            var rows = new List<string>
            {
                "| Puente | Nombre en el juego | Cadena | Desde | Paso oeste | Paso este |",
                "| --- | --- | --- | --- | --- | --- |"
            };
            foreach (PlazaLocation bridge in Bridges)
            {
                HostPlazaLayout.TryParseBridgeNumber(bridge.Name, out int n);
                string name = i18n.RootElement.GetProperty(HostPlazaLayout.GetBridgeDisplayNameKey(n)).GetString()!;
                string chain = n <= HostPlazaLayout.MaxWestBridges ? "Oeste" : n % 2 == 0 ? "Este, Herrería" : "Este, Museo";
                int from = ValidSlotCounts.First(s => HostPlazaLayout.BridgeCount(s) >= n);
                rows.Add($"| {n} | {name} | {chain} | {from} | {Passage(bridge.West)} | {Passage(bridge.East)} |");
            }

            AssertBlock("fichas-pasos", rows);
        }

        [Fact]
        public void PortalsTable_MatchesDoorCatalogAndMinecartNetwork()
        {
            List<Door> doors = LoadDoors();
            Dictionary<int, string> destinations = MinecartPlazaLogic.GetActiveMinecartDestinations(Slots)
                .ToDictionary(d => d.BridgeNumber, d => $"`{d.DestinationId}`");
            var rows = new List<string>
            {
                "| Puente | Norte izquierda | Norte derecha | Sur izquierda | Sur derecha | Destino de vagoneta | Dibujo |",
                "| --- | --- | --- | --- | --- | --- | --- |"
            };
            foreach (PlazaLocation bridge in Bridges)
            {
                HostPlazaLayout.TryParseBridgeNumber(bridge.Name, out int n);
                string Slot(int x, int y) => doors.Single(d => d.Location == bridge.Name && d.X == x && d.Y == y).Slot[^2..];
                string design = bridge.West == null ? "OesteSellado" : bridge.East == null ? "EsteSellado" : "Abierto";
                rows.Add($"| {n} | {Slot(8, 1)} | {Slot(25, 1)} | {Slot(8, 28)} | {Slot(25, 28)} | {destinations.GetValueOrDefault(n, "Solo salida")} | `{design}` |");
            }

            AssertBlock("fichas-portales", rows);
        }

        /// <summary>Lo que la página da como común a todos los puentes, contrastado con el snapshot publicado.</summary>
        [Fact]
        public void CommonData_MatchesTopologySnapshot()
        {
            List<DoorSpec> doors = LoadDoors()
                .Select(d => new DoorSpec(d.Id, d.Location, d.X, d.Y, d.Y < 15 ? PortalEdge.North : PortalEdge.South, d.Slot, d.MailboxX, d.MailboxY))
                .ToList();
            Dictionary<string, DoorAssignment> claimed = doors.ToDictionary(
                d => d.DoorId,
                d => new DoorAssignment { DoorId = d.DoorId, FarmSlotId = d.DefaultSlotId, FarmType = "Standard", OwnerId = 1 });
            PelicanBridgeTopologySnapshotDto topology = BridgeMapTopologyBuilder.Build(
                Slots, doors, claimed, new Dictionary<string, AnnexAssignment>());

            List<PelicanBridgeMapDescriptor> maps = topology.Maps.Where(m => m.Kind == "bridge").ToList();
            Assert.Equal(HostPlazaLayout.MaxBridges, maps.Count);
            foreach (PelicanBridgeMapDescriptor map in maps)
            {
                Assert.Equal((35, 30), (map.Width, map.Height));
                Assert.False(topology.BlockedVanillaExits.ContainsKey(map.Id));

                var passages = topology.Warps.Where(w => w.Kind == "bridge_passage" && w.OriginMap == map.Id).ToList();
                Assert.All(passages, w => Assert.True(w.OriginX is 0 or 34 && w.OriginY is >= 22 and <= 25));

                var portals = topology.Warps.Where(w => w.Kind == "residence_portal" && w.OriginMap == map.Id)
                    .Select(w => (w.OriginX, w.OriginY)).ToHashSet();
                Assert.Equal(
                    (from x in new[] { 8, 9, 25, 26 } from y in new[] { 0, 1, 28, 29 } select (x, y)).ToHashSet(), portals);

                var returns = topology.Warps.Where(w => w.Kind == "residence_return" && w.DestinationMap == map.Id)
                    .Select(w => (w.DestinationX, w.DestinationY, w.DestinationFacing)).ToHashSet();
                Assert.Equal(new[] { (8, 3, 2), (25, 3, 2), (8, 26, 0), (25, 26, 0) }.ToHashSet(), returns);

                var arrivals = topology.Warps.Where(w => w.Kind is "bridge_passage" or "town_gate" && w.DestinationMap == map.Id)
                    .Select(w => (w.DestinationX, w.DestinationY, w.DestinationFacing));
                Assert.All(arrivals, a => Assert.Contains(a, new[] { (1, 23, 1), (1, 24, 1), (33, 24, 3) }));

                Assert.Equal(
                    new[] { (7, 2), (24, 2), (7, 27), (24, 27) }.ToHashSet(),
                    LoadDoors().Where(d => d.Location == map.Id).Select(d => (d.MailboxX, d.MailboxY)).ToHashSet());
            }
        }

        private static string Passage(PlazaPassage? p)
        {
            if (p == null)
                return "Cerrado";
            string target = HostPlazaLayout.TryParseBridgeNumber(p.TargetLocation, out int n)
                ? $"Puente {n}"
                : p.TargetLocation == HostPlazaLayout.HostFarm ? "Granja Host" : $"`{p.TargetLocation}`";
            return $"{target} ({p.ArrivalX}, {p.ArrivalY})";
        }

        private static void AssertBlock(string marker, IEnumerable<string> expectedRows)
        {
            string doc = File.ReadAllText(RepoFile("docs", "puentes.md")).Replace("\r\n", "\n");
            string open = $"<!-- {marker} -->\n", close = $"<!-- /{marker} -->";
            int start = doc.IndexOf(open, StringComparison.Ordinal) + open.Length;
            int end = doc.IndexOf(close, StringComparison.Ordinal);
            Assert.True(start >= open.Length && end >= start, $"Falta el bloque {marker} en docs/puentes.md.");

            string expected = string.Join("\n", expectedRows);
            Assert.True(expected == doc[start..end].Trim('\n'), $"docs/puentes.md no coincide con el código. Bloque {marker} esperado:\n{expected}\n");
        }

        private sealed record Door(string Id, string Location, int X, int Y, string Slot, int MailboxX, int MailboxY);

        private static List<Door> LoadDoors()
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(RepoFile("Pelican4Ever", "assets", "doors.json")));
            JsonElement list = json.RootElement.ValueKind == JsonValueKind.Array
                ? json.RootElement
                : json.RootElement.EnumerateObject().First(p => p.Value.ValueKind == JsonValueKind.Array).Value;
            return list.EnumerateArray().Select(d => new Door(
                d.GetProperty("DoorId").GetString()!, d.GetProperty("LocationName").GetString()!,
                d.GetProperty("TownTileX").GetInt32(), d.GetProperty("TownTileY").GetInt32(),
                d.GetProperty("DefaultSlotId").GetString()!,
                d.GetProperty("MailboxTileX").GetInt32(), d.GetProperty("MailboxTileY").GetInt32())).ToList();
        }

        private static string RepoFile(params string[] parts)
        {
            DirectoryInfo? dir = new(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Pelican4Ever.sln")))
                dir = dir.Parent;
            return Path.Combine(new[] { dir?.FullName ?? "." }.Concat(parts).ToArray());
        }
    }
}
