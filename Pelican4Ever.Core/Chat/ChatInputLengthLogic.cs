using System;
using System.Collections.Generic;

namespace Pelican4Ever.Core.Chat
{
    /// <summary>
    /// Longitud del cuadro donde se escribe el chat. El juego no cuenta caracteres: deja de aceptar texto cuando lo escrito
    /// llena el ancho del cuadro (unas 70 letras). Aquí se decide cuánto se amplía y qué parte se ve cuando ya no cabe.
    /// </summary>
    public static class ChatInputLengthLogic
    {
        /// <summary>
        /// Veces que se amplía el límite del juego. Tres dan unas 200 letras, por debajo de los 280 caracteres a los que se
        /// recortan los mensajes que cruzan a Discord.
        /// </summary>
        public const int LengthMultiplier = 3;

        /// <summary>
        /// Píxeles del cuadro que no se usan para el texto desplazado: el margen izquierdo, el cursor y el botón de emojis.
        /// </summary>
        public const int ReservedWidth = 64;

        /// <summary>Un trozo de lo escrito: un emoji (<see cref="Text"/> nulo) o texto, con su ancho en píxeles.</summary>
        public readonly record struct Segment(string? Text, float Width);

        /// <summary>Dónde empieza lo visible: índice del trozo y, si es texto, del carácter dentro de él.</summary>
        public readonly record struct TailStart(int Segment, int Character);

        /// <summary>Si lo escrito no cabe en el cuadro y hay que mostrar solo el final.</summary>
        public static bool Overflows(float textWidth, int boxWidth) => textWidth > boxWidth - ReservedWidth;

        /// <summary>
        /// Busca el final más largo de lo escrito que cabe en el cuadro, para que se vea siempre lo último que se teclea.
        /// </summary>
        /// <param name="measure">Ancho en píxeles de un texto; no debe decrecer al alargarlo.</param>
        public static TailStart FindVisibleTail(IReadOnlyList<Segment> segments, int boxWidth, Func<string, float> measure)
        {
            float available = boxWidth - ReservedWidth;
            for (int i = segments.Count - 1; i >= 0; i--)
            {
                Segment segment = segments[i];
                if (segment.Width <= available)
                {
                    available -= segment.Width;
                    continue;
                }

                return segment.Text == null
                    ? new TailStart(i + 1, 0)
                    : new TailStart(i, FindFirstVisibleCharacter(segment.Text, available, measure));
            }

            return new TailStart(0, 0);
        }

        private static int FindFirstVisibleCharacter(string text, float available, Func<string, float> measure)
        {
            int low = 0;
            int high = text.Length;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (measure(text.Substring(middle)) <= available)
                    high = middle;
                else
                    low = middle + 1;
            }

            // No empezar por la segunda mitad de un par sustituto.
            return low < text.Length && char.IsLowSurrogate(text[low]) ? low + 1 : low;
        }
    }
}
