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
    /// Relicario de los Junimos (Issues #18, #19 y #20): máquina/altar 1×2 dentro del Centro Comunitario
    /// que permite a cualquier jugador completar de forma optativa una cadena paralela de 6 pasos + hito 6/6,
    /// con recompensas duplicadas (×2), contador por misión y persistencia en <see cref="Core.World.ServerWorldState"/>.
    /// Nunca modifica el estado global de salas ni repite la cinemática de restauración del Centro Comunitario.
    /// </summary>
    public sealed class JunimoEchoModule : IModule
    {
        private const string ShrineLightSourceId = "Pelican4Ever_JunimoEcho_Shrine";
        private static readonly TimeSpan ClaimNonceTtl = TimeSpan.FromSeconds(20);
        private static ModContext? context;
        private static Texture2D? cachedGlow;
        private static readonly HashSet<string> clientCompletedRooms = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<(long PlayerId, string StepId), (string Nonce, DateTimeOffset ExpiresUtc)> inFlightRemoteClaims = new();

        public string Name => "JunimoEcho";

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
                clientCompletedRooms.Clear();
                inFlightRemoteClaims.Clear();
            };
            ctx.Helper.Events.Player.Warped += (_, _) => EnsureShrineLight();
            ctx.Helper.Events.Multiplayer.PeerConnected += OnPeerConnected;
            ctx.Helper.Events.Multiplayer.PeerDisconnected += OnPeerDisconnected;
            ctx.Helper.Events.Multiplayer.ModMessageReceived += OnModMessageReceived;

            ctx.Patch(
                "GameLocation.performAction.JunimoEcho",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(GameLocation), nameof(GameLocation.performAction),
                    new[] { typeof(string[]), typeof(Farmer), typeof(Location) }),
                prefix: new HarmonyMethod(typeof(JunimoEchoModule), nameof(Prefix_Location_PerformAction)));

            ctx.Patch(
                "GameLocation.draw.JunimoEchoGlow",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(GameLocation), nameof(GameLocation.draw),
                    new[] { typeof(SpriteBatch) }),
                postfix: new HarmonyMethod(typeof(JunimoEchoModule), nameof(Postfix_Location_Draw)));
        }

        private static void RegisterChatCommands()
        {
            try
            {
                if (!ChatCommands.Exists("ecos"))
                {
                    ChatCommands.Register(
                        "ecos",
                        (command, chat) => OpenShrineMenu(),
                        name => "Abre el Relicario de los Junimos (/ecos o /junimo)",
                        new[] { "junimo" },
                        mainOnly: false,
                        multiplayerOnly: false,
                        cheatsOnly: false);
                }
            }
            catch (Exception ex)
            {
                context?.Monitor.Log($"[JunimoEcho] Error registrando comando /ecos: {ex.Message}", LogLevel.Warn);
            }
        }

        private static void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
        {
            RegisterChatCommands();
            cachedGlow = null;
            clientCompletedRooms.Clear();
            inFlightRemoteClaims.Clear();

            if (context == null)
                return;

            if (Context.IsMainPlayer)
            {
                var record = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
                record.JunimoEcho.EnsureInitialized();
            }
            else
            {
                context.Helper.Multiplayer.SendMessage(
                    new object(),
                    JunimoEchoMessages.RequestSync,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }

            try
            {
                bool isJojaRoute = Game1.MasterPlayer?.mailReceived.Contains("JojaMember") == true;
                if (!isJojaRoute && Game1.getLocationFromName("CommunityCenter") is CommunityCenter cc
                    && !(cc.mapPath.Value?.Contains("Joja", StringComparison.OrdinalIgnoreCase) ?? false))
                {
                    context.Helper.GameContent.InvalidateCache("Maps/CommunityCenter_Refurbished");
                    context.Helper.GameContent.InvalidateCache("Maps/CommunityCenter_Ruins");
                    cc.reloadMap();
                    cc.MakeMapModifications(force: true);
                }
            }
            catch (Exception ex)
            {
                context.Monitor.Log($"[JunimoEcho] No se pudo recargar el mapa del Centro Comunitario: {ex.Message}", LogLevel.Warn);
            }

            EnsureShrineLight();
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
            if (e.NameWithoutLocale.IsEquivalentTo(JunimoEchoCatalog.ShrineAssetKey))
            {
                e.LoadFromModFile<Texture2D>("assets/junimo_echo/junimo_echo_shrine.png", AssetLoadPriority.Medium);
                return;
            }

            if (e.NameWithoutLocale.IsEquivalentTo(JunimoEchoCatalog.GlowAssetKey))
            {
                e.LoadFromModFile<Texture2D>("assets/junimo_echo/junimo_echo_glow.png", AssetLoadPriority.Medium);
                return;
            }

            if (e.NameWithoutLocale.IsEquivalentTo("Maps/CommunityCenter_Refurbished")
                || e.NameWithoutLocale.IsEquivalentTo("Maps/CommunityCenter_Ruins"))
            {
                e.Edit(asset => ApplyShrineToMap(asset.AsMap().Data), AssetEditPriority.Late);
            }
        }

        private static void ApplyShrineToMap(Map map)
        {
            Layer? back = map.GetLayer("Back");
            Layer? buildings = map.GetLayer("Buildings");
            Layer? front = map.GetLayer("Front");
            if (back == null || buildings == null || front == null)
                return;

            TileSheet? sheet = map.GetTileSheet(JunimoEchoCatalog.ShrineTileSheetId);
            if (sheet == null)
            {
                sheet = new TileSheet(
                    JunimoEchoCatalog.ShrineTileSheetId,
                    map,
                    JunimoEchoCatalog.ShrineAssetKey,
                    new Size(1, 2),
                    new Size(16, 16));
                map.AddTileSheet(sheet);
            }

            (int X, int Y)? chosen = null;
            foreach (var candidate in JunimoEchoCatalog.ShrineCandidateTiles)
            {
                if (IsCandidateFree(back, buildings, front, candidate.X, candidate.Y))
                {
                    chosen = candidate;
                    break;
                }
            }

            if (!chosen.HasValue)
            {
                context?.Monitor.Log("[JunimoEcho] No se encontró casilla libre para el Relicario de los Junimos en CommunityCenter.", LogLevel.Warn);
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
            baseTile.Properties["Action"] = JunimoEchoCatalog.ActionId;
            buildings.Tiles[bx, by] = baseTile;
        }

        private static (int X, int Y)? FindPlacedShrineTile(GameLocation? location)
        {
            Layer? buildings = location?.Map?.GetLayer("Buildings");
            if (buildings == null)
                return null;

            foreach (var (cx, cy) in JunimoEchoCatalog.ShrineCandidateTiles)
            {
                if (cx < 0 || cx >= buildings.LayerWidth || cy < 1 || cy >= buildings.LayerHeight)
                    continue;

                Tile? tile = buildings.Tiles[cx, cy];
                if (tile != null
                    && tile.Properties.TryGetValue("Action", out var actionVal)
                    && JunimoEchoCatalog.IsJunimoEchoAction(actionVal.ToString()))
                {
                    return (cx, cy);
                }
            }

            return null;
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
                || backTile.Properties.ContainsKey("Water"))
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

            if (!JunimoEchoCatalog.IsJunimoEchoAction(action[0]))
                return true;

            OpenShrineMenu();
            __result = true;
            return false;
        }

        public static void Postfix_Location_Draw(GameLocation __instance, SpriteBatch b)
        {
            try
            {
                if (!Context.IsWorldReady || context == null || __instance is not CommunityCenter || !ReferenceEquals(__instance, Game1.currentLocation))
                    return;

                var shrineTile = FindPlacedShrineTile(__instance);
                if (!shrineTile.HasValue || GetGlowTexture() is not Texture2D glow)
                    return;

                var (bx, by) = shrineTile.Value;
                float pulse = 0.55f + 0.45f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 420.0);
                Vector2 localPos = Game1.GlobalToLocal(Game1.viewport, new Vector2(bx * 64f, (by - 1) * 64f));
                float depth = ((by + 1) * 64f) / 10000f + 1E-05f;

                b.Draw(glow, localPos, new Rect(0, 0, 16, 32), Color.White * pulse, 0f, Vector2.Zero, 4f, SpriteEffects.None, depth);
            }
            catch
            {
                // Overlay puramente cosmético.
            }
        }

        private static void EnsureShrineLight()
        {
            if (!Context.IsWorldReady || Game1.currentLocation == null)
                return;

            Game1.currentLightSources.Remove(ShrineLightSourceId);
            if (Game1.currentLocation is not CommunityCenter)
                return;

            var shrineTile = FindPlacedShrineTile(Game1.currentLocation);
            if (!shrineTile.HasValue)
                return;

            var (bx, by) = shrineTile.Value;
            Game1.currentLightSources[ShrineLightSourceId] = new LightSource(
                ShrineLightSourceId,
                LightSource.lantern,
                new Vector2(bx * 64f + 32f, (by - 1) * 64f + 48f),
                1.6f,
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
                cachedGlow = context?.Helper.GameContent.Load<Texture2D>(JunimoEchoCatalog.GlowAssetKey);
                return cachedGlow;
            }
            catch
            {
                return null;
            }
        }

        public static void OpenShrineMenu()
        {
            if (context == null || !Context.IsWorldReady || Game1.eventUp || Game1.isFestival() || Game1.isWarping || Game1.fadeToBlack)
                return;

            if (Game1.activeClickableMenu != null && Game1.activeClickableMenu is not StardewValley.Menus.ChatBox)
                return;

            if (!Context.IsMainPlayer)
            {
                context.Helper.Multiplayer.SendMessage(
                    new object(),
                    JunimoEchoMessages.RequestSync,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            }

            Game1.playSound("junimoMeep1");
            Game1.activeClickableMenu = new JunimoEchoMenu(context);
        }

        internal static bool IsRoomGloballyComplete(JunimoEchoStep step)
        {
            if (Context.IsMainPlayer)
                return CheckHostRoomComplete(step);

            return clientCompletedRooms.Contains(step.StepId);
        }

        internal static JunimoEchoRecord GetLocalPlayerRecord()
        {
            if (context == null || Game1.player == null)
                return new JunimoEchoRecord();

            var rec = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
            rec.JunimoEcho.EnsureInitialized();
            return rec.JunimoEcho;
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

        internal static bool LocalPlayerMeetsRequirements(JunimoEchoStep step)
        {
            if (Game1.player == null)
                return false;

            foreach (JunimoEchoRequirement req in step.Requirements)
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
                HandleClaimRequest(Game1.player.UniqueMultiplayerID, new JunimoEchoClaimPayload { StepId = stepId, IsGrandReward = false });
            }
            else
            {
                JunimoEchoStep? step = JunimoEchoCatalog.FindStep(stepId);
                if (step == null || !LocalPlayerMeetsRequirements(step))
                {
                    ShowFeedback("junimo_echo.error.missing_offering", isError: true);
                    return;
                }

                context.Helper.Multiplayer.SendMessage(
                    new JunimoEchoClaimPayload { StepId = stepId, IsGrandReward = false },
                    JunimoEchoMessages.ClaimRequest,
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
                HandleClaimRequest(Game1.player.UniqueMultiplayerID, new JunimoEchoClaimPayload { StepId = JunimoEchoCatalog.GrandRewardStepId, IsGrandReward = true });
            }
            else
            {
                context.Helper.Multiplayer.SendMessage(
                    new JunimoEchoClaimPayload { StepId = JunimoEchoCatalog.GrandRewardStepId, IsGrandReward = true },
                    JunimoEchoMessages.ClaimRequest,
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
                if (e.Type == JunimoEchoMessages.RequestSync)
                {
                    SendSyncTo(e.FromPlayerID);
                }
                else if (e.Type == JunimoEchoMessages.ClaimRequest && e.ReadAs<JunimoEchoClaimPayload>() is { } payload)
                {
                    HandleClaimRequest(e.FromPlayerID, payload);
                }
                else if (e.Type == JunimoEchoMessages.ClaimAck && e.ReadAs<JunimoEchoAckPayload>() is { } ack)
                {
                    HandleClientClaimAck(e.FromPlayerID, ack);
                }
                return;
            }

            if (e.FromPlayerID != Game1.MasterPlayer.UniqueMultiplayerID || !Context.IsWorldReady)
                return;

            if (e.Type == JunimoEchoMessages.SyncState && e.ReadAs<JunimoEchoSyncPayload>() is { } sync && sync.Record != null)
            {
                var localRec = context.WorldState.GetOrCreatePlayer(Game1.player.UniqueMultiplayerID, Game1.player.Name);
                sync.Record.EnsureInitialized();
                localRec.JunimoEcho = sync.Record;
                clientCompletedRooms.Clear();
                if (sync.CompletedRooms != null)
                {
                    foreach (string room in sync.CompletedRooms)
                        clientCompletedRooms.Add(room);
                }
                NotifyMenuRefresh();
            }
            else if (e.Type == JunimoEchoMessages.ConsumeOffering && e.ReadAs<PendingJunimoEchoDelivery>() is { } delivery)
            {
                ExecuteClientStepTransaction(delivery);
            }
            else if (e.Type == JunimoEchoMessages.DeliverReward && e.ReadAs<PendingJunimoEchoDelivery>() is { } rewardDelivery)
            {
                DeliverRewardsToLocalPlayer(rewardDelivery);
            }
            else if (e.Type == JunimoEchoMessages.ClaimResult && e.ReadAs<JunimoEchoResultPayload>() is { } result)
            {
                ShowFeedback(result.MessageKey, isError: !result.Success);
                NotifyMenuRefresh();
            }
        }

        private static bool CheckHostRoomComplete(JunimoEchoStep step)
        {
            // Exclusividad de ruta frente a ADR-0021: en una partida de ruta Joja, JojaCDMenu también
            // otorga correos cc* (ccVault, ccPantry, etc.), pero NO debe desbloquear Ecos de los Junimos.
            if (Game1.MasterPlayer != null && Game1.MasterPlayer.mailReceived.Contains("JojaMember"))
                return false;

            if (Game1.MasterPlayer != null)
            {
                if (Game1.MasterPlayer.hasCompletedCommunityCenter()
                    || Game1.MasterPlayer.mailReceived.Contains(step.RoomMailId))
                    return true;
            }

            if (Game1.getLocationFromName("CommunityCenter") is CommunityCenter cc
                && step.AreaNumber >= 0
                && step.AreaNumber < cc.areasComplete.Length
                && cc.areasComplete[step.AreaNumber])
                return true;

            return false;
        }

        private static List<string> CollectCompletedRoomIds() =>
            JunimoEchoCatalog.Steps.Where(CheckHostRoomComplete).Select(s => s.StepId).ToList();

        private static void SendSyncTo(long playerId)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            Farmer? f = Game1.GetPlayer(playerId);
            var rec = context.WorldState.GetOrCreatePlayer(playerId, f?.Name ?? string.Empty);
            rec.JunimoEcho.EnsureInitialized();

            context.Helper.Multiplayer.SendMessage(
                new JunimoEchoSyncPayload
                {
                    Record = rec.JunimoEcho,
                    CompletedRooms = CollectCompletedRoomIds()
                },
                JunimoEchoMessages.SyncState,
                new[] { context.Manifest.UniqueID },
                new[] { playerId });

            // Reenviar recompensa final idempotente en reconexión/sync por si se perdió el paquete anterior.
            if (rec.JunimoEcho.GrandRewardClaimed && playerId != Game1.player.UniqueMultiplayerID)
            {
                var grandDelivery = new PendingJunimoEchoDelivery
                {
                    ReceiptId = JunimoEchoCatalog.BuildReceiptId(playerId, JunimoEchoCatalog.GrandRewardStepId),
                    PlayerId = playerId,
                    StepId = JunimoEchoCatalog.GrandRewardStepId,
                    Items = JunimoEchoCatalog.GrandRewardItems.ToList(),
                    Gold = JunimoEchoCatalog.GrandRewardGold,
                    IsGrandReward = true
                };
                context.Helper.Multiplayer.SendMessage(
                    grandDelivery,
                    JunimoEchoMessages.DeliverReward,
                    new[] { context.Manifest.UniqueID },
                    new[] { playerId });
            }
        }

        private static void HandleClaimRequest(long playerId, JunimoEchoClaimPayload payload)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            Farmer? player = Game1.GetPlayer(playerId, onlyOnline: true);
            if (player == null)
                return;

            var playerRecord = context.WorldState.GetOrCreatePlayer(playerId, player.Name);
            playerRecord.JunimoEcho.EnsureInitialized();
            bool isLocalHost = playerId == Game1.player.UniqueMultiplayerID;

            if (payload.IsGrandReward)
            {
                JunimoEchoClaimOutcome outcome = JunimoEchoCatalog.RecordGrandRewardClaim(playerId, playerRecord.JunimoEcho);
                if (!outcome.Success)
                {
                    SendClaimResult(playerId, payload.StepId, success: false, "junimo_echo.error.grand_locked");
                    return;
                }

                var delivery = new PendingJunimoEchoDelivery
                {
                    ReceiptId = outcome.ReceiptId,
                    PlayerId = playerId,
                    StepId = JunimoEchoCatalog.GrandRewardStepId,
                    Items = JunimoEchoCatalog.GrandRewardItems.ToList(),
                    Gold = JunimoEchoCatalog.GrandRewardGold,
                    IsGrandReward = true
                };

                if (isLocalHost)
                {
                    DeliverRewardsToLocalPlayer(delivery);
                    NotifyMenuRefresh();
                }
                else
                {
                    context.Helper.Multiplayer.SendMessage(delivery, JunimoEchoMessages.DeliverReward,
                        new[] { context.Manifest.UniqueID }, new[] { playerId });
                    SendSyncTo(playerId);
                }

                SendClaimResult(playerId, payload.StepId, success: true, "junimo_echo.grand.claimed");
                return;
            }

            JunimoEchoStep? step = JunimoEchoCatalog.FindStep(payload.StepId);
            if (step == null)
            {
                SendClaimResult(playerId, payload.StepId, success: false, "junimo_echo.error.unknown_step");
                return;
            }

            JunimoEchoClaimOutcome validation = JunimoEchoCatalog.ValidateStepClaim(
                step.StepId,
                playerId,
                playerRecord.JunimoEcho,
                CheckHostRoomComplete(step));
            if (!validation.Success)
            {
                string key = validation.Failure == JunimoEchoClaimFailure.AlreadyCompleted
                    ? "junimo_echo.error.already_completed"
                    : "junimo_echo.error.room_locked";
                SendClaimResult(playerId, step.StepId, success: false, key);
                return;
            }

            if (isLocalHost)
            {
                if (!LocalPlayerMeetsRequirements(step))
                {
                    SendClaimResult(playerId, step.StepId, success: false, "junimo_echo.error.missing_offering");
                    return;
                }

                ConsumeRequirementsFromLocalPlayer(step);
                JunimoEchoCatalog.RecordStepCompletion(step.StepId, playerId, playerRecord.JunimoEcho, CheckHostRoomComplete(step));

                var delivery = new PendingJunimoEchoDelivery
                {
                    ReceiptId = validation.ReceiptId,
                    PlayerId = playerId,
                    StepId = step.StepId,
                    Items = step.Rewards.ToList(),
                    Gold = step.RewardGold
                };
                DeliverRewardsToLocalPlayer(delivery);
                SendClaimResult(playerId, step.StepId, success: true, "junimo_echo.step.completed");
                NotifyMenuRefresh();
            }
            else
            {
                // En cliente remoto: nonce impredecible + NO marcamos Completed hasta recibir ClaimAck válido
                // tras el consumo real en el cliente propietario (cierra forja de Ack y soft-locks).
                var claimKey = (playerId, step.StepId);
                DateTimeOffset now = DateTimeOffset.UtcNow;
                if (inFlightRemoteClaims.TryGetValue(claimKey, out var active) && active.ExpiresUtc > now)
                    return;

                string nonce = Guid.NewGuid().ToString("N");
                inFlightRemoteClaims[claimKey] = (nonce, now + ClaimNonceTtl);

                var delivery = new PendingJunimoEchoDelivery
                {
                    ReceiptId = nonce,
                    PlayerId = playerId,
                    StepId = step.StepId,
                    Items = step.Rewards.ToList(),
                    Gold = step.RewardGold
                };
                context.Helper.Multiplayer.SendMessage(delivery, JunimoEchoMessages.ConsumeOffering,
                    new[] { context.Manifest.UniqueID }, new[] { playerId });
            }
        }

        private static void HandleClientClaimAck(long playerId, JunimoEchoAckPayload ack)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            JunimoEchoStep? step = JunimoEchoCatalog.FindStep(ack.StepId);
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
                    string.IsNullOrWhiteSpace(ack.MessageKey) ? "junimo_echo.error.missing_offering" : ack.MessageKey);
                return;
            }

            Farmer? player = Game1.GetPlayer(playerId);
            var rec = context.WorldState.GetOrCreatePlayer(playerId, player?.Name ?? string.Empty);
            rec.JunimoEcho.EnsureInitialized();

            JunimoEchoCatalog.RecordStepCompletion(step.StepId, playerId, rec.JunimoEcho, CheckHostRoomComplete(step));
            SendSyncTo(playerId);
            SendClaimResult(playerId, step.StepId, success: true, "junimo_echo.step.completed");
        }

        private static void ExecuteClientStepTransaction(PendingJunimoEchoDelivery delivery)
        {
            if (context == null || Game1.player == null || delivery.PlayerId != Game1.player.UniqueMultiplayerID)
                return;

            string logicalReceiptId = JunimoEchoCatalog.BuildReceiptId(Game1.player.UniqueMultiplayerID, delivery.StepId);
            string key = JunimoEchoCatalog.BuildModDataReceiptKey(logicalReceiptId);
            if (Game1.player.modData.ContainsKey(key))
            {
                // Ya fue consumido y recompensado antes: re-confirmar con el nonce actual sin cobrar/entregar otra vez.
                SendAckToHost(delivery.ReceiptId, delivery.StepId, success: true, "junimo_echo.step.completed");
                return;
            }

            JunimoEchoStep? step = JunimoEchoCatalog.FindStep(delivery.StepId);
            if (step == null || !LocalPlayerMeetsRequirements(step))
            {
                SendAckToHost(delivery.ReceiptId, delivery.StepId, success: false, "junimo_echo.error.missing_offering");
                return;
            }

            ConsumeRequirementsFromLocalPlayer(step);
            DeliverRewardsToLocalPlayer(new PendingJunimoEchoDelivery
            {
                ReceiptId = logicalReceiptId,
                PlayerId = delivery.PlayerId,
                StepId = delivery.StepId,
                Items = delivery.Items,
                Gold = delivery.Gold,
                IsGrandReward = delivery.IsGrandReward
            });
            SendAckToHost(delivery.ReceiptId, delivery.StepId, success: true, "junimo_echo.step.completed");
            NotifyMenuRefresh();
        }

        private static void SendAckToHost(string receiptId, string stepId, bool success, string messageKey)
        {
            if (context == null)
                return;

            context.Helper.Multiplayer.SendMessage(
                new JunimoEchoAckPayload
                {
                    ReceiptId = receiptId,
                    StepId = stepId,
                    Success = success,
                    MessageKey = messageKey
                },
                JunimoEchoMessages.ClaimAck,
                new[] { context.Manifest.UniqueID },
                new[] { Game1.MasterPlayer.UniqueMultiplayerID });
        }

        private static void ConsumeRequirementsFromLocalPlayer(JunimoEchoStep step)
        {
            Farmer player = Game1.player;
            foreach (JunimoEchoRequirement req in step.Requirements)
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

        private static void DeliverRewardsToLocalPlayer(PendingJunimoEchoDelivery delivery)
        {
            Farmer player = Game1.player;
            if (player == null || delivery.PlayerId != player.UniqueMultiplayerID)
                return;

            string receiptKey = JunimoEchoCatalog.BuildModDataReceiptKey(delivery.ReceiptId);
            if (player.modData.ContainsKey(receiptKey))
                return;

            player.modData[receiptKey] = "1";

            if (delivery.Gold > 0)
                DailyRolloverModule.SetFarmerMoney(player, player.Money + delivery.Gold);

            foreach (JunimoEchoReward reward in delivery.Items)
            {
                Item item = ItemRegistry.Create(reward.ItemId, reward.Amount);
                Item? leftover = player.addItemToInventory(item);
                if (leftover != null)
                    Game1.createItemDebris(leftover, player.getStandingPosition(), player.FacingDirection, player.currentLocation);
            }

            Game1.playSound(delivery.IsGrandReward ? "reward" : "yoba");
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
                new JunimoEchoResultPayload { Success = success, StepId = stepId, MessageKey = messageKey },
                JunimoEchoMessages.ClaimResult,
                new[] { context.Manifest.UniqueID },
                new[] { playerId });
        }

        private static void ShowFeedback(string messageKey, bool isError)
        {
            string msg = I18n.Get(messageKey);
            Game1.addHUDMessage(new HUDMessage(msg, isError ? HUDMessage.error_type : HUDMessage.newQuest_type));
            if (Game1.activeClickableMenu is JunimoEchoMenu menu)
                menu.ShowBanner(msg, isError);
        }

        private static void NotifyMenuRefresh()
        {
            if (Game1.activeClickableMenu is JunimoEchoMenu menu)
                menu.Refresh();
        }
    }
}
