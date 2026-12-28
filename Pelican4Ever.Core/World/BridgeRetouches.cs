using System.Collections.Generic;
using System.Linq;

namespace Pelican4Ever.Core.World
{
    /// <summary>
    /// Casilla retocada a mano en los mapas puente: capa, posición, índice y hoja opcional
    /// (<c>null</c> usa la hoja exterior <c>outdoors</c>).
    /// </summary>
    public readonly record struct BridgeRetouch(string Layer, int X, int Y, int TileIndex, string? TileSheetId = null);

    /// <summary>
    /// Ajustes finales de casillas hechos a mano en Tiled sobre <c>Pelican4Ever_Bridge_OesteSellado.tmx</c>
    /// y extendidos a toda la cadena de puentes (<c>Pelican4Ever_Bridge_1..15</c>).
    /// <c>FarmSlotModule.ComposeBridgeMap</c> los aplica al final de la composición.
    /// </summary>
    public static class BridgeRetouches
    {
        /// <summary>
        /// Retoques comunes a todos los puentes (borde oeste superior a la salida, relieves y caminos internos,
        /// franja norte del portal noreste y esquina noreste).
        /// </summary>
        public static IReadOnlyList<BridgeRetouch> Common { get; } = new BridgeRetouch[]
        {
            new("Back", 0, 14, 326),
            new("Back", 0, 15, 351),
            new("Back", 1, 14, 327),
            new("Back", 1, 15, 352),
            new("Back", 12, 19, 175),
            new("Back", 12, 20, 401),
            new("Back", 13, 14, 177),
            new("Back", 13, 15, 226),
            new("Back", 13, 19, 225),
            new("Back", 13, 20, 225),
            new("Back", 14, 14, 203),
            new("Back", 14, 15, 228),
            new("Back", 14, 19, 227),
            new("Back", 14, 20, 560),
            new("Back", 15, 19, 228),
            new("Back", 15, 20, 228),
            new("Back", 16, 13, 175),
            new("Back", 23, 0, 380),
            new("Back", 23, 1, 380),
            new("Back", 23, 2, 380),
            new("Back", 23, 3, 353),
            new("Back", 23, 4, 352),
            new("Back", 23, 5, 377),
            new("Back", 24, 10, 200),
            new("Back", 24, 11, 225),
            new("Back", 24, 12, 225),
            new("Back", 25, 10, 201),
            new("Back", 25, 11, 226),
            new("Back", 25, 12, 226),
            new("Back", 26, 10, 201),
            new("Back", 26, 11, 226),
            new("Back", 26, 12, 226),
            new("Back", 27, 0, 150),
            new("Back", 27, 10, 203),
            new("Back", 27, 11, 228),
            new("Back", 27, 12, 228),
            new("Back", 28, 0, 150),
            new("Back", 28, 1, 375),
            new("Back", 29, 0, 375),
            new("Back", 29, 1, 150),
            new("Back", 29, 12, 151),
            new("Back", 30, 0, 276),
            new("Back", 30, 1, 150),
            new("Back", 31, 0, 277),
            new("Back", 31, 1, 150),
            new("Back", 32, 0, 278),
            new("Back", 32, 1, 150),
            new("Back", 33, 0, 376),
            new("Back", 33, 1, 150),
            new("Buildings", 1, 11, 168),
            new("Buildings", 1, 16, 307),
            new("Buildings", 2, 11, 169),
            new("Buildings", 2, 13, 438),
            new("Buildings", 2, 14, 297),
            new("Buildings", 2, 15, 419),
            new("Buildings", 16, 13, 667),
            new("Buildings", 27, 0, 366),
            new("Buildings", 27, 1, 441),
            new("Buildings", 29, 0, 330),
            new("Buildings", 29, 1, 280),
            new("Buildings", 30, 0, 157),
            new("Buildings", 30, 1, 280),
            new("Buildings", 31, 0, 158),
            new("Buildings", 31, 1, 280),
            new("Buildings", 32, 0, 156),
            new("Buildings", 32, 1, 280),
            new("Buildings", 33, 0, 330),
            new("Buildings", 34, 0, 330),
            new("Buildings2", 16, 13, 667),
            new("Buildings2", 29, 1, 330),
            new("Buildings2", 30, 1, 330),
            new("Front", 1, 11, 140),
            new("Front", 2, 11, 140),
            // #82: el paso oeste recorta dos columnas del árbol de Town sobre la valla.
            new("AlwaysFront3", 0, 25, 783, "spring_town"),
            new("AlwaysFront3", 1, 25, 784, "spring_town"),
            new("AlwaysFront3", 0, 26, 815, "spring_town"),
            new("AlwaysFront3", 1, 26, 816, "spring_town"),
        };

        /// <summary>
        /// Repone en <c>AlwaysFront2</c> la copa inferior derecha junto al paso este (<c>x = 33..34, y = 25..26</c>)
        /// que <c>ClearPassageEdgeCanopies</c> limpia cuando el paso este está abierto (en puentes sellados al este
        /// ya permanece presente).
        /// </summary>
        public static IReadOnlyList<BridgeRetouch> EastPassageCanopy { get; } = new BridgeRetouch[]
        {
            new("AlwaysFront2", 33, 25, 19),
            new("AlwaysFront2", 33, 26, 44),
            new("AlwaysFront2", 34, 25, 20),
            new("AlwaysFront2", 34, 26, 45),
        };

        /// <summary>Retoques aplicables a un puente según tenga paso este abierto o sellado.</summary>
        public static IEnumerable<BridgeRetouch> For(bool eastPassageActive) =>
            eastPassageActive ? Common.Concat(EastPassageCanopy) : Common;

        /// <summary>Todos los retoques definidos para mapas puente.</summary>
        public static IEnumerable<BridgeRetouch> All => Common.Concat(EastPassageCanopy);
    }
}
