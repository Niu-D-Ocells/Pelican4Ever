using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.Quests;
using Pelican4Ever.Core.World;
using Pelican4Ever.Framework;
using Pelican4Ever.Models;
using Pelican4Ever.UI;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Museum;
using StardewValley.Locations;
using StardewValley.Menus;

namespace Pelican4Ever.Modules
{
    /// <summary>
    /// Colección personal de Gunther / Museo: mantiene la vitrina física compartida intacta
    /// (<c>Game1.netWorldState.Value.MuseumPieces</c>) y permite que cada jugador done exactamente
    /// 1 unidad de cada artefacto o mineral donable para su progreso y recompensas individuales.
    /// </summary>
    public sealed class PersonalMuseumModule : IModule
    {
        private static ModContext? context;
        private static Farmer? activeRewardQueryPlayer;
        private static readonly Dictionary<(long PlayerId, string ItemId), string> inFlightDonations = new();
        private static readonly HashSet<string> knownGlobalMuseumItems = new(StringComparer.OrdinalIgnoreCase);

        private sealed class MuseumClickState
        {
            public bool WasHoldingMuseumPiece;
            public string? HeldItemId;
            public int PrevPieceCount;
        }

        public string Name => "PersonalMuseum";

        public ModuleSide Side => ModuleSide.Both;

        public void Register(ModContext ctx)
        {
            context = ctx;

            ctx.Helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
            ctx.Helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
            {
                inFlightDonations.Clear();
                knownGlobalMuseumItems.Clear();
            };
            ctx.Helper.Events.Multiplayer.PeerConnected += OnPeerConnected;
            ctx.Helper.Events.Multiplayer.PeerDisconnected += (_, e) =>
            {
                var stale = inFlightDonations.Keys.Where(k => k.PlayerId == e.Peer.PlayerID).ToList();
                foreach (var key in stale)
                    inFlightDonations.Remove(key);
            };
            ctx.Helper.Events.Multiplayer.ModMessageReceived += OnModMessageReceived;

            ctx.Patch(
                "LibraryMuseum.OpenGuntherDialogueMenu.Personal",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(LibraryMuseum), "OpenGuntherDialogueMenu"),
                prefix: new HarmonyMethod(typeof(PersonalMuseumModule), nameof(Prefix_OpenGuntherDialogueMenu)));

            ctx.Patch(
                "LibraryMuseum.getRewardsForPlayer.PersonalScope",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(LibraryMuseum), nameof(LibraryMuseum.getRewardsForPlayer), new[] { typeof(Farmer) }),
                prefix: new HarmonyMethod(typeof(PersonalMuseumModule), nameof(Prefix_GetRewardsForPlayer)),
                finalizer: new HarmonyMethod(typeof(PersonalMuseumModule), nameof(Finalizer_GetRewardsForPlayer)));

            ctx.Patch(
                "LibraryMuseum.GetDonatedByContextTag.PersonalCount",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(LibraryMuseum), nameof(LibraryMuseum.GetDonatedByContextTag),
                    new[] { typeof(Dictionary<string, MuseumRewards>) }),
                prefix: new HarmonyMethod(typeof(PersonalMuseumModule), nameof(Prefix_GetDonatedByContextTag)));

            ctx.Patch(
                "MuseumMenu.receiveLeftClick.RecordPlaced",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(MuseumMenu), nameof(MuseumMenu.receiveLeftClick),
                    new[] { typeof(int), typeof(int), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(PersonalMuseumModule), nameof(Prefix_MuseumMenu_ReceiveLeftClick)),
                postfix: new HarmonyMethod(typeof(PersonalMuseumModule), nameof(Postfix_MuseumMenu_ReceiveLeftClick)));
        }

        private static void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
        {
            inFlightDonations.Clear();
            knownGlobalMuseumItems.Clear();
            if (context == null)
                return;

            if (Context.IsMainPlayer)
            {
                foreach (string id in GetGlobalMuseumItemIds())
                    knownGlobalMuseumItems.Add(id);

                var hostRec = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
                hostRec.MuseumDonations ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                int backfilled = MuseumDonationLogic.BackfillHostDonations(
                    hostRec.MuseumDonations,
                    Game1.netWorldState.Value.MuseumPieces.Values,
                    context.WorldState.MuseumHostBackfillDone);
                if (!context.WorldState.MuseumHostBackfillDone)
                {
                    context.WorldState.MuseumHostBackfillDone = true;
                    if (backfilled > 0)
                        context.Monitor.Log($"[PersonalMuseum] Backfill inicial del anfitrión: {backfilled} piezas copiadas desde MuseumPieces.", LogLevel.Info);
                }
            }
            else
            {
                context.Helper.Multiplayer.SendMessage(
                    new object(),
                    MuseumMessages.RequestSync,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }
        }

        private static void OnPeerConnected(object? sender, PeerConnectedEventArgs e)
        {
            if (Context.IsMainPlayer && context != null && Context.IsWorldReady)
                SendSyncTo(e.Peer.PlayerID);
        }

        public static bool Prefix_OpenGuntherDialogueMenu(LibraryMuseum __instance)
        {
            if (context == null || !Context.IsWorldReady || Game1.player == null)
                return true;

            if (!Context.IsMainPlayer)
            {
                context.Helper.Multiplayer.SendMessage(
                    new object(),
                    MuseumMessages.RequestSync,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }

            var donations = GetLocalDonations();
            int totalCatalog = GetDonatableCatalogIds().Count;
            bool hasNewToMuseum = __instance.doesFarmerHaveAnythingToDonate(Game1.player);
            bool hasRewards = __instance.getRewardsForPlayer(Game1.player).Count > 0;
            bool hasDisplayPieces = Game1.netWorldState.Value.MuseumPieces.Length > 0;

            var choices = new List<Response>();
            if (hasNewToMuseum)
                choices.Add(new Response("DonateNew", Game1.content.LoadString("Strings\\Locations:ArchaeologyHouse_Gunther_Donate")));

            choices.Add(new Response("PersonalCollection", I18n.Get("museum.gunther.collection", new { count = donations.Count, total = totalCatalog })));

            if (hasRewards)
                choices.Add(new Response("CollectRewards", Game1.content.LoadString("Strings\\Locations:ArchaeologyHouse_Gunther_Collect")));

            if (hasDisplayPieces)
                choices.Add(new Response("Rearrange", I18n.Get("museum.gunther.rearrange")));

            choices.Add(new Response("Leave", Game1.content.LoadString("Strings\\Locations:ArchaeologyHouse_Gunther_Leave")));

            QuestionDialog.Ask(
                I18n.Get("museum.gunther.prompt", new { count = donations.Count, total = totalCatalog }),
                choices.ToArray(),
                (who, answer) =>
                {
                    Game1.dialogueUp = false;
                    if (Game1.player != null)
                        Game1.player.CanMove = true;

                    if (answer == "DonateNew")
                    {
                        OpenManualDonationMenu(__instance);
                    }
                    else if (answer == "PersonalCollection")
                    {
                        Game1.playSound("bigSelect");
                        Game1.activeClickableMenu = new GuntherCollectionMenu(context, __instance);
                    }
                    else if (answer == "CollectRewards")
                    {
                        __instance.OpenRewardMenu();
                    }
                    else if (answer == "Rearrange")
                    {
                        var mtx = AccessTools.Field(typeof(LibraryMuseum), "mutex")?.GetValue(__instance) as StardewValley.Network.NetMutex;
                        if (mtx?.IsLocked() == true)
                            Game1.drawObjectDialogue(Game1.content.LoadString("Strings\\UI:NPC_Busy", Game1.RequireCharacter("Gunther").displayName));
                        else
                            __instance.OpenRearrangeMenu();
                    }
                });

            return false;
        }

        internal static void OpenManualDonationMenu(LibraryMuseum museum)
        {
            var mtx = AccessTools.Field(typeof(LibraryMuseum), "mutex")?.GetValue(museum) as StardewValley.Network.NetMutex;
            if (mtx?.IsLocked() == true)
            {
                Game1.drawObjectDialogue(Game1.content.LoadString("Strings\\UI:NPC_Busy", Game1.RequireCharacter("Gunther").displayName));
                return;
            }
            museum.OpenDonationMenu();
        }

        private static void Prefix_MuseumMenu_ReceiveLeftClick(MuseumMenu __instance, out MuseumClickState __state)
        {
            var holdingField = AccessTools.Field(typeof(MuseumMenu), "holdingMuseumPiece");
            bool wasHolding = holdingField?.GetValue(__instance) is bool b && b;
            __state = new MuseumClickState
            {
                WasHoldingMuseumPiece = wasHolding,
                HeldItemId = __instance.heldItem?.QualifiedItemId,
                PrevPieceCount = Game1.netWorldState?.Value?.MuseumPieces?.Length ?? 0
            };
        }

        private static void Postfix_MuseumMenu_ReceiveLeftClick(MuseumMenu __instance, MuseumClickState __state)
        {
            if (context == null || !Context.IsWorldReady || Game1.player == null || __state == null)
                return;

            if (__state.WasHoldingMuseumPiece || string.IsNullOrEmpty(__state.HeldItemId))
                return;

            int newCount = Game1.netWorldState?.Value?.MuseumPieces?.Length ?? 0;
            if (newCount <= __state.PrevPieceCount)
                return;

            string normalized = MuseumDonationLogic.NormalizeQualifiedObjectId(__state.HeldItemId);
            if (Context.IsMainPlayer)
            {
                HandleRecordPlaced(Game1.player.UniqueMultiplayerID, normalized);
            }
            else if (Game1.MasterPlayer != null)
            {
                context.Helper.Multiplayer.SendMessage(
                    new MuseumDonateRequestPayload { ItemId = normalized },
                    MuseumMessages.RecordPlaced,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }
        }

        public static void Prefix_GetRewardsForPlayer(Farmer player)
        {
            activeRewardQueryPlayer = player;
        }

        public static Exception? Finalizer_GetRewardsForPlayer(Exception? __exception)
        {
            activeRewardQueryPlayer = null;
            return __exception;
        }

        public static bool Prefix_GetDonatedByContextTag(
            Dictionary<string, MuseumRewards> museumRewardData,
            ref Dictionary<string, int> __result)
        {
            if (context == null || !Context.IsWorldReady || museumRewardData == null)
                return true;

            Farmer? target = activeRewardQueryPlayer ?? Game1.player;
            if (target == null)
                return true;

            var targetTags = new HashSet<string>(StringComparer.Ordinal);
            foreach (MuseumRewards reward in museumRewardData.Values)
            {
                if (reward?.TargetContextTags == null)
                    continue;
                foreach (var req in reward.TargetContextTags)
                {
                    if (req?.Tag != null)
                        targetTags.Add(req.Tag);
                }
            }

            context.WorldState.Players.TryGetValue(target.UniqueMultiplayerID, out var rec);
            __result = MuseumDonationLogic.CountPersonalDonationsByTag(
                rec?.MuseumDonations,
                targetTags,
                (itemId, tag) => ItemContextTagManager.HasBaseTag(itemId, tag));
            return false;
        }

        internal static HashSet<string> GetLocalDonations()
        {
            if (context == null || Game1.player == null)
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var rec = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
            rec.MuseumDonations ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return rec.MuseumDonations;
        }

        internal static HashSet<string> GetGlobalMuseumItemIds()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Game1.netWorldState?.Value?.MuseumPieces == null)
                return set;

            foreach (string raw in Game1.netWorldState.Value.MuseumPieces.Values)
            {
                string norm = MuseumDonationLogic.NormalizeQualifiedObjectId(raw);
                if (!string.IsNullOrEmpty(norm))
                    set.Add(norm);
            }
            return set;
        }

        internal static List<string> GetDonatableCatalogIds()
        {
            var ids = new List<string>();
            var objects = Game1.objectData;
            if (objects == null)
                return ids;

            foreach (string key in objects.Keys)
            {
                string qualified = MuseumDonationLogic.NormalizeQualifiedObjectId(key);
                if (LibraryMuseum.IsItemSuitableForDonation(qualified, checkDonatedItems: false))
                    ids.Add(qualified);
            }

            return ids;
        }

        internal static bool HasOneInLocalInventory(string qualifiedItemId)
        {
            if (Game1.player == null)
                return false;

            foreach (Item? item in Game1.player.Items)
            {
                if (item != null && string.Equals(item.QualifiedItemId, qualifiedItemId, StringComparison.OrdinalIgnoreCase) && item.Stack >= 1)
                    return true;
            }
            return false;
        }

        internal static void RequestDonateItem(string qualifiedItemId)
        {
            if (context == null || Game1.player == null)
                return;

            string normalized = MuseumDonationLogic.NormalizeQualifiedObjectId(qualifiedItemId);
            if (!HasOneInLocalInventory(normalized))
            {
                ShowFeedback("museum.error.missing_item", isError: true);
                return;
            }

            if (Context.IsMainPlayer)
            {
                HandleDonateRequest(Game1.player.UniqueMultiplayerID, normalized);
            }
            else
            {
                context.Helper.Multiplayer.SendMessage(
                    new MuseumDonateRequestPayload { ItemId = normalized },
                    MuseumMessages.DonateRequest,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }
        }

        private void OnModMessageReceived(object? sender, ModMessageReceivedEventArgs e)
        {
            if (context == null || e.FromModID != context.Manifest.UniqueID)
                return;

            if (Context.IsMainPlayer)
            {
                if (e.Type == MuseumMessages.RequestSync)
                    SendSyncTo(e.FromPlayerID);
                else if (e.Type == MuseumMessages.DonateRequest && e.ReadAs<MuseumDonateRequestPayload>() is { } req)
                    HandleDonateRequest(e.FromPlayerID, req.ItemId);
                else if (e.Type == MuseumMessages.RecordPlaced && e.ReadAs<MuseumDonateRequestPayload>() is { } placed)
                    HandleRecordPlaced(e.FromPlayerID, placed.ItemId);
                else if (e.Type == MuseumMessages.DonateAck && e.ReadAs<MuseumDonateAckPayload>() is { } ack)
                    HandleClientDonateAck(e.FromPlayerID, ack);
                return;
            }

            if (e.FromPlayerID != Game1.MasterPlayer.UniqueMultiplayerID || !Context.IsWorldReady)
                return;

            if (e.Type == MuseumMessages.SyncState && e.ReadAs<MuseumSyncPayload>() is { } sync && sync.PersonalDonations != null)
            {
                var localRec = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
                localRec.MuseumDonations = new HashSet<string>(sync.PersonalDonations.Select(MuseumDonationLogic.NormalizeQualifiedObjectId), StringComparer.OrdinalIgnoreCase);
                NotifyMenuRefresh();
            }
            else if (e.Type == MuseumMessages.ConsumeItem && e.ReadAs<MuseumConsumePayload>() is { } consume)
            {
                ExecuteClientDonation(consume);
            }
            else if (e.Type == MuseumMessages.DonateResult && e.ReadAs<MuseumDonateResultPayload>() is { } result)
            {
                if (result.Success && result.UnlockedRustyKey && context.Config.IndividualMuseumRustyKey)
                    ApplyLocalRustyKeyUnlock();
                if (result.Success && result.CompletedAll)
                    Game1.player.achievements.Add(MuseumDonationLogic.CompleteCollectionAchievementId);
                ShowFeedback(result.MessageKey, isError: !result.Success);
                NotifyMenuRefresh();
            }
        }

        private static void SendSyncTo(long playerId)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            Farmer? f = Game1.GetPlayer(playerId);
            var rec = context.WorldState.GetOrCreatePlayer(playerId, f?.Name ?? string.Empty);
            rec.MuseumDonations ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            context.Helper.Multiplayer.SendMessage(
                new MuseumSyncPayload { PersonalDonations = rec.MuseumDonations.ToList() },
                MuseumMessages.SyncState,
                new[] { context.Manifest.UniqueID },
                new[] { playerId });
        }

        private static void HandleDonateRequest(long playerId, string rawItemId)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            string normalized = MuseumDonationLogic.NormalizeQualifiedObjectId(rawItemId);
            if (!LibraryMuseum.IsItemSuitableForDonation(normalized, checkDonatedItems: false))
            {
                SendDonateResult(playerId, normalized, false, "museum.error.not_donatable", false, false);
                return;
            }

            Farmer? player = Game1.GetPlayer(playerId, onlyOnline: true);
            if (player == null)
                return;

            var rec = context.WorldState.GetOrCreatePlayer(playerId, player.Name);
            rec.MuseumDonations ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            MuseumDonationOutcome validation = MuseumDonationLogic.ValidateDonation(playerId, normalized, rec.MuseumDonations);
            if (!validation.Success)
            {
                SendDonateResult(playerId, normalized, false, "museum.error.already_donated", false, false);
                return;
            }

            if (playerId == Game1.player.UniqueMultiplayerID)
            {
                if (!ConsumeSingleItemFromLocalPlayer(normalized))
                {
                    SendDonateResult(playerId, normalized, false, "museum.error.missing_item", false, false);
                    return;
                }

                FinalizeHostDonation(playerId, normalized);
            }
            else
            {
                var key = (playerId, normalized);
                if (inFlightDonations.ContainsKey(key))
                    return;

                string nonce = Guid.NewGuid().ToString("N");
                inFlightDonations[key] = nonce;

                context.Helper.Multiplayer.SendMessage(
                    new MuseumConsumePayload { ReceiptId = nonce, ItemId = normalized },
                    MuseumMessages.ConsumeItem,
                    new[] { context.Manifest.UniqueID },
                    new[] { playerId });
            }
        }

        private static void HandleClientDonateAck(long playerId, MuseumDonateAckPayload ack)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            string normalized = MuseumDonationLogic.NormalizeQualifiedObjectId(ack.ItemId);
            var key = (playerId, normalized);
            if (!inFlightDonations.TryGetValue(key, out string? expectedNonce)
                || string.IsNullOrEmpty(expectedNonce)
                || !string.Equals(ack.ReceiptId, expectedNonce, StringComparison.Ordinal))
                return;

            inFlightDonations.Remove(key);

            if (!LibraryMuseum.IsItemSuitableForDonation(normalized, checkDonatedItems: false))
            {
                SendDonateResult(playerId, normalized, false, "museum.error.not_donatable", false, false);
                return;
            }

            if (!ack.Success)
            {
                SendDonateResult(playerId, normalized, false,
                    string.IsNullOrWhiteSpace(ack.MessageKey) ? "museum.error.missing_item" : ack.MessageKey,
                    false, false);
                return;
            }

            FinalizeHostDonation(playerId, normalized);
        }

        private static void HandleRecordPlaced(long playerId, string rawItemId)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            string normalized = MuseumDonationLogic.NormalizeQualifiedObjectId(rawItemId);
            if (!LibraryMuseum.IsItemSuitableForDonation(normalized, checkDonatedItems: false))
                return;

            // Solo acreditamos colocación manual si la pieza acaba de aparecer en el museo compartido
            // (evita que un cliente malicioso reclame piezas antiguas colocadas por otros).
            if (!GetGlobalMuseumItemIds().Contains(normalized) || knownGlobalMuseumItems.Contains(normalized))
                return;

            knownGlobalMuseumItems.Add(normalized);
            FinalizeHostDonation(playerId, normalized);
        }

        private static void FinalizeHostDonation(long playerId, string normalized)
        {
            if (context == null)
                return;

            Farmer? player = Game1.GetPlayer(playerId);
            var rec = context.WorldState.GetOrCreatePlayer(playerId, player?.Name ?? string.Empty);
            rec.MuseumDonations ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            MuseumDonationOutcome outcome = MuseumDonationLogic.RecordDonation(playerId, normalized, rec.MuseumDonations);
            if (!outcome.Success)
            {
                SendDonateResult(playerId, normalized, false, "museum.error.already_donated", false, false);
                return;
            }

            var catalog = GetDonatableCatalogIds();
            bool completedAll = catalog.Count > 0 && catalog.All(rec.MuseumDonations.Contains);
            if (playerId == Game1.player.UniqueMultiplayerID)
            {
                if (outcome.UnlockedRustyKey && context.Config.IndividualMuseumRustyKey)
                    ApplyLocalRustyKeyUnlock();
                if (completedAll)
                    Game1.player.achievements.Add(MuseumDonationLogic.CompleteCollectionAchievementId);
                Game1.playSound("newArtifact");
                ShowFeedback("museum.donated.success", isError: false);
                NotifyMenuRefresh();
            }
            else
            {
                SendSyncTo(playerId);
                SendDonateResult(playerId, normalized, true, "museum.donated.success", outcome.UnlockedRustyKey, completedAll);
            }
        }

        private static void ExecuteClientDonation(MuseumConsumePayload consume)
        {
            if (context == null || Game1.player == null)
                return;

            string normalized = MuseumDonationLogic.NormalizeQualifiedObjectId(consume.ItemId);
            string receiptKey = MuseumDonationLogic.BuildModDataReceiptKey(normalized);
            if (Game1.player.modData.ContainsKey(receiptKey))
            {
                SendAckToHost(consume.ReceiptId, normalized, true, "museum.donated.success");
                return;
            }

            if (!ConsumeSingleItemFromLocalPlayer(normalized))
            {
                SendAckToHost(consume.ReceiptId, normalized, false, "museum.error.missing_item");
                return;
            }

            Game1.player.modData[receiptKey] = "1";
            Game1.playSound("newArtifact");
            SendAckToHost(consume.ReceiptId, normalized, true, "museum.donated.success");
        }

        private static bool ConsumeSingleItemFromLocalPlayer(string qualifiedItemId)
        {
            Farmer player = Game1.player;
            if (player == null)
                return false;

            for (int i = 0; i < player.Items.Count; i++)
            {
                Item? slot = player.Items[i];
                if (slot == null || !string.Equals(slot.QualifiedItemId, qualifiedItemId, StringComparison.OrdinalIgnoreCase) || slot.Stack < 1)
                    continue;

                slot.Stack -= 1;
                if (slot.Stack <= 0)
                    player.Items[i] = null;
                return true;
            }
            return false;
        }

        private static void ApplyLocalRustyKeyUnlock()
        {
            if (Game1.player == null || Game1.player.mailReceived.Contains(HostEventMigrationLogic.HasRustyKeyMailId))
                return;

            Game1.player.mailReceived.Add(HostEventMigrationLogic.HasRustyKeyMailId);
            Game1.addHUDMessage(new HUDMessage(I18n.Get("museum.rusty_key.unlocked"), HUDMessage.newQuest_type));
        }

        private static void SendAckToHost(string receiptId, string itemId, bool success, string messageKey)
        {
            context?.Helper.Multiplayer.SendMessage(
                new MuseumDonateAckPayload { ReceiptId = receiptId, ItemId = itemId, Success = success, MessageKey = messageKey },
                MuseumMessages.DonateAck,
                new[] { context.Manifest.UniqueID },
                new[] { Game1.MasterPlayer.UniqueMultiplayerID });
        }

        private static void SendDonateResult(long playerId, string itemId, bool success, string messageKey, bool unlockedRustyKey, bool completedAll)
        {
            if (context == null)
                return;

            if (playerId == Game1.player.UniqueMultiplayerID)
            {
                ShowFeedback(messageKey, isError: !success);
                return;
            }

            context.Helper.Multiplayer.SendMessage(
                new MuseumDonateResultPayload
                {
                    Success = success,
                    ItemId = itemId,
                    MessageKey = messageKey,
                    UnlockedRustyKey = unlockedRustyKey,
                    CompletedAll = completedAll
                },
                MuseumMessages.DonateResult,
                new[] { context.Manifest.UniqueID },
                new[] { playerId });
        }

        private static void ShowFeedback(string messageKey, bool isError)
        {
            string msg = I18n.Get(messageKey);
            Game1.addHUDMessage(new HUDMessage(msg, isError ? HUDMessage.error_type : HUDMessage.newQuest_type));
            if (Game1.activeClickableMenu is GuntherCollectionMenu menu)
                menu.ShowBanner(msg, isError);
        }

        private static void NotifyMenuRefresh()
        {
            if (Game1.activeClickableMenu is GuntherCollectionMenu menu)
                menu.Refresh();
        }
    }
}
