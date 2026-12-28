namespace Pelican4Ever.Core.Players
{
    /// <summary>
    /// Reglas puras para guiar a un vecino nuevo que todavía no ha fundado ni compartido una residencia.
    /// </summary>
    public static class OnboardingQuestLogic
    {
        /// <summary>Identificador estable de la misión del diario para fundar una granja.</summary>
        public const string ClaimFarmQuestId = "Pelican4Ever_ClaimFarm";

        /// <summary>Clave de carta en <c>Data/Mail</c> con las instrucciones iniciales para vecinos.</summary>
        public const string WelcomeMailKey = "Pelican4Ever_WelcomeNeighbor";

        public static bool NeedsWelcomeLetter(bool read, bool queued) => !read && !queued;

        /// <summary>
        /// Determina si el jugador local debe recibir el recordatorio persistente (misión del diario y carta)
        /// para fundar su primera granja.
        /// </summary>
        public static bool ShouldOfferOnboarding(
            bool isMainPlayer,
            bool isWorldReady,
            bool hostLayoutSynced,
            bool hasResidence)
        {
            return !isMainPlayer && isWorldReady && hostLayoutSynced && !hasResidence;
        }
    }
}
