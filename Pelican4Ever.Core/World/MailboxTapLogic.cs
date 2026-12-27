using System;

namespace Pelican4Ever.Core.World
{
    /// <summary>Qué debe hacer el módulo tras un tick de seguimiento del toque sobre un buzón.</summary>
    public enum MailboxTapAction
    {
        /// <summary>Nada que hacer; si hay un toque en curso, los warps siguen retenidos.</summary>
        None,

        /// <summary>El jugador ya está junto al buzón: abrir su menú.</summary>
        OpenMenu,

        /// <summary>El toque ha terminado: devolver los warps a la ubicación.</summary>
        Release
    }

    /// <summary>
    /// Seguimiento de un toque sobre el buzón de una residencia en Android.
    /// <para>
    /// El juego móvil cruza el warp más próximo cuando el toque y el jugador quedan a menos de dos casillas de él, y el
    /// buzón está pegado a la puerta: tocarlo metía al jugador en la granja sin abrir el menú. Desde que se toca el
    /// buzón hasta que se cierra su menú, los warps de la ubicación quedan retenidos (<see cref="HoldsWarps"/>).
    /// </para>
    /// </summary>
    public sealed class MailboxTapLogic
    {
        /// <summary>Lado de una casilla en píxeles del mundo.</summary>
        public const int TileSize = 64;

        /// <summary>Margen alrededor del buzón que también cuenta como toque (un dedo es menos preciso que un ratón).</summary>
        public const int TapMarginPixels = 16;

        /// <summary>Duración máxima del acercamiento (10 s a 60 ticks por segundo).</summary>
        public const int MaxApproachTicks = 600;

        /// <summary>Ticks parado lejos del buzón tras los que se da por perdido el camino.</summary>
        public const int MaxIdleTicks = 45;

        /// <summary>Ticks que se retienen los warps tras cerrar el menú, para que el juego descarte el toque original.</summary>
        public const int MenuCloseGraceTicks = 30;

        private enum Phase
        {
            Idle,
            Approaching,
            MenuShown
        }

        private Phase phase = Phase.Idle;
        private int mailboxX;
        private int mailboxY;
        private int approachTicks;
        private int idleTicks;
        private int closedTicks;

        /// <summary>Indica si los warps de la ubicación deben seguir retenidos.</summary>
        public bool HoldsWarps => phase != Phase.Idle;

        /// <summary>
        /// Comprueba si un punto del mundo (en píxeles) cae sobre el dibujo del buzón: el poste en
        /// (<paramref name="mailboxX"/>, <paramref name="mailboxY"/>) y la caja en la casilla de encima.
        /// </summary>
        public static bool IsTapOnMailbox(double pixelX, double pixelY, int mailboxX, int mailboxY)
        {
            double left = (mailboxX * TileSize) - TapMarginPixels;
            double right = ((mailboxX + 1) * TileSize) + TapMarginPixels;
            double top = ((mailboxY - 1) * TileSize) - TapMarginPixels;
            double bottom = ((mailboxY + 1) * TileSize) + TapMarginPixels;
            return pixelX >= left && pixelX < right && pixelY >= top && pixelY < bottom;
        }

        /// <summary>Indica si el jugador está lo bastante cerca del buzón para usarlo.</summary>
        public static bool IsInReach(int playerX, int playerY, int mailboxX, int mailboxY)
        {
            return Math.Abs(playerX - mailboxX) <= 1 && Math.Abs(playerY - mailboxY) <= 1;
        }

        /// <summary>Empieza a seguir un toque sobre el buzón indicado; sustituye al que hubiera en curso.</summary>
        public void Begin(int mailboxTileX, int mailboxTileY)
        {
            phase = Phase.Approaching;
            mailboxX = mailboxTileX;
            mailboxY = mailboxTileY;
            approachTicks = 0;
            idleTicks = 0;
            closedTicks = 0;
        }

        /// <summary>Abandona el toque en curso (otro toque, cambio de mapa o salida al título).</summary>
        public void Cancel()
        {
            phase = Phase.Idle;
        }

        /// <summary>Avanza un tick y devuelve lo que toca hacer.</summary>
        /// <param name="playerX">Casilla X del jugador.</param>
        /// <param name="playerY">Casilla Y del jugador.</param>
        /// <param name="isFingerDown">El dedo sigue en la pantalla. Se espera a que se levante para que el mismo toque no elija una respuesta del menú.</param>
        /// <param name="isMoving">El jugador está andando.</param>
        /// <param name="isMenuOpen">Hay un menú o diálogo abierto.</param>
        public MailboxTapAction Tick(int playerX, int playerY, bool isFingerDown, bool isMoving, bool isMenuOpen)
        {
            switch (phase)
            {
                case Phase.Approaching:
                    // Otro menú se ha adelantado: el toque ya no es para el buzón.
                    if (isMenuOpen)
                        return Finish();

                    if (!isFingerDown && IsInReach(playerX, playerY, mailboxX, mailboxY))
                    {
                        phase = Phase.MenuShown;
                        return MailboxTapAction.OpenMenu;
                    }

                    idleTicks = isMoving || isFingerDown ? 0 : idleTicks + 1;
                    approachTicks++;
                    return idleTicks >= MaxIdleTicks || approachTicks >= MaxApproachTicks
                        ? Finish()
                        : MailboxTapAction.None;

                case Phase.MenuShown:
                    closedTicks = isMenuOpen ? 0 : closedTicks + 1;
                    return closedTicks >= MenuCloseGraceTicks ? Finish() : MailboxTapAction.None;

                default:
                    return MailboxTapAction.None;
            }
        }

        private MailboxTapAction Finish()
        {
            phase = Phase.Idle;
            return MailboxTapAction.Release;
        }
    }
}
