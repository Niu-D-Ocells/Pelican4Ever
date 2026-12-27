using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class MailboxTapLogicTests
    {
        // Buzón de Farm_Portal_01: poste en (17, 2), puerta en (18..19, 1).
        private const int MailboxX = 17;
        private const int MailboxY = 2;

        [Theory]
        [InlineData(17.5, 2.5, true)]   // poste
        [InlineData(17.5, 1.5, true)]   // caja, una casilla encima
        [InlineData(16.8, 2.5, true)]   // margen del dedo
        [InlineData(16.5, 2.5, false)]  // casilla vecina
        [InlineData(18.5, 1.5, false)]  // puerta
        [InlineData(17.5, 3.5, false)]  // suelo de delante
        public void IsTapOnMailbox_CubreElDibujoDelBuzon(double tileX, double tileY, bool expected)
        {
            Assert.Equal(expected, MailboxTapLogic.IsTapOnMailbox(tileX * 64, tileY * 64, MailboxX, MailboxY));
        }

        [Fact]
        public void Tick_JuntoAlBuzon_EsperaALevantarElDedoYAbreUnaSolaVez()
        {
            var tap = new MailboxTapLogic();
            tap.Begin(MailboxX, MailboxY);

            Assert.Equal(MailboxTapAction.None, tap.Tick(18, 2, isFingerDown: true, isMoving: false, isMenuOpen: false));
            Assert.True(tap.HoldsWarps);
            Assert.Equal(MailboxTapAction.OpenMenu, tap.Tick(18, 2, isFingerDown: false, isMoving: false, isMenuOpen: false));
            Assert.Equal(MailboxTapAction.None, tap.Tick(18, 2, isFingerDown: false, isMoving: false, isMenuOpen: true));
        }

        [Fact]
        public void Tick_DesdeLejos_RetieneLosWarpsMientrasAndaYAbreAlLlegar()
        {
            var tap = new MailboxTapLogic();
            tap.Begin(MailboxX, MailboxY);

            for (int y = 12; y > 3; y--)
            {
                Assert.Equal(MailboxTapAction.None, tap.Tick(17, y, isFingerDown: false, isMoving: true, isMenuOpen: false));
                Assert.True(tap.HoldsWarps);
            }

            Assert.Equal(MailboxTapAction.OpenMenu, tap.Tick(17, 3, isFingerDown: false, isMoving: true, isMenuOpen: false));
        }

        [Fact]
        public void Tick_ConElMenuAbierto_RetieneLosWarpsHastaPocoDespuesDeCerrarlo()
        {
            var tap = new MailboxTapLogic();
            tap.Begin(MailboxX, MailboxY);
            tap.Tick(18, 2, false, false, false);

            for (int i = 0; i < 2000; i++)
                Assert.Equal(MailboxTapAction.None, tap.Tick(18, 2, false, false, isMenuOpen: true));

            for (int i = 1; i < MailboxTapLogic.MenuCloseGraceTicks; i++)
                Assert.Equal(MailboxTapAction.None, tap.Tick(18, 2, false, false, isMenuOpen: false));

            Assert.True(tap.HoldsWarps);
            Assert.Equal(MailboxTapAction.Release, tap.Tick(18, 2, false, false, isMenuOpen: false));
            Assert.False(tap.HoldsWarps);
        }

        [Fact]
        public void Tick_ParadoLejos_DevuelveLosWarps()
        {
            var tap = new MailboxTapLogic();
            tap.Begin(MailboxX, MailboxY);

            for (int i = 1; i < MailboxTapLogic.MaxIdleTicks; i++)
                Assert.Equal(MailboxTapAction.None, tap.Tick(30, 30, false, isMoving: false, false));

            Assert.Equal(MailboxTapAction.Release, tap.Tick(30, 30, false, isMoving: false, false));
            Assert.False(tap.HoldsWarps);
        }

        [Fact]
        public void Tick_SinLlegarNunca_CaducaAunqueSigaAndando()
        {
            var tap = new MailboxTapLogic();
            tap.Begin(MailboxX, MailboxY);

            for (int i = 1; i < MailboxTapLogic.MaxApproachTicks; i++)
                Assert.Equal(MailboxTapAction.None, tap.Tick(30, 30, false, isMoving: true, false));

            Assert.Equal(MailboxTapAction.Release, tap.Tick(30, 30, false, isMoving: true, false));
        }

        [Fact]
        public void Tick_SiSeAbreOtroMenuPorElCamino_AbandonaElBuzon()
        {
            var tap = new MailboxTapLogic();
            tap.Begin(MailboxX, MailboxY);

            Assert.Equal(MailboxTapAction.Release, tap.Tick(17, 3, false, false, isMenuOpen: true));
            Assert.False(tap.HoldsWarps);
        }

        [Fact]
        public void Cancel_DejaDeRetenerYNoVuelveAAbrir()
        {
            var tap = new MailboxTapLogic();
            tap.Begin(MailboxX, MailboxY);
            tap.Cancel();

            Assert.False(tap.HoldsWarps);
            Assert.Equal(MailboxTapAction.None, tap.Tick(17, 3, false, false, false));
        }
    }
}
