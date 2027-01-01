using System;
using System.Collections.Generic;
using System.Linq;

namespace Pelican4Ever.Core.Admin
{
    /// <summary>Una línea del desglose de un envío del cajón de envío (objeto, cantidad e importe).</summary>
    public sealed class ShippingBinReceiptLine
    {
        public string QualifiedItemId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int Stack { get; set; }
        public int Quality { get; set; }

        /// <summary>Precio de venta por unidad en el momento de cerrar el día (con multiplicadores del mod).</summary>
        public int UnitPrice { get; set; }

        public int TotalPrice => Math.Max(0, Stack) * Math.Max(0, UnitPrice);
    }

    /// <summary>
    /// Recibo observable de un envío del cajón de envío de un jugador: qué se envió el día
    /// <see cref="GameDay"/>, cuánto se cobró en el rollover (<see cref="StatusPaid"/>) o si el envío se
    /// perdió entre reinicios sin cobrarse (<see cref="StatusLost"/>, ver #86). Solo observabilidad:
    /// el cobro lo sigue haciendo el juego como hasta ahora.
    /// </summary>
    public sealed class ShippingBinReceipt
    {
        public const string StatusPaid = "paid";
        public const string StatusLost = "lost";

        public long PlayerId { get; set; }

        /// <summary>Día de juego (<c>Game1.Date.TotalDays</c>) en el que se envió, el que cierra el rollover.</summary>
        public int GameDay { get; set; } = -1;

        public string Status { get; set; } = StatusPaid;
        public List<ShippingBinReceiptLine> Lines { get; set; } = new();
        public int TotalGold { get; set; }

        /// <summary>True cuando el aviso ya se mostró al jugador al entrar (no se repite en cada conexión).</summary>
        public bool Delivered { get; set; }
    }

    /// <summary>Recibos pendientes de mostrar, guardados con la partida en el host.</summary>
    public sealed class ShippingBinReceiptStore
    {
        /// <summary>Clave en los datos de la partida (<c>Helper.Data.WriteSaveData</c>).</summary>
        public const string SaveDataKey = "Pelican4Ever.ShippingBinReceipts";

        public List<ShippingBinReceipt> Receipts { get; set; } = new();
    }

    /// <summary>Decisiones puras sobre recibos del cajón de envío (#89).</summary>
    public static class ShippingBinReceiptLogic
    {
        /// <summary>Máximo de líneas que se enseñan en el aviso de chat; el resto se resume.</summary>
        public const int MaxShownLines = 15;

        /// <summary>Días que se conserva un recibo ya mostrado antes de podarlo.</summary>
        public const int DeliveredRetentionDays = 14;

        /// <summary>
        /// Construye el recibo de un jugador agregando montones del mismo objeto, calidad y precio unitario.
        /// Devuelve null si no hay nada que contar (cajón vacío).
        /// </summary>
        public static ShippingBinReceipt? BuildReceipt(
            long playerId,
            int gameDay,
            string status,
            IEnumerable<ShippingBinReceiptLine> rawLines)
        {
            if (rawLines == null)
                throw new ArgumentNullException(nameof(rawLines));

            List<ShippingBinReceiptLine> lines = rawLines
                .Where(l => l != null && l.Stack > 0)
                .GroupBy(l => (l.QualifiedItemId, l.Quality, l.UnitPrice, l.DisplayName))
                .Select(g => new ShippingBinReceiptLine
                {
                    QualifiedItemId = g.Key.QualifiedItemId,
                    DisplayName = g.Key.DisplayName,
                    Quality = g.Key.Quality,
                    UnitPrice = Math.Max(0, g.Key.UnitPrice),
                    Stack = g.Sum(l => l.Stack)
                })
                .OrderByDescending(l => l.TotalPrice)
                .ThenBy(l => l.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (lines.Count == 0)
                return null;

            return new ShippingBinReceipt
            {
                PlayerId = playerId,
                GameDay = gameDay,
                Status = string.Equals(status, ShippingBinReceipt.StatusLost, StringComparison.OrdinalIgnoreCase)
                    ? ShippingBinReceipt.StatusLost
                    : ShippingBinReceipt.StatusPaid,
                Lines = lines,
                TotalGold = lines.Sum(l => l.TotalPrice),
                Delivered = false
            };
        }

        /// <summary>
        /// Inserta o sustituye el recibo de (jugador, día). Un recibo cobrado nunca se degrada a perdido:
        /// si el rollover ya generó el recibo, la copia de cajones de ese día que se descarta al recargar
        /// no es una pérdida (#86), es el mismo envío ya cobrado. Devuelve true si el almacén cambió.
        /// </summary>
        public static bool Upsert(ShippingBinReceiptStore store, ShippingBinReceipt receipt)
        {
            if (store == null)
                throw new ArgumentNullException(nameof(store));
            if (receipt == null)
                throw new ArgumentNullException(nameof(receipt));

            store.Receipts ??= new List<ShippingBinReceipt>();
            ShippingBinReceipt? existing = store.Receipts.FirstOrDefault(
                r => r.PlayerId == receipt.PlayerId && r.GameDay == receipt.GameDay);
            if (existing != null)
            {
                bool existingPaid = !string.Equals(existing.Status, ShippingBinReceipt.StatusLost, StringComparison.OrdinalIgnoreCase);
                bool newLost = string.Equals(receipt.Status, ShippingBinReceipt.StatusLost, StringComparison.OrdinalIgnoreCase);
                if (existingPaid && newLost)
                    return false;
                if (existing.Delivered && !newLost)
                    return false;
                store.Receipts.Remove(existing);
            }

            store.Receipts.Add(receipt);
            return true;
        }

        /// <summary>Recibos aún no mostrados de un jugador, del día más antiguo al más reciente.</summary>
        public static IReadOnlyList<ShippingBinReceipt> PendingFor(ShippingBinReceiptStore? store, long playerId) =>
            store?.Receipts == null
                ? Array.Empty<ShippingBinReceipt>()
                : store.Receipts
                    .Where(r => r.PlayerId == playerId && !r.Delivered)
                    .OrderBy(r => r.GameDay)
                    .ToList();

        /// <summary>
        /// Poda recibos ya mostrados con más de <see cref="DeliveredRetentionDays"/> días. Los no mostrados
        /// se conservan siempre: un jugador que vuelve tras semanas debe ver su cobro o su pérdida.
        /// </summary>
        public static int Prune(ShippingBinReceiptStore store, int currentGameDay)
        {
            if (store?.Receipts == null)
                return 0;
            return store.Receipts.RemoveAll(
                r => r.Delivered && currentGameDay - r.GameDay > DeliveredRetentionDays);
        }

        /// <summary>
        /// Texto del aviso con plantillas i18n del llamador. Marcadores: <c>{{day}}</c>, <c>{{total}}</c>,
        /// <c>{{lines}}</c> en la cabecera y <c>{{item}}</c>, <c>{{count}}</c>, <c>{{gold}}</c> por línea;
        /// <c>{{count}}</c> en el resumen de líneas omitidas. Una sola línea de chat por recibo.
        /// </summary>
        public static string Format(
            ShippingBinReceipt receipt,
            string paidTemplate,
            string lostTemplate,
            string lineTemplate,
            string moreTemplate)
        {
            if (receipt == null)
                throw new ArgumentNullException(nameof(receipt));

            List<ShippingBinReceiptLine> lines = receipt.Lines ?? new List<ShippingBinReceiptLine>();
            var parts = lines.Take(MaxShownLines)
                .Select(l => lineTemplate
                    .Replace("{{item}}", l.DisplayName)
                    .Replace("{{count}}", l.Stack.ToString())
                    .Replace("{{gold}}", l.TotalPrice.ToString()))
                .ToList();
            int omitted = lines.Count - parts.Count;
            if (omitted > 0)
                parts.Add(moreTemplate.Replace("{{count}}", omitted.ToString()));

            string template = string.Equals(receipt.Status, ShippingBinReceipt.StatusLost, StringComparison.OrdinalIgnoreCase)
                ? lostTemplate
                : paidTemplate;
            return template
                .Replace("{{day}}", receipt.GameDay.ToString())
                .Replace("{{total}}", receipt.TotalGold.ToString())
                .Replace("{{lines}}", string.Join("; ", parts));
        }
    }
}
