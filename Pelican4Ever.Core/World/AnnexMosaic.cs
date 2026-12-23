using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Pelican4Ever.Core.World
{
    /// <summary>Desplazamiento de un trozo vanilla: la casilla (x, y) del anexo copia (x + OffsetX, y + OffsetY) de <see cref="Map"/>.</summary>
    public readonly record struct AnnexMosaicSource(string Map, int OffsetX, int OffsetY)
    {
        public string MapAsset => "Maps/" + Map;
    }

    /// <summary>Remate a mano de una casilla. Sin hoja, la capa queda vacía ahí.</summary>
    public readonly record struct AnnexMosaicTile(string Layer, int X, int Y, string? Sheet, int Index);

    /// <summary>
    /// Plano de un anexo (ADR-0009): de qué casilla vanilla sale cada una de las 40×32 y qué tiles se rematan después.
    /// Los planos viven en <c>AnnexMosaics.txt</c>, que escribe <c>tools/TileAdvisor</c> (<c>bake</c>); no se editan a mano.
    /// </summary>
    public sealed class AnnexMosaic
    {
        public const int Width = AnnexValidationLogic.ExpectedWidth;
        public const int Height = AnnexValidationLogic.ExpectedHeight;

        private static readonly Lazy<IReadOnlyDictionary<string, AnnexMosaic>> Catalog = new(LoadEmbedded);

        private readonly AnnexMosaicSource[] cells;

        private AnnexMosaic(AnnexMosaicSource[] cells, IReadOnlyList<AnnexMosaicTile> tiles, IReadOnlyDictionary<string, string> properties)
        {
            this.cells = cells;
            Tiles = tiles;
            Properties = properties;
        }

        public static IReadOnlyDictionary<string, AnnexMosaic> All => Catalog.Value;

        public IReadOnlyList<AnnexMosaicTile> Tiles { get; }

        /// <summary>Propiedades de mapa cuyas coordenadas dependen del plano (p. ej. <c>BrookSounds</c>).</summary>
        public IReadOnlyDictionary<string, string> Properties { get; }

        public IEnumerable<string> SourceMaps => cells.Select(c => c.Map).Distinct(StringComparer.Ordinal);

        public AnnexMosaicSource this[int x, int y] => cells[y * Width + x];

        public static AnnexMosaic For(string templateId, AnnexSide side)
        {
            return All.TryGetValue($"{templateId}_{side}", out AnnexMosaic? mosaic)
                ? mosaic
                : throw new KeyNotFoundException($"No hay plano de anexo para {templateId}_{side}.");
        }

        private static IReadOnlyDictionary<string, AnnexMosaic> LoadEmbedded()
        {
            using Stream stream = typeof(AnnexMosaic).Assembly.GetManifestResourceStream("AnnexMosaics.txt")
                ?? throw new InvalidOperationException("Falta el recurso AnnexMosaics.txt en Pelican4Ever.Core.");
            using var reader = new StreamReader(stream);
            return Parse(reader.ReadToEnd());
        }

        /// <summary>
        /// Formato por líneas: <c>@ Tipo_Lado</c>, <c>s mapa dx dy</c> (origen), <c>r origen*repeticiones ...</c> (fila),
        /// <c>t capa x y [hoja índice]</c> (remate) y <c>p clave valor</c> (propiedad de mapa).
        /// </summary>
        internal static IReadOnlyDictionary<string, AnnexMosaic> Parse(string text)
        {
            var result = new Dictionary<string, AnnexMosaic>(StringComparer.OrdinalIgnoreCase);
            foreach (string block in text.Split('@', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (lines.Length == 0 || lines[0].StartsWith('#'))
                    continue;

                var sources = new List<AnnexMosaicSource>();
                var cells = new List<AnnexMosaicSource>(Width * Height);
                var tiles = new List<AnnexMosaicTile>();
                var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in lines.Skip(1))
                {
                    string[] f = line.Split(' ');
                    switch (f[0])
                    {
                        case "s":
                            sources.Add(new AnnexMosaicSource(f[1], Int(f[2]), Int(f[3])));
                            break;
                        case "r":
                            int before = cells.Count;
                            foreach (string run in f.Skip(1))
                            {
                                string[] pair = run.Split('*');
                                cells.AddRange(Enumerable.Repeat(sources[Int(pair[0])], Int(pair[1])));
                            }

                            if (cells.Count - before != Width)
                                throw new FormatException($"{lines[0]}: fila {before / Width} de {cells.Count - before} casillas.");
                            break;
                        case "t":
                            tiles.Add(new AnnexMosaicTile(f[1], Int(f[2]), Int(f[3]), f.Length > 5 ? f[4] : null, f.Length > 5 ? Int(f[5]) : -1));
                            break;
                        case "p":
                            properties[f[1]] = string.Join(' ', f.Skip(2));
                            break;
                        default:
                            throw new FormatException($"{lines[0]}: línea desconocida '{line}'.");
                    }
                }

                if (cells.Count != Width * Height)
                    throw new FormatException($"{lines[0]}: {cells.Count} casillas en vez de {Width * Height}.");
                result.Add(lines[0], new AnnexMosaic(cells.ToArray(), tiles, properties));
            }

            return result;
        }

        private static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);
    }
}
