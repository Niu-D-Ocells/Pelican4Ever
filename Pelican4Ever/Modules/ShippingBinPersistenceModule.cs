using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Xna.Framework;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Models;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Inventories;

namespace Pelican4Ever.Modules
{
    /// <summary>
    /// Guarda y repone los cajones de envío personales de los farmhands, que el juego no serializa
    /// (<c>Farmer.personalShippingBin</c> es <c>[XmlIgnore]</c>; solo el del anfitrión viaja en <c>SaveGame.shippingBin</c>).
    /// Sin esto, un reinicio o una restauración a mitad de día vacía sus cajones y lo enviado ese día no se cobra.
    /// <para>
    /// La copia viaja en los datos de la partida (<see cref="PersonalShippingBinSnapshot.SaveDataKey"/>) y se escribe en
    /// cada guardado del mod o nativo desde <see cref="PersistenceModule.FlushToSaveData"/>. Al cargar, se repone solo si
    /// es del mismo día de juego: el guardado nocturno se hace con los cajones ya cobrados y vacíos.
    /// </para>
    /// <para>
    /// Además genera el recibo observable del envío (#89): al cerrar el día captura el desglose de cada cajón
    /// antes de que el juego lo cobre y vacíe, lo guarda con la partida y lo muestra al jugador en el chat
    /// cuando entra (mensaje <c>ServerBroadcast</c> ya existente, dirigido solo a él; un cliente anterior lo
    /// pinta igual, sin cambio de protocolo ni de suelo de cliente). Si al cargar se descarta una copia de un
    /// día anterior sin recibo de cobro, el envío se perdió entre reinicios (#86) y el aviso lo dice
    /// explícitamente en vez de desaparecer en silencio. Solo observabilidad: no toca el cobro.
    /// </para>
    /// </summary>
    public sealed class ShippingBinPersistenceModule : Framework.IModule
    {
        private static Framework.ModContext? context;
        private static XmlSerializer? itemSerializer;
        private static ShippingBinReceiptStore? receipts;

        /// <summary>Segundos que un jugador lleva en línea en esta sesión, para no avisar antes de que su chat exista.</summary>
        private static readonly Dictionary<long, int> onlineSeconds = new();

        public string Name => "ShippingBinPersistence";

        public Framework.ModuleSide Side => Framework.ModuleSide.Host;

        public void Register(Framework.ModContext ctx)
        {
            context = ctx;
            ctx.Helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
            ctx.Helper.Events.GameLoop.DayEnding += OnDayEnding;
            ctx.Helper.Events.GameLoop.OneSecondUpdateTicked += OnOneSecondUpdateTicked;
            ctx.Helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
            {
                receipts = null;
                onlineSeconds.Clear();
            };
        }

        /// <summary>Cuenta las unidades que hay ahora mismo en los cajones de envío personales.</summary>
        public static int CountPendingUnits()
        {
            if (!Context.IsWorldReady || !Context.IsMainPlayer || !Game1.player.team.useSeparateWallets.Value)
                return 0;

            int units = 0;
            foreach (Farmer farmer in Game1.getAllFarmers())
            {
                if (farmer == null || farmer.isUnclaimedFarmhand)
                    continue;
                foreach (Item? item in farmer.personalShippingBin.Value ?? new Inventory())
                    units += item == null ? 0 : Math.Max(0, item.Stack);
            }

            return units;
        }

        /// <summary>
        /// Escribe la copia de los cajones en los datos de la partida para que el guardado en curso la incluya.
        /// Lo llama <see cref="PersistenceModule.FlushToSaveData"/> antes de cada guardado; no lanza excepciones.
        /// </summary>
        public static void PrepareForSave(Framework.ModContext ctx)
        {
            if (!Context.IsMainPlayer || Game1.player?.team == null)
                return;

            try
            {
                int gameDay = Game1.Date.TotalDays;
                PersonalShippingBinSnapshot snapshot;
                if (!Game1.player.team.useSeparateWallets.Value)
                {
                    // Con cartera compartida el juego usa Farm.shippingBin, que sí se guarda.
                    snapshot = new PersonalShippingBinSnapshot { GameDay = gameDay };
                }
                else
                {
                    var bins = new List<KeyValuePair<long, IEnumerable<StoredShippingBinItem>>>();
                    foreach (Farmer farmer in Game1.getAllFarmhands())
                    {
                        // El cajón del anfitrión lo guarda el juego (SaveGame.shippingBin); copiarlo lo duplicaría.
                        if (farmer == null || farmer.isUnclaimedFarmhand || farmer.IsMainPlayer)
                            continue;
                        IInventory? bin = farmer.personalShippingBin.Value;
                        if (bin == null || bin.Count == 0)
                            continue;
                        bins.Add(new KeyValuePair<long, IEnumerable<StoredShippingBinItem>>(
                            farmer.UniqueMultiplayerID,
                            bin.Where(i => i != null).Select(i => ToStored(ctx, i!)).ToList()));
                    }

                    snapshot = PersonalShippingBinLogic.Build(gameDay, bins);
                }

                ctx.Helper.Data.WriteSaveData(PersonalShippingBinSnapshot.SaveDataKey, snapshot);
                int units = PersonalShippingBinLogic.CountUnits(snapshot);
                if (units > 0)
                {
                    ctx.Monitor.Log(
                        $"[ShippingBin] Copia de cajones personales del día {gameDay}: {units} objeto(s) de {snapshot.Bins.Count} jugador(es).",
                        LogLevel.Trace);
                }
            }
            catch (Exception ex)
            {
                ctx.Monitor.Log($"[ShippingBin] No se pudo copiar los cajones de envío personales: {ex}", LogLevel.Error);
            }
        }

        private static void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
        {
            if (context == null || !Context.IsMainPlayer)
                return;

            try
            {
                LoadReceipts(context);
                Restore(context);
            }
            catch (Exception ex)
            {
                context.Monitor.Log($"[ShippingBin] No se pudieron reponer los cajones de envío personales: {ex}", LogLevel.Error);
            }
        }

        private static void Restore(Framework.ModContext ctx)
        {
            PersonalShippingBinSnapshot? snapshot =
                ctx.Helper.Data.ReadSaveData<PersonalShippingBinSnapshot>(PersonalShippingBinSnapshot.SaveDataKey);
            int today = Game1.Date.TotalDays;
            bool separate = Game1.player.team.useSeparateWallets.Value;
            if (!PersonalShippingBinLogic.ShouldRestore(snapshot, today, separate))
            {
                if (snapshot != null && snapshot.Bins.Count > 0 && snapshot.GameDay != today)
                {
                    ctx.Monitor.Log(
                        $"[ShippingBin] Copia de cajones del día {snapshot.GameDay} descartada: la partida cargada es del día {today}.",
                        LogLevel.Info);
                    // Copia de un día ya cerrado sin recibo de cobro: el envío se perdió entre reinicios (#86).
                    // Si el rollover cobró, el recibo ya existe y Upsert no lo degrada a perdido.
                    if (snapshot.GameDay >= 0 && snapshot.GameDay < today)
                        RecordLostShipments(ctx, snapshot);
                }
                return;
            }

            var farmers = Game1.getAllFarmers().Where(f => f != null).ToDictionary(f => f.UniqueMultiplayerID);
            int restoredUnits = 0;
            int restoredPlayers = 0;
            int fallbacks = 0;
            foreach (var pair in snapshot!.Bins)
            {
                if (!farmers.TryGetValue(pair.Key, out Farmer? farmer) || farmer.isUnclaimedFarmhand || farmer.IsMainPlayer)
                {
                    ctx.Monitor.Log($"[ShippingBin] El jugador {pair.Key} ya no existe; no se reponen sus {pair.Value.Count} montón(es).", LogLevel.Warn);
                    continue;
                }

                IInventory bin = farmer.personalShippingBin.Value;
                if (bin.Count > 0)
                {
                    // Al cargar el cajón siempre llega vacío; si no, otro mod lo ha rellenado y no se duplica.
                    ctx.Monitor.Log($"[ShippingBin] El cajón de {farmer.Name} ya tiene objetos al cargar; no se repone.", LogLevel.Warn);
                    continue;
                }

                foreach (StoredShippingBinItem stored in pair.Value)
                {
                    Item? item = FromStored(stored, out bool usedFallback);
                    if (item == null)
                    {
                        ctx.Monitor.Log($"[ShippingBin] No se pudo recrear {stored.DisplayName} ({stored.QualifiedItemId}) x{stored.Stack} de {farmer.Name}.", LogLevel.Error);
                        continue;
                    }

                    if (usedFallback)
                        fallbacks++;
                    bin.Add(item);
                    restoredUnits += item.Stack;
                }

                restoredPlayers++;
            }

            ctx.Monitor.Log(
                $"[ShippingBin] Cajones de envío personales repuestos: {restoredUnits} objeto(s) de {restoredPlayers} jugador(es) (día {today})"
                + (fallbacks > 0 ? $"; {fallbacks} recreado(s) solo por id, calidad y cantidad." : "."),
                LogLevel.Info);
        }


        /// <summary>
        /// Al cerrar el día, antes de que el juego cobre y vacíe los cajones, captura el desglose por jugador
        /// para mostrarlo cuando entre (#89). El precio unitario es el de venta a tienda del propietario,
        /// con los multiplicadores de <see cref="EconomyModule"/> ya aplicados por su parche.
        /// </summary>
        private static void OnDayEnding(object? sender, DayEndingEventArgs e)
        {
            if (context == null || !Context.IsMainPlayer || !Context.IsWorldReady || Game1.player?.team == null)
                return;

            try
            {
                LoadReceipts(context);
                int gameDay = Game1.Date.TotalDays;
                bool separate = Game1.player.team.useSeparateWallets.Value;
                bool changed = false;
                foreach (Farmer farmer in Game1.getAllFarmers())
                {
                    if (farmer == null || farmer.isUnclaimedFarmhand)
                        continue;
                    // El anfitrión usa el cajón de la granja principal; cada farmhand, el personal con
                    // carteras separadas. Con cartera compartida el cajón es uno y el recibo va al anfitrión.
                    IInventory? bin = farmer.IsMainPlayer
                        ? Game1.getFarm()?.getShippingBin(farmer)
                        : (separate ? farmer.personalShippingBin.Value : null);
                    if (bin == null || bin.Count == 0)
                        continue;
                    ShippingBinReceipt? receipt = ShippingBinReceiptLogic.BuildReceipt(
                        farmer.UniqueMultiplayerID,
                        gameDay,
                        ShippingBinReceipt.StatusPaid,
                        bin.Where(i => i != null).Select(i => ToReceiptLine(i!, farmer.UniqueMultiplayerID)));
                    if (receipt != null && ShippingBinReceiptLogic.Upsert(receipts!, receipt))
                    {
                        changed = true;
                        context.Monitor.Log(
                            $"[ShippingBin] Recibo del día {gameDay} para {farmer.Name}: {receipt.Lines.Count} línea(s), {receipt.TotalGold}g.",
                            LogLevel.Info);
                    }
                }

                if (changed)
                    SaveReceipts(context);
            }
            catch (Exception ex)
            {
                context.Monitor.Log($"[ShippingBin] No se pudo capturar el desglose de envíos del día: {ex}", LogLevel.Error);
            }
        }

        /// <summary>Convierte una copia descartada de un día anterior en aviso explícito de envío perdido (#86/#89).</summary>
        private static void RecordLostShipments(Framework.ModContext ctx, PersonalShippingBinSnapshot snapshot)
        {
            LoadReceipts(ctx);
            bool changed = false;
            foreach (var pair in snapshot.Bins)
            {
                var lines = new List<ShippingBinReceiptLine>();
                foreach (StoredShippingBinItem stored in pair.Value)
                {
                    Item? item = FromStored(stored, out _);
                    lines.Add(item != null
                        ? ToReceiptLine(item, pair.Key)
                        : new ShippingBinReceiptLine
                        {
                            QualifiedItemId = stored.QualifiedItemId,
                            DisplayName = stored.DisplayName,
                            Stack = stored.Stack,
                            Quality = stored.Quality,
                            UnitPrice = 0
                        });
                }

                ShippingBinReceipt? receipt = ShippingBinReceiptLogic.BuildReceipt(
                    pair.Key, snapshot.GameDay, ShippingBinReceipt.StatusLost, lines);
                if (receipt != null && ShippingBinReceiptLogic.Upsert(receipts!, receipt))
                {
                    changed = true;
                    ctx.Monitor.Log(
                        $"[ShippingBin] Envío del día {snapshot.GameDay} del jugador {pair.Key} perdido entre reinicios: {receipt.TotalGold}g sin cobrar.",
                        LogLevel.Warn);
                }
            }

            if (changed)
                SaveReceipts(ctx);
        }

        /// <summary>
        /// Muestra a cada jugador en línea sus recibos pendientes, unos segundos después de entrar para que
        /// su chat ya exista. Al anfitrión se le pinta en local; al resto, con el mensaje
        /// <c>ServerBroadcast</c> existente dirigido solo a él. Si el host cae antes del siguiente guardado,
        /// el aviso puede repetirse una vez: preferible a perderlo.
        /// </summary>
        private static void OnOneSecondUpdateTicked(object? sender, OneSecondUpdateTickedEventArgs e)
        {
            if (context == null || !Context.IsMainPlayer || !Context.IsWorldReady)
                return;

            try
            {
                LoadReceipts(context);
                if (receipts!.Receipts.All(r => r.Delivered))
                    return;

                var online = Game1.getOnlineFarmers().Where(f => f != null).ToList();
                var onlineIds = online.Select(f => f.UniqueMultiplayerID).ToHashSet();
                foreach (long id in onlineSeconds.Keys.Where(id => !onlineIds.Contains(id)).ToList())
                    onlineSeconds.Remove(id);

                bool changed = false;
                foreach (Farmer farmer in online)
                {
                    onlineSeconds.TryGetValue(farmer.UniqueMultiplayerID, out int seconds);
                    onlineSeconds[farmer.UniqueMultiplayerID] = seconds + 1;
                    if (seconds < 3)
                        continue;

                    foreach (ShippingBinReceipt receipt in ShippingBinReceiptLogic.PendingFor(receipts, farmer.UniqueMultiplayerID))
                    {
                        string message = ShippingBinReceiptLogic.Format(
                            receipt,
                            I18n.Get("shipping_receipt.paid"),
                            I18n.Get("shipping_receipt.lost"),
                            I18n.Get("shipping_receipt.line"),
                            I18n.Get("shipping_receipt.more"));
                        if (farmer.IsMainPlayer)
                        {
                            Game1.chatBox?.addMessage(message, new Color(255, 215, 0));
                        }
                        else
                        {
                            context.Helper.Multiplayer.SendMessage(
                                new ServerBroadcastPayload
                                {
                                    Source = "system",
                                    Author = "Servidor",
                                    Channel = "system",
                                    Message = message,
                                    ColorR = 255,
                                    ColorG = 215,
                                    ColorB = 0,
                                    IsCritical = receipt.Status == ShippingBinReceipt.StatusLost
                                },
                                ChatMessages.ServerBroadcast,
                                new[] { context.Manifest.UniqueID, "Pelican4Ever.Chat" },
                                new[] { farmer.UniqueMultiplayerID });
                        }

                        receipt.Delivered = true;
                        changed = true;
                        context.Monitor.Log(
                            $"[ShippingBin] Recibo del día {receipt.GameDay} ({receipt.Status}, {receipt.TotalGold}g) mostrado a {farmer.Name}.",
                            LogLevel.Info);
                    }
                }

                if (changed)
                {
                    ShippingBinReceiptLogic.Prune(receipts, Game1.Date.TotalDays);
                    SaveReceipts(context);
                }
            }
            catch (Exception ex)
            {
                context.Monitor.Log($"[ShippingBin] No se pudieron mostrar los recibos de envío: {ex}", LogLevel.Error);
            }
        }

        private static ShippingBinReceiptLine ToReceiptLine(Item item, long ownerId) => new()
        {
            QualifiedItemId = item.QualifiedItemId ?? string.Empty,
            DisplayName = item.DisplayName ?? item.Name ?? string.Empty,
            Stack = item.Stack,
            Quality = item.Quality,
            UnitPrice = item is StardewValley.Object obj
                ? Math.Max(0, obj.sellToStorePrice(ownerId))
                : Math.Max(0, item.salePrice())
        };

        private static void LoadReceipts(Framework.ModContext ctx)
        {
            receipts ??= ctx.Helper.Data.ReadSaveData<ShippingBinReceiptStore>(ShippingBinReceiptStore.SaveDataKey)
                ?? new ShippingBinReceiptStore();
            receipts.Receipts ??= new List<ShippingBinReceipt>();
        }

        private static void SaveReceipts(Framework.ModContext ctx)
        {
            if (receipts != null)
                ctx.Helper.Data.WriteSaveData(ShippingBinReceiptStore.SaveDataKey, receipts);
        }

        private static StoredShippingBinItem ToStored(Framework.ModContext ctx, Item item)
        {
            var stored = new StoredShippingBinItem
            {
                QualifiedItemId = item.QualifiedItemId ?? string.Empty,
                Stack = item.Stack,
                Quality = item.Quality,
                DisplayName = item.DisplayName ?? item.Name ?? string.Empty
            };

            try
            {
                using var writer = new StringWriter();
                ItemSerializer.Serialize(writer, item);
                stored.ItemXml = writer.ToString();
            }
            catch (Exception ex)
            {
                ctx.Monitor.Log($"[ShippingBin] {stored.DisplayName} ({stored.QualifiedItemId}) no se pudo serializar; se guardará por id: {ex.GetBaseException().Message}", LogLevel.Trace);
            }

            return stored;
        }

        private static Item? FromStored(StoredShippingBinItem stored, out bool usedFallback)
        {
            usedFallback = false;
            if (!string.IsNullOrWhiteSpace(stored.ItemXml))
            {
                try
                {
                    using var reader = XmlReader.Create(new StringReader(stored.ItemXml!));
                    if (ItemSerializer.Deserialize(reader) is Item item)
                        return item;
                }
                catch (Exception)
                {
                    // Se recrea por id más abajo.
                }
            }

            if (string.IsNullOrWhiteSpace(stored.QualifiedItemId) || stored.Stack <= 0)
                return null;

            usedFallback = true;
            return ItemRegistry.Create(stored.QualifiedItemId, stored.Stack, stored.Quality, allowNull: true);
        }

        /// <summary>Serializador de <see cref="Item"/> con los tipos derivados que declara el juego (<c>XmlInclude</c>).</summary>
        private static XmlSerializer ItemSerializer => itemSerializer ??= new XmlSerializer(typeof(Item));
    }
}
