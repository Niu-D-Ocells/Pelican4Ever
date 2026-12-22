using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.Quests;
using Pelican4Ever.Framework;
using Pelican4Ever.Models;
using Pelican4Ever.UI;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Locations;
using xTile;
using xTile.Dimensions;
using xTile.Layers;
using xTile.Tiles;
using Rect = Microsoft.Xna.Framework.Rectangle;

namespace Pelican4Ever.Modules
{
    /// <summary>
    /// Terminal Joja — Contratos de Desarrollo Joja (ADR-0021): contraparte complementaria de
    /// <see cref="JunimoEchoModule"/> para la ruta JojaMart. Coloca una máquina fija 1×2 en
    /// <c>Maps/JojaMart</c> y <c>Maps/CommunityCenter_Joja</c> con 6 contratos paralelos
    /// (5 proyectos de <c>JojaCDMenu</c> + Cine Joja), recompensas duplicadas (×2), contador por
    /// misión, exclusividad de ruta y transacciones remotas validadas con nonce.
    /// </summary>
    public sealed class JojaContractModule : IModule
    {
        private const string KioskLightSourceId = "Pelican4Ever_JojaContract_Kiosk";
        private static readonly TimeSpan ClaimNonceTtl = TimeSpan.FromSeconds(20);
        private static ModContext? context;
        private static Texture2D? cachedGlow;
        private static readonly HashSet<string> clientCompletedProjects = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<(long PlayerId, string StepId), (string Nonce, DateTimeOffset ExpiresUtc)> inFlightRemoteClaims = new();
        private static Map? cachedTileMap;
        private static string? cachedTileLocationName;
        private static (int X, int Y)? cachedPlacedKioskTile;

        public string Name => "JojaContract";

        public ModuleSide Side => ModuleSide.Both;

        public void Register(ModContext ctx)
        {
            context = ctx;

            ctx.Helper.Events.Content.AssetRequested += OnAssetRequested;
            ctx.Helper.Events.GameLoop.GameLaunched += (_, _) => RegisterChatCommands();
            ctx.Helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
            ctx.Helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
            {
                cachedGlow = null;
                clientCompletedProjects.Clear();
                inFlightRemoteClaims.Clear();
                InvalidateKioskTileCache();
            };
            ctx.Helper.Events.Player.Warped += (_, _) => EnsureKioskLight();
            ctx.Helper.Events.Multiplayer.PeerConnected += OnPeerConnected;
            ctx.Helper.Events.Multiplayer.PeerDisconnected += OnPeerDisconnected;
            ctx.Helper.Events.Multiplayer.ModMessageReceived += OnModMessageReceived;

            ctx.Patch(
                "GameLocation.performAction.JojaContract",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(GameLocation), nameof(GameLocation.performAction),
                    new[] { typeof(string[]), typeof(Farmer), typeof(Location) }),
                prefix: new HarmonyMethod(typeof(JojaContractModule), nameof(Prefix_Location_PerformAction)));

            ctx.Patch(
                "GameLocation.draw.JojaKioskGlow",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(GameLocation), nameof(GameLocation.draw),
                    new[] { typeof(SpriteBatch) }),
                postfix: new HarmonyMethod(typeof(JojaContractModule), nameof(Postfix_Location_Draw)));
        }

        private static void RegisterChatCommands()
        {
            try
            {
                if (!ChatCommands.Exists("joja") && !ChatCommands.Exists("contratos"))
                {
                    ChatCommands.Register(
                        "joja",
                        (command, chat) => OpenKioskMenu(),
                        name => I18n.Get("joja_contract.cmd.help"),
                        new[] { "contratos" },
                        mainOnly: false,
                        multiplayerOnly: false,
                        cheatsOnly: false);
                }
            }
            catch (Exception ex)
            {
                context?.Monitor.Log($"[JojaContract] Error registrando comando /joja: {ex.Message}", LogLevel.Warn);
            }
        }

        private static void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
        {
            RegisterChatCommands();
            cachedGlow = null;
            clientCompletedProjects.Clear();
            inFlightRemoteClaims.Clear();
            InvalidateKioskTileCache();

            if (context == null)
                return;

            if (Context.IsMainPlayer)
            {
                var record = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
                record.JojaContracts.EnsureInitialized();
            }
            else if (Game1.MasterPlayer != null)
            {
                context.Helper.Multiplayer.SendMessage(
                    new object(),
                    JojaContractMessages.RequestSync,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }

            try
            {
                if (Game1.getLocationFromName("JojaMart") is JojaMart jm)
                {
                    context.Helper.GameContent.InvalidateCache("Maps/JojaMart");
                    jm.reloadMap();
                }

                bool isJojaRoute = Game1.MasterPlayer?.mailReceived.Contains(JojaContractCatalog.JojaMemberMailId) == true;
                if (Game1.getLocationFromName("CommunityCenter") is CommunityCenter cc
                    && (isJojaRoute || (cc.mapPath.Value?.Contains("Joja", StringComparison.OrdinalIgnoreCase) ?? false)))
                {
                    context.Helper.GameContent.InvalidateCache("Maps/CommunityCenter_Joja");
                    cc.reloadMap();
                    cc.MakeMapModifications(force: true);
                }
            }
            catch (Exception ex)
            {
                context.Monitor.Log($"[JojaContract] No se pudo recargar el mapa de JojaMart/Almacén: {ex.Message}", LogLevel.Warn);
            }

            InvalidateKioskTileCache();
            EnsureKioskLight();
        }

        private static void OnPeerConnected(object? sender, PeerConnectedEventArgs e)
        {
            if (!Context.IsMainPlayer || context == null || !Context.IsWorldReady)
                return;

            SendSyncTo(e.Peer.PlayerID);
        }

        private static void OnPeerDisconnected(object? sender, PeerDisconnectedEventArgs e)
        {
            var stale = inFlightRemoteClaims.Keys.Where(k => k.PlayerId == e.Peer.PlayerID).ToList();
            foreach (var key in stale)
                inFlightRemoteClaims.Remove(key);
        }

        private static void OnAssetRequested(object? sender, AssetRequestedEventArgs e)
        {
            if (e.NameWithoutLocale.IsEquivalentTo(JojaContractCatalog.KioskAssetKey))
            {
                e.LoadFromModFile<Texture2D>("assets/joja_echo/joja_kiosk.png", AssetLoadPriority.Medium);
                return;
            }

            if (e.NameWithoutLocale.IsEquivalentTo(JojaContractCatalog.GlowAssetKey))
            {
                e.LoadFromModFile<Texture2D>("assets/joja_echo/joja_kiosk_glow.png", AssetLoadPriority.Medium);
                return;
            }

            if (e.NameWithoutLocale.IsEquivalentTo("Maps/JojaMart"))
            {
                e.Edit(asset => ApplyKioskToMap(asset.AsMap().Data, "JojaMart"), AssetEditPriority.Late);
            }
            else if (e.NameWithoutLocale.IsEquivalentTo("Maps/CommunityCenter_Joja"))
            {
                e.Edit(asset => ApplyKioskToMap(asset.AsMap().Data, "CommunityCenter"), AssetEditPriority.Late);
            }
        }

        private static void ApplyKioskToMap(Map map, string locationName)
        {
            Layer? back = map.GetLayer("Back");
            Layer? buildings = map.GetLayer("Buildings");
            Layer? front = map.GetLayer("Front");
            if (back == null || buildings == null || front == null)
                return;

            TileSheet? sheet = map.GetTileSheet(JojaContractCatalog.KioskTileSheetId);
            if (sheet == null)
            {
                sheet = new TileSheet(
                    JojaContractCatalog.KioskTileSheetId,
                    map,
                    JojaContractCatalog.KioskAssetKey,
                    new Size(1, 2),
                    new Size(16, 16));
                map.AddTileSheet(sheet);
            }

            var candidates = JojaContractCatalog.GetCandidateTilesForLocation(locationName);
            (int X, int Y)? chosen = null;
            foreach (var candidate in candidates)
            {
                if (IsCandidateFree(back, buildings, front, candidate.X, candidate.Y))
                {
                    chosen = candidate;
                    break;
                }
            }

            if (!chosen.HasValue)
            {
                context?.Monitor.Log($"[JojaContract] No se encontró casilla libre para la Terminal Joja en {locationName}.", LogLevel.Warn);
                return;
            }

            var (bx, by) = chosen.Value;

            // Tile superior (y - 1) en Front; tile base (y) en Buildings SIN clave "Passable"
            // para colisión sólida y orden Y 100% nativos de Stardew Valley 1.6.
            var topTile = new StaticTile(front, sheet, BlendMode.Alpha, 0);
            topTile.Properties.Remove("Passable");
            front.Tiles[bx, by - 1] = topTile;
            front.Tiles[bx, by] = null;

            var baseTile = new StaticTile(buildings, sheet, BlendMode.Alpha, 1);
            baseTile.Properties.Remove("Passable");
            baseTile.Properties["Action"] = JojaContractCatalog.ActionId;
            buildings.Tiles[bx, by] = baseTile;
        }

        private static void InvalidateKioskTileCache()
        {
            cachedTileMap = null;
            cachedTileLocationName = null;
            cachedPlacedKioskTile = null;
        }

        private static (int X, int Y)? FindPlacedKioskTile(GameLocation? location)
        {
            if (location?.Map == null)
                return null;

            if (ReferenceEquals(cachedTileMap, location.Map)
                && string.Equals(cachedTileLocationName, location.Name, StringComparison.OrdinalIgnoreCase))
            {
                return cachedPlacedKioskTile;
            }

            Layer? buildings = location.Map.GetLayer("Buildings");
            (int X, int Y)? found = null;
            if (buildings != null)
            {
                foreach (var (cx, cy) in JojaContractCatalog.GetCandidateTilesForLocation(location.Name))
                {
                    if (cx < 0 || cx >= buildings.LayerWidth || cy < 1 || cy >= buildings.LayerHeight)
                        continue;

                    Tile? tile = buildings.Tiles[cx, cy];
                    if (tile != null
                        && tile.Properties.TryGetValue("Action", out var actionVal)
                        && JojaContractCatalog.IsJojaContractAction(actionVal.ToString()))
                    {
                        found = (cx, cy);
                        break;
                    }
                }
            }

            cachedTileMap = location.Map;
            cachedTileLocationName = location.Name;
            cachedPlacedKioskTile = found;
            return found;
        }

        private static bool IsCandidateFree(Layer back, Layer buildings, Layer front, int x, int y)
        {
            if (x < 0 || x >= back.LayerWidth || y < 1 || y >= back.LayerHeight)
                return false;

            Tile? backTile = back.Tiles[x, y];
            if (backTile == null
                || backTile.TileIndexProperties.ContainsKey("Passable")
                || backTile.Properties.ContainsKey("Passable")
                || backTile.TileIndexProperties.ContainsKey("Water")
                || backTile.Properties.ContainsKey("Water")
                || backTile.Properties.ContainsKey("TouchAction")
                || backTile.TileIndexProperties.ContainsKey("TouchAction")
                || backTile.Properties.ContainsKey("Warp")
                || backTile.Properties.ContainsKey("NPCWarp"))
                return false;

            return buildings.Tiles[x, y] == null
                && buildings.Tiles[x, y - 1] == null
                && front.Tiles[x, y] == null
                && front.Tiles[x, y - 1] == null;
        }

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

            if (!JojaContractCatalog.IsJojaContractAction(action[0]))
                return true;

            OpenKioskMenu();
            __result = true;
            return false;
        }

        public static void Postfix_Location_Draw(GameLocation __instance, SpriteBatch b)
        {
            try
            {
                if (!Context.IsWorldReady
                    || context == null
                    || (__instance is not JojaMart && __instance is not CommunityCenter)
                    || !ReferenceEquals(__instance, Game1.currentLocation))
                    return;

                var kioskTile = FindPlacedKioskTile(__instance);
                if (!kioskTile.HasValue || GetGlowTexture() is not Texture2D glow)
                    return;

                var (bx, by) = kioskTile.Value;
                float pulse = 0.55f + 0.45f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 480.0);
                Vector2 localPos = Game1.GlobalToLocal(Game1.viewport, new Vector2(bx * 64f, (by - 1) * 64f));
                float depth = ((by + 1) * 64f) / 10000f + 1E-05f;

                b.Draw(glow, localPos, new Rect(0, 0, 16, 32), Color.White * pulse, 0f, Vector2.Zero, 4f, SpriteEffects.None, depth);
            }
            catch
            {
                // Overlay puramente cosmético.
            }
        }

        private static void EnsureKioskLight()
        {
            if (!Context.IsWorldReady || Game1.currentLocation == null)
                return;

            Game1.currentLightSources.Remove(KioskLightSourceId);
            if (Game1.currentLocation is not JojaMart && Game1.currentLocation is not CommunityCenter)
                return;

            var kioskTile = FindPlacedKioskTile(Game1.currentLocation);
            if (!kioskTile.HasValue)
                return;

            var (bx, by) = kioskTile.Value;
            Game1.currentLightSources[KioskLightSourceId] = new LightSource(
                KioskLightSourceId,
                LightSource.lantern,
                new Vector2(bx * 64f + 32f, (by - 1) * 64f + 44f),
                1.35f,
                LightSource.LightContext.None,
                0L,
                Game1.currentLocation.NameOrUniqueName);
        }

        private static Texture2D? GetGlowTexture()
        {
            if (cachedGlow != null && !cachedGlow.IsDisposed)
                return cachedGlow;
            try
            {
                cachedGlow = context?.Helper.GameContent.Load<Texture2D>(JojaContractCatalog.GlowAssetKey);
                return cachedGlow;
            }
            catch
            {
                return null;
            }
        }

        public static void OpenKioskMenu()
        {
            if (context == null || !Context.IsWorldReady || Game1.eventUp || Game1.isFestival() || Game1.isWarping || Game1.fadeToBlack)
                return;

            if (Game1.activeClickableMenu != null && Game1.activeClickableMenu is not StardewValley.Menus.ChatBox)
                return;

            if (!Context.IsMainPlayer && Game1.MasterPlayer != null)
            {
                context.Helper.Multiplayer.SendMessage(
                    new object(),
                    JojaContractMessages.RequestSync,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }

            Game1.playSound("smallSelect");
            Game1.activeClickableMenu = new JojaContractMenu(context);
        }

        internal static bool IsProjectGloballyComplete(JojaContractStep step)
        {
            if (Context.IsMainPlayer)
                return CheckHostProjectComplete(step);

            return clientCompletedProjects.Contains(step.StepId);
        }

        internal static JojaContractRecord GetLocalPlayerRecord()
        {
            if (context == null || Game1.player == null)
                return new JojaContractRecord();

            var rec = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
            rec.JojaContracts.EnsureInitialized();
            return rec.JojaContracts;
        }

        internal static int CountOwnedItem(Farmer farmer, string qualifiedItemId)
        {
            int total = 0;
            foreach (Item? item in farmer.Items)
            {
                if (item != null && string.Equals(item.QualifiedItemId, qualifiedItemId, StringComparison.Ordinal))
                    total += item.Stack;
            }
            return total;
        }

        internal static bool LocalPlayerMeetsRequirements(JojaContractStep step)
        {
            if (Game1.player == null)
                return false;

            foreach (JojaContractRequirement req in step.Requirements)
            {
                if (req.IsGold)
                {
                    if (Game1.player.Money < req.Amount)
                        return false;
                }
                else if (CountOwnedItem(Game1.player, req.ItemId) < req.Amount)
                {
                    return false;
                }
            }
            return true;
        }

        internal static void RequestClaimStep(string stepId)
        {
            if (context == null || Game1.player == null)
                return;

            if (Context.IsMainPlayer)
            {
                HandleClaimRequest(Game1.player.UniqueMultiplayerID, new JojaContractClaimPayload { StepId = stepId, IsGrandReward = false });
            }
            else
            {
                JojaContractStep? step = JojaContractCatalog.FindStep(stepId);
                if (step == null || !LocalPlayerMeetsRequirements(step))
                {
                    ShowFeedback("joja_contract.error.missing_offering", isError: true);
                    return;
                }

                context.Helper.Multiplayer.SendMessage(
                    new JojaContractClaimPayload { StepId = stepId, IsGrandReward = false },
                    JojaContractMessages.ClaimRequest,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }
        }

        internal static void RequestClaimGrandReward()
        {
            if (context == null || Game1.player == null)
                return;

            if (Context.IsMainPlayer)
            {
                HandleClaimRequest(Game1.player.UniqueMultiplayerID, new JojaContractClaimPayload { StepId = JojaContractCatalog.GrandRewardStepId, IsGrandReward = true });
            }
            else
            {
                context.Helper.Multiplayer.SendMessage(
                    new JojaContractClaimPayload { StepId = JojaContractCatalog.GrandRewardStepId, IsGrandReward = true },
                    JojaContractMessages.ClaimRequest,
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
                if (e.Type == JojaContractMessages.RequestSync)
                {
                    SendSyncTo(e.FromPlayerID);
                }
                else if (e.Type == JojaContractMessages.ClaimRequest && e.ReadAs<JojaContractClaimPayload>() is { } payload)
                {
                    HandleClaimRequest(e.FromPlayerID, payload);
                }
                else if (e.Type == JojaContractMessages.ClaimAck && e.ReadAs<JojaContractAckPayload>() is { } ack)
                {
                    HandleClientClaimAck(e.FromPlayerID, ack);
                }
                return;
            }

            if (Game1.MasterPlayer == null || e.FromPlayerID != Game1.MasterPlayer.UniqueMultiplayerID || !Context.IsWorldReady)
                return;

            if (e.Type == JojaContractMessages.SyncState && e.ReadAs<JojaContractSyncPayload>() is { } sync && sync.Record != null)
            {
                var localRec = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
                sync.Record.EnsureInitialized();
                localRec.JojaContracts = sync.Record;
                clientCompletedProjects.Clear();
                if (sync.CompletedProjects != null)
                {
                    foreach (string proj in sync.CompletedProjects)
                        clientCompletedProjects.Add(proj);
                }
                NotifyMenuRefresh();
            }
            else if (e.Type == JojaContractMessages.ConsumeOffering && e.ReadAs<PendingJojaContractDelivery>() is { } delivery)
            {
                ExecuteClientStepTransaction(delivery);
            }
            else if (e.Type == JojaContractMessages.DeliverReward && e.ReadAs<PendingJojaContractDelivery>() is { } rewardDelivery)
            {
                DeliverRewardsToLocalPlayer(rewardDelivery);
            }
            else if (e.Type == JojaContractMessages.ClaimResult && e.ReadAs<JojaContractResultPayload>() is { } result)
            {
                ShowFeedback(result.MessageKey, isError: !result.Success);
                NotifyMenuRefresh();
            }
        }

        private static bool CheckHostProjectComplete(JojaContractStep step)
        {
            if (Game1.MasterPlayer == null)
                return false;

            return JojaContractCatalog.IsProjectUnlockedByMails(step, Game1.MasterPlayer.mailReceived);
        }

        private static List<string> CollectCompletedProjectIds() =>
            JojaContractCatalog.Steps.Where(CheckHostProjectComplete).Select(s => s.StepId).ToList();

        private static void SendSyncTo(long playerId)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            Farmer? f = Game1.GetPlayer(playerId);
            var rec = context.WorldState.GetOrCreatePlayer(playerId, f?.Name ?? string.Empty);
            rec.JojaContracts.EnsureInitialized();

            context.Helper.Multiplayer.SendMessage(
                new JojaContractSyncPayload
                {
                    Record = rec.JojaContracts,
                    CompletedProjects = CollectCompletedProjectIds()
                },
                JojaContractMessages.SyncState,
                new[] { context.Manifest.UniqueID },
                new[] { playerId });

            // Reenviar recompensa final idempotente en reconexión/sync por si se perdió el paquete anterior.
            if (rec.JojaContracts.GrandRewardClaimed && playerId != Game1.player.UniqueMultiplayerID)
            {
                var grandDelivery = new PendingJojaContractDelivery
                {
                    ReceiptId = JojaContractCatalog.BuildReceiptId(playerId, JojaContractCatalog.GrandRewardStepId),
                    PlayerId = playerId,
                    StepId = JojaContractCatalog.GrandRewardStepId,
                    Items = JojaContractCatalog.GrandRewardItems.ToList(),
                    Gold = JojaContractCatalog.GrandRewardGold,
                    IsGrandReward = true
                };
                context.Helper.Multiplayer.SendMessage(
                    grandDelivery,
                    JojaContractMessages.DeliverReward,
                    new[] { context.Manifest.UniqueID },
                    new[] { playerId });
            }
        }

        private static void HandleClaimRequest(long playerId, JojaContractClaimPayload payload)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            Farmer? player = Game1.GetPlayer(playerId, onlyOnline: true);
            if (player == null)
                return;

            var playerRecord = context.WorldState.GetOrCreatePlayer(playerId, player.Name);
            playerRecord.JojaContracts.EnsureInitialized();
            bool isLocalHost = playerId == Game1.player.UniqueMultiplayerID;

            if (payload.IsGrandReward)
            {
                JojaContractClaimOutcome outcome = JojaContractCatalog.RecordGrandRewardClaim(playerId, playerRecord.JojaContracts);
                if (!outcome.Success)
                {
                    SendClaimResult(playerId, payload.StepId, success: false, "joja_contract.error.grand_locked");
                    return;
                }

                var delivery = new PendingJojaContractDelivery
                {
                    ReceiptId = outcome.ReceiptId,
                    PlayerId = playerId,
                    StepId = JojaContractCatalog.GrandRewardStepId,
                    Items = JojaContractCatalog.GrandRewardItems.ToList(),
                    Gold = JojaContractCatalog.GrandRewardGold,
                    IsGrandReward = true
                };

                if (isLocalHost)
                {
                    DeliverRewardsToLocalPlayer(delivery);
                    NotifyMenuRefresh();
                }
                else
                {
                    SendSyncTo(playerId);
                }

                SendClaimResult(playerId, payload.StepId, success: true, "joja_contract.grand.claimed");
                return;
            }

            JojaContractStep? step = JojaContractCatalog.FindStep(payload.StepId);
            if (step == null)
            {
                SendClaimResult(playerId, payload.StepId, success: false, "joja_contract.error.unknown_step");
                return;
            }

            JojaContractClaimOutcome validation = JojaContractCatalog.ValidateStepClaim(
                step.StepId,
                playerId,
                playerRecord.JojaContracts,
                CheckHostProjectComplete(step));
            if (!validation.Success)
            {
                string key = validation.Failure == JojaContractClaimFailure.AlreadyCompleted
                    ? "joja_contract.error.already_completed"
                    : "joja_contract.error.project_locked";
                SendClaimResult(playerId, step.StepId, success: false, key);
                return;
            }

            if (isLocalHost)
            {
                if (!LocalPlayerMeetsRequirements(step))
                {
                    SendClaimResult(playerId, step.StepId, success: false, "joja_contract.error.missing_offering");
                    return;
                }

                ConsumeRequirementsFromLocalPlayer(step);
                JojaContractClaimOutcome commit = JojaContractCatalog.RecordStepCompletion(step.StepId, playerId, playerRecord.JojaContracts, CheckHostProjectComplete(step));
                if (!commit.Success)
                {
                    SendClaimResult(playerId, step.StepId, success: false, "joja_contract.error.already_completed");
                    return;
                }

                var delivery = new PendingJojaContractDelivery
                {
                    ReceiptId = commit.ReceiptId,
                    PlayerId = playerId,
                    StepId = step.StepId,
                    Items = step.Rewards.ToList(),
                    Gold = step.RewardGold
                };
                DeliverRewardsToLocalPlayer(delivery);
                SendClaimResult(playerId, step.StepId, success: true, "joja_contract.step.completed");
                NotifyMenuRefresh();
            }
            else
            {
                var claimKey = (playerId, step.StepId);
                DateTimeOffset now = DateTimeOffset.UtcNow;
                if (inFlightRemoteClaims.TryGetValue(claimKey, out var active) && active.ExpiresUtc > now)
                    return;

                string nonce = Guid.NewGuid().ToString("N");
                inFlightRemoteClaims[claimKey] = (nonce, now + ClaimNonceTtl);

                var delivery = new PendingJojaContractDelivery
                {
                    ReceiptId = nonce,
                    PlayerId = playerId,
                    StepId = step.StepId,
                    Items = step.Rewards.ToList(),
                    Gold = step.RewardGold
                };
                context.Helper.Multiplayer.SendMessage(delivery, JojaContractMessages.ConsumeOffering,
                    new[] { context.Manifest.UniqueID }, new[] { playerId });
            }
        }

        private static void HandleClientClaimAck(long playerId, JojaContractAckPayload ack)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            JojaContractStep? step = JojaContractCatalog.FindStep(ack.StepId);
            if (step == null)
                return;

            var claimKey = (playerId, step.StepId);
            if (!inFlightRemoteClaims.TryGetValue(claimKey, out var expected))
                return;

            if (expected.ExpiresUtc <= DateTimeOffset.UtcNow)
            {
                inFlightRemoteClaims.Remove(claimKey);
                return;
            }

            if (string.IsNullOrEmpty(expected.Nonce)
                || !string.Equals(ack.ReceiptId, expected.Nonce, StringComparison.Ordinal))
                return;

            inFlightRemoteClaims.Remove(claimKey);

            if (!ack.Success)
            {
                SendClaimResult(playerId, step.StepId, success: false,
                    string.IsNullOrWhiteSpace(ack.MessageKey) ? "joja_contract.error.missing_offering" : ack.MessageKey);
                return;
            }

            Farmer? player = Game1.GetPlayer(playerId);
            var rec = context.WorldState.GetOrCreatePlayer(playerId, player?.Name ?? string.Empty);
            rec.JojaContracts.EnsureInitialized();

            JojaContractClaimOutcome commit = JojaContractCatalog.RecordStepCompletion(step.StepId, playerId, rec.JojaContracts, CheckHostProjectComplete(step));
            SendSyncTo(playerId);
            if (!commit.Success)
            {
                SendClaimResult(playerId, step.StepId, success: false, "joja_contract.error.already_completed");
                return;
            }

            SendClaimResult(playerId, step.StepId, success: true, "joja_contract.step.completed");
        }

        private static void ExecuteClientStepTransaction(PendingJojaContractDelivery delivery)
        {
            if (context == null || Game1.player == null || delivery.PlayerId != Game1.player.UniqueMultiplayerID)
                return;

            string logicalReceiptId = JojaContractCatalog.BuildReceiptId(Game1.player.UniqueMultiplayerID, delivery.StepId);
            string key = JojaContractCatalog.BuildModDataReceiptKey(logicalReceiptId);
            if (Game1.player.modData.ContainsKey(key))
            {
                SendAckToHost(delivery.ReceiptId, delivery.StepId, success: true, "joja_contract.step.completed");
                return;
            }

            JojaContractStep? step = JojaContractCatalog.FindStep(delivery.StepId);
            if (step == null || !LocalPlayerMeetsRequirements(step))
            {
                SendAckToHost(delivery.ReceiptId, delivery.StepId, success: false, "joja_contract.error.missing_offering");
                return;
            }

            ConsumeRequirementsFromLocalPlayer(step);
            // Derivar recompensas desde el catálogo autoritativo local (defensa en profundidad frente a paquetes alterados).
            DeliverRewardsToLocalPlayer(new PendingJojaContractDelivery
            {
                ReceiptId = logicalReceiptId,
                PlayerId = delivery.PlayerId,
                StepId = step.StepId,
                Items = step.Rewards.ToList(),
                Gold = step.RewardGold,
                IsGrandReward = false
            });
            SendAckToHost(delivery.ReceiptId, delivery.StepId, success: true, "joja_contract.step.completed");
            NotifyMenuRefresh();
        }

        private static void SendAckToHost(string receiptId, string stepId, bool success, string messageKey)
        {
            if (context == null)
                return;

            context.Helper.Multiplayer.SendMessage(
                new JojaContractAckPayload
                {
                    ReceiptId = receiptId,
                    StepId = stepId,
                    Success = success,
                    MessageKey = messageKey
                },
                JojaContractMessages.ClaimAck,
                new[] { context.Manifest.UniqueID },
                new[] { Game1.MasterPlayer.UniqueMultiplayerID });
        }

        private static void ConsumeRequirementsFromLocalPlayer(JojaContractStep step)
        {
            Farmer player = Game1.player;
            foreach (JojaContractRequirement req in step.Requirements)
            {
                if (req.IsGold)
                {
                    DailyRolloverModule.SetFarmerMoney(player, Math.Max(0, player.Money - req.Amount));
                    continue;
                }

                int remaining = req.Amount;
                for (int i = 0; i < player.Items.Count && remaining > 0; i++)
                {
                    Item? slotItem = player.Items[i];
                    if (slotItem == null || !string.Equals(slotItem.QualifiedItemId, req.ItemId, StringComparison.Ordinal))
                        continue;

                    int take = Math.Min(remaining, slotItem.Stack);
                    slotItem.Stack -= take;
                    remaining -= take;
                    if (slotItem.Stack <= 0)
                        player.Items[i] = null;
                }
            }
        }

        private static void DeliverRewardsToLocalPlayer(PendingJojaContractDelivery delivery)
        {
            Farmer player = Game1.player;
            if (player == null || delivery.PlayerId != player.UniqueMultiplayerID)
                return;

            string receiptKey = JojaContractCatalog.BuildModDataReceiptKey(delivery.ReceiptId);
            if (player.modData.ContainsKey(receiptKey))
                return;

            // Resolver recompensas desde el catálogo local cuando el paso es conocido.
            IReadOnlyList<JojaContractReward> rewardItems;
            int rewardGold;
            if (delivery.IsGrandReward || string.Equals(delivery.StepId, JojaContractCatalog.GrandRewardStepId, StringComparison.OrdinalIgnoreCase))
            {
                rewardItems = JojaContractCatalog.GrandRewardItems;
                rewardGold = JojaContractCatalog.GrandRewardGold;
            }
            else if (JojaContractCatalog.FindStep(delivery.StepId) is { } localStep)
            {
                rewardItems = localStep.Rewards;
                rewardGold = localStep.RewardGold;
            }
            else
            {
                return;
            }

            // Construir los ítems y asegurar ubicación de caída antes de quemar el recibo en modData.
            var createdItems = new List<Item>(rewardItems.Count);
            foreach (JojaContractReward reward in rewardItems)
                createdItems.Add(ItemRegistry.Create(reward.ItemId, reward.Amount));

            GameLocation? dropLocation = player.currentLocation ?? Game1.getFarm();
            if (dropLocation == null)
                return;

            player.modData[receiptKey] = "1";

            if (rewardGold > 0)
                DailyRolloverModule.SetFarmerMoney(player, player.Money + rewardGold);

            foreach (Item item in createdItems)
            {
                Item? leftover = player.addItemToInventory(item);
                if (leftover != null)
                    Game1.createItemDebris(leftover, player.getStandingPosition(), player.FacingDirection, dropLocation);
            }

            Game1.playSound(delivery.IsGrandReward ? "reward" : "purchase");
        }

        private static void SendClaimResult(long playerId, string stepId, bool success, string messageKey)
        {
            if (context == null)
                return;

            if (playerId == Game1.player.UniqueMultiplayerID)
            {
                ShowFeedback(messageKey, isError: !success);
                return;
            }

            context.Helper.Multiplayer.SendMessage(
                new JojaContractResultPayload { Success = success, StepId = stepId, MessageKey = messageKey },
                JojaContractMessages.ClaimResult,
                new[] { context.Manifest.UniqueID },
                new[] { playerId });
        }

        private static void ShowFeedback(string messageKey, bool isError)
        {
            string msg = I18n.Get(messageKey);
            Game1.addHUDMessage(new HUDMessage(msg, isError ? HUDMessage.error_type : HUDMessage.newQuest_type));
            if (Game1.activeClickableMenu is JojaContractMenu menu)
                menu.ShowBanner(msg, isError);
        }

        private static void NotifyMenuRefresh()
        {
            if (Game1.activeClickableMenu is JojaContractMenu menu)
                menu.Refresh();
        }
    }
}
