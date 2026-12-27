using System;
using System.Collections.Generic;
using System.Linq;

namespace Pelican4Ever.Core.World
{
    /// <summary>Subconjunto de opciones de un diálogo paginado.</summary>
    public sealed record DialoguePageSlice<T>(
        int PageIndex,
        int TotalPages,
        IReadOnlyList<T> Items,
        bool HasPrevious,
        bool HasNext);

    /// <summary>
    /// Paginación pura de listas largas de opciones para <c>DialogueBox</c> nativo, evitando que
    /// las respuestas superen el alto disponible del viewport (p. ej. 1280×720).
    /// </summary>
    public static class PagedDialogueLogic
    {
        public const int DefaultPageSize = 4;

        public static DialoguePageSlice<T> Slice<T>(IReadOnlyList<T> items, int pageIndex, int pageSize = DefaultPageSize)
        {
            if (items == null)
                throw new ArgumentNullException(nameof(items));

            int effectivePageSize = Math.Max(1, pageSize);
            if (items.Count == 0)
            {
                return new DialoguePageSlice<T>(0, 1, Array.Empty<T>(), HasPrevious: false, HasNext: false);
            }

            int totalPages = (items.Count + effectivePageSize - 1) / effectivePageSize;
            int clampedPage = Math.Clamp(pageIndex, 0, totalPages - 1);
            int skip = clampedPage * effectivePageSize;
            var pageItems = items.Skip(skip).Take(effectivePageSize).ToList();

            return new DialoguePageSlice<T>(
                clampedPage,
                totalPages,
                pageItems,
                HasPrevious: clampedPage > 0,
                HasNext: clampedPage < totalPages - 1);
        }
    }
}
