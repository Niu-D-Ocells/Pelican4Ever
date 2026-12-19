using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.World;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;

namespace Pelican4Ever.Framework
{
    /// <summary>
    /// Lee del juego la ficha de un granjero y los cofres de su residencia (TASK-3018).
    ///
    /// Sólo lee: se ejecuta en el hilo del juego desde <c>AdminApiModule</c> y nunca escribe
    /// en el <c>Farmer</c> (el de un peón remoto pertenece a su cliente). Devuelve null si el
    /// jugador no existe en la partida cargada, para que la API responda 404 y no una ficha vacía.
    /// </summary>
    internal static class FarmerSheetBuilder
    {
        /// <summary>El granjero del jugador, conectado o no (los peones desconectados viven en el estado de la partida).</summary>
        private static Farmer? FindFarmer(long playerId)
        {
            if (!Context.IsWorldReady)
                return null;
            return Game1.getAllFarmers().FirstOrDefault(f => f != null && f.UniqueMultiplayerID == playerId);
        }

        public static HostFarmerSheetDto? BuildSheet(long playerId)
        {
            Farmer? farmer = FindFarmer(playerId);
            if (farmer == null)
                return null;

            bool online = Game1.getOnlineFarmers().Any(f => f.UniqueMultiplayerID == playerId);
            var levels = new[]
            {
                farmer.farmingLevel.Value, farmer.fishingLevel.Value, farmer.foragingLevel.Value,
                farmer.miningLevel.Value, farmer.combatLevel.Value, farmer.luckLevel.Value,
            };
            var experience = Enumerable.Range(0, FarmerSheetLogic.SkillNames.Count)
                .Select(i => i < farmer.experiencePoints.Length ? farmer.experiencePoints[i] : 0)
                .ToArray();

            var friendships = new List<HostFriendshipDto>();
            foreach (KeyValuePair<string, Friendship> pair in farmer.friendshipData.Pairs)
            {
                if (pair.Value == null)
                    continue;
                NPC? npc = Game1.getCharacterFromName(pair.Key);
                friendships.Add(new HostFriendshipDto
                {
                    Npc = pair.Key,
                    DisplayName = npc?.displayName ?? pair.Key,
                    Points = pair.Value.Points,
                    Hearts = FarmerSheetLogic.Hearts(pair.Value.Points),
                    Status = pair.Value.Status.ToString(),
                });
            }

            var quests = new List<HostQuestDto>();
            foreach (var quest in farmer.questLog)
            {
                if (quest == null)
                    continue;
                quests.Add(new HostQuestDto
                {
                    Title = quest.GetName() ?? string.Empty,
                    DaysLeft = quest.IsTimedQuest() ? quest.daysLeft.Value : null,
                });
            }

            Color hair = farmer.hairstyleColor.Value;
            Color pants = farmer.GetPantsColor();
            Color eyes = farmer.newEyeColor.Value;

            return new HostFarmerSheetDto
            {
                PlayerId = playerId,
                Name = farmer.Name ?? string.Empty,
                IsOnline = online,
                Money = farmer.Money,
                SharedWallet = !Game1.player.team.useSeparateWallets.Value,
                TotalMoneyEarned = farmer.totalMoneyEarned,
                Stamina = (int)Math.Round(farmer.Stamina),
                MaxStamina = farmer.MaxStamina,
                Health = farmer.health,
                MaxHealth = farmer.maxHealth,
                Skills = FarmerSheetLogic.BuildSkills(levels, experience, farmer.professions),
                Inventory = ToStacks(farmer.Items),
                InventoryCapacity = farmer.MaxItems,
                Friendships = FarmerSheetLogic.SortFriendships(friendships),
                Quests = quests,
                Stats = new HostFarmerStatsDto
                {
                    DaysPlayed = farmer.stats.DaysPlayed,
                    ItemsShipped = farmer.stats.ItemsShipped,
                    FishCaught = farmer.stats.FishCaught,
                    MonstersKilled = farmer.stats.MonstersKilled,
                    GeodesCracked = farmer.stats.GeodesCracked,
                },
                UnreadMail = farmer.mailbox.Count,
                Appearance = new HostFarmerAppearanceDto
                {
                    HairColor = FarmerSheetLogic.HexColor(hair.R, hair.G, hair.B),
                    PantsColor = FarmerSheetLogic.HexColor(pants.R, pants.G, pants.B),
                    EyeColor = FarmerSheetLogic.HexColor(eyes.R, eyes.G, eyes.B),
                    SkinIndex = farmer.skin.Value,
                    IsMale = farmer.IsMale,
                },
            };
        }

        public static HostFarmerChestsDto? BuildChests(long playerId, ServerWorldState state)
        {
            if (FindFarmer(playerId) == null)
                return null;

            var result = new HostFarmerChestsDto { PlayerId = playerId };
            DoorAssignment? residence = state.FindResidenceOf(playerId);
            if (residence == null || string.IsNullOrWhiteSpace(residence.FarmSlotId))
                return result;

            string slot = residence.FarmSlotId;
            result.ResidenceSlotId = slot;
            IReadOnlyList<string> fixedNames = FarmerSheetLogic.ResidenceLocationNames(
                slot,
                ResidenceUpgradeLogic.GetSlotCellarName(slot),
                ResidenceUpgradeLogic.GetSlotGreenhouseName(slot),
                state.GetAnnexesForResidence(slot).Select(a => a.AnnexId));

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var chests = new List<HostChestDto>();
            foreach (string name in fixedNames)
            {
                GameLocation? location = Game1.getLocationFromName(name);
                if (location != null)
                    CollectChests(location, playerId, visited, chests);
            }

            result.OmittedChests = FarmerSheetLogic.CapChests(chests);
            result.Chests = chests;
            return result;
        }

        /// <summary>Cofres de una ubicación y, recursivamente, de los interiores de sus edificios.</summary>
        private static void CollectChests(GameLocation location, long playerId, HashSet<string> visited, List<HostChestDto> chests)
        {
            string name = location.NameOrUniqueName ?? string.Empty;
            if (!visited.Add(name))
                return;

            foreach (StardewValley.Object obj in location.objects.Values)
            {
                if (obj is not Chest chest || !chest.playerChest.Value)
                    continue;
                Color color = chest.playerChoiceColor.Value;
                chests.Add(new HostChestDto
                {
                    LocationName = name,
                    TileX = (int)chest.TileLocation.X,
                    TileY = (int)chest.TileLocation.Y,
                    Kind = chest.SpecialChestType.ToString(),
                    Color = color == Color.Black ? string.Empty : FarmerSheetLogic.HexColor(color.R, color.G, color.B),
                    Capacity = chest.GetActualCapacity(),
                    Items = ToStacks(chest.GetItemsForPlayer(playerId)),
                });
            }

            if (location is StardewValley.Locations.FarmHouse house && house.fridge.Value is Chest fridge)
            {
                chests.Add(new HostChestDto
                {
                    LocationName = name,
                    Kind = "Fridge",
                    Capacity = fridge.GetActualCapacity(),
                    Items = ToStacks(fridge.Items),
                });
            }

            foreach (var building in location.buildings)
            {
                GameLocation? indoors = building?.GetIndoors();
                if (indoors != null)
                    CollectChests(indoors, playerId, visited, chests);
            }
        }

        private static List<HostItemStackDto> ToStacks(IList<Item?> items)
        {
            var stacks = new List<HostItemStackDto>();
            for (int i = 0; i < items.Count; i++)
            {
                Item? item = items[i];
                if (item == null)
                    continue;
                stacks.Add(new HostItemStackDto
                {
                    Slot = i,
                    ItemId = item.QualifiedItemId ?? string.Empty,
                    Name = item.DisplayName ?? string.Empty,
                    Stack = item.Stack,
                    Quality = item.Quality,
                    Category = item.Category,
                });
            }
            return stacks;
        }
    }
}
