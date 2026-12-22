using System.Text.Json;
using Pelican4Ever.Core.Players;
using Pelican4Ever.Core.Quests;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class JojaContractLogicTests
    {
        [Fact]
        public void Catalog_HasSixUniqueStepsAndDoubledRewardMultiplier()
        {
            Assert.Equal(2, JojaContractCatalog.RewardMultiplier);
            Assert.Equal(6, JojaContractCatalog.Steps.Count);
            Assert.Equal(6, JojaContractCatalog.Steps.Select(s => s.StepId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(JojaContractCatalog.Steps, step =>
            {
                Assert.NotEmpty(step.PrimaryMailId);
                Assert.NotEmpty(step.FallbackCcMailId);
                Assert.NotEmpty(step.Requirements);
                Assert.True(step.Rewards.Count > 0 || step.RewardGold > 0);
                Assert.True(step.VanillaProjectCost > 0);
            });
            Assert.NotEmpty(JojaContractCatalog.GrandRewardItems);
            Assert.True(JojaContractCatalog.GrandRewardGold > 0);
            Assert.NotEmpty(JojaContractCatalog.JojaMartCandidateTiles);
            Assert.NotEmpty(JojaContractCatalog.WarehouseCandidateTiles);
        }

        [Fact]
        public void IsProjectUnlockedByMails_EnforcesJojaRouteExclusivityAndCaseInsensitivity()
        {
            var vault = JojaContractCatalog.FindStep("Vault")!;
            var pantry = JojaContractCatalog.FindStep("Pantry")!;
            var theater = JojaContractCatalog.FindStep("MovieTheater")!;

            // Ruta pura CC (sin JojaMember): NO debe desbloquear contratos Joja.
            Assert.False(JojaContractCatalog.IsProjectUnlockedByMails(vault, new[] { "ccVault" }));
            Assert.False(JojaContractCatalog.IsProjectUnlockedByMails(theater, new[] { "ccMovieTheater" }));

            // Fuga del invernadero privado del host en ruta CC (jojaPantry/ccPantry SIN JojaMember): bloqueado.
            Assert.False(JojaContractCatalog.IsProjectUnlockedByMails(pantry, new[] { "jojaPantry", "ccPantry" }));
            Assert.False(JojaContractCatalog.IsProjectUnlockedByMails(vault, new[] { "jojaVault" }));
            Assert.False(JojaContractCatalog.IsProjectUnlockedByMails(vault, new[] { "JojaVault" }));

            // Con JojaMember + correo Joja (incluye variante heredada "JojaVault"): sí desbloquea.
            Assert.True(JojaContractCatalog.IsProjectUnlockedByMails(vault, new[] { "JojaMember", "jojaVault" }));
            Assert.True(JojaContractCatalog.IsProjectUnlockedByMails(vault, new[] { "JojaMember", "JojaVault" }));
            Assert.True(JojaContractCatalog.IsProjectUnlockedByMails(pantry, new[] { "JojaMember", "jojaPantry" }));
            Assert.True(JojaContractCatalog.IsProjectUnlockedByMails(theater, new[] { "ccMovieTheaterJoja" }));

            // JojaMember + cc* equivalente: sí desbloquea.
            Assert.True(JojaContractCatalog.IsProjectUnlockedByMails(vault, new[] { "JojaMember", "ccVault" }));
            Assert.True(JojaContractCatalog.IsProjectUnlockedByMails(theater, new[] { "JojaMember", "ccMovieTheater" }));

            // JojaMember sin el proyecto: sigue bloqueado.
            Assert.False(JojaContractCatalog.IsProjectUnlockedByMails(vault, new[] { "JojaMember" }));
        }

        [Fact]
        public void ValidateAndRecord_BlocksLockedProjectAndUnknownStep()
        {
            var record = new JojaContractRecord();

            var unknown = JojaContractCatalog.ValidateStepClaim("NoSuchStep", 10L, record, isProjectGloballyComplete: true);
            Assert.False(unknown.Success);
            Assert.Equal(JojaContractClaimFailure.UnknownStep, unknown.Failure);

            var locked = JojaContractCatalog.RecordStepCompletion("CraftsRoom", 10L, record, isProjectGloballyComplete: false);
            Assert.False(locked.Success);
            Assert.Equal(JojaContractClaimFailure.ProjectNotCompletedGlobally, locked.Failure);
            Assert.Equal(0, record.TotalStepsCompleted);
            Assert.Equal(0, record.GetStepCounter("CraftsRoom"));
        }

        [Fact]
        public void RecordStepCompletion_IsExactOncePerPlayerAndTracksCounter()
        {
            var p1 = new JojaContractRecord();
            var p2 = new JojaContractRecord();

            var first = JojaContractCatalog.RecordStepCompletion("Pantry", 100L, p1, isProjectGloballyComplete: true);
            Assert.True(first.Success);
            Assert.Equal(1, first.NewStepCount);
            Assert.Equal(1, first.NewTotalCompleted);
            Assert.Equal(1, p1.GetStepCounter("Pantry"));

            var dup = JojaContractCatalog.RecordStepCompletion("Pantry", 100L, p1, isProjectGloballyComplete: true);
            Assert.False(dup.Success);
            Assert.Equal(JojaContractClaimFailure.AlreadyCompleted, dup.Failure);
            Assert.Equal(1, p1.GetStepCounter("Pantry"));

            // Otro jugador conserva su propio estado independiente.
            Assert.Equal(JojaContractStepStatus.Available, JojaContractCatalog.GetStepStatus(JojaContractCatalog.FindStep("Pantry")!, p2, isProjectGloballyComplete: true));
            var p2Claim = JojaContractCatalog.RecordStepCompletion("Pantry", 200L, p2, isProjectGloballyComplete: true);
            Assert.True(p2Claim.Success);
            Assert.NotEqual(first.ReceiptId, p2Claim.ReceiptId);
        }

        [Fact]
        public void GrandReward_UnlocksOnlyAfterAllSixContractsAndClaimsOnce()
        {
            var record = new JojaContractRecord();

            for (int i = 0; i < JojaContractCatalog.Steps.Count - 1; i++)
            {
                Assert.True(JojaContractCatalog.RecordStepCompletion(JojaContractCatalog.Steps[i].StepId, 77L, record, true).Success);
                var premature = JojaContractCatalog.ValidateGrandRewardClaim(77L, record);
                Assert.False(premature.Success);
                Assert.Equal(JojaContractClaimFailure.NotAllStepsCompleted, premature.Failure);
            }

            Assert.True(JojaContractCatalog.RecordStepCompletion(JojaContractCatalog.Steps[^1].StepId, 77L, record, true).Success);
            var grand = JojaContractCatalog.RecordGrandRewardClaim(77L, record);
            Assert.True(grand.Success);
            Assert.True(record.GrandRewardClaimed);
            Assert.Equal(1, record.GetStepCounter(JojaContractCatalog.GrandRewardStepId));

            var grandDup = JojaContractCatalog.RecordGrandRewardClaim(77L, record);
            Assert.False(grandDup.Success);
            Assert.Equal(JojaContractClaimFailure.AlreadyClaimed, grandDup.Failure);
        }

        [Fact]
        public void IsJojaContractAction_MatchesTokenCaseInsensitive()
        {
            Assert.True(JojaContractCatalog.IsJojaContractAction("Pelican4Ever_JojaContract"));
            Assert.True(JojaContractCatalog.IsJojaContractAction("  pelican4ever_jojacontract extra  "));
            Assert.False(JojaContractCatalog.IsJojaContractAction("Pelican4Ever_JunimoEcho"));
            Assert.False(JojaContractCatalog.IsJojaContractAction("JoinJoja"));
            Assert.False(JojaContractCatalog.IsJojaContractAction(null));
        }

        [Fact]
        public void GetCandidateTilesForLocation_SeparatesJojaMartAndWarehouse()
        {
            Assert.Same(JojaContractCatalog.WarehouseCandidateTiles, JojaContractCatalog.GetCandidateTilesForLocation("CommunityCenter"));
            Assert.Same(JojaContractCatalog.JojaMartCandidateTiles, JojaContractCatalog.GetCandidateTilesForLocation("JojaMart"));
            Assert.Empty(JojaContractCatalog.GetCandidateTilesForLocation("Town"));
        }

        [Fact]
        public void ServerWorldState_MigratesV12ToV13AndRoundTripsJojaContracts()
        {
            var legacy = new ServerWorldState
            {
                SchemaVersion = 12,
                Players = new Dictionary<long, PlayerRecord>
                {
                    [55L] = new PlayerRecord { UniqueMultiplayerID = 55L, PlayerName = "MorrisFan", JojaContracts = null! }
                }
            };

            bool migrated = legacy.Migrate();
            Assert.True(migrated);
            Assert.Equal(ServerWorldState.CurrentSchemaVersion, legacy.SchemaVersion);
            Assert.NotNull(legacy.Players[55L].JojaContracts);

            Assert.True(JojaContractCatalog.RecordStepCompletion("BoilerRoom", 55L, legacy.Players[55L].JojaContracts, true).Success);
            string json = JsonSerializer.Serialize(legacy);
            var restored = JsonSerializer.Deserialize<ServerWorldState>(json);

            Assert.NotNull(restored);
            Assert.Equal(1, restored!.Players[55L].JojaContracts.TotalStepsCompleted);
            Assert.Equal(1, restored.Players[55L].JojaContracts.GetStepCounter("BoilerRoom"));
            Assert.Contains(JojaContractCatalog.BuildReceiptId(55L, "BoilerRoom"), restored.Players[55L].JojaContracts.ClaimedRewardReceipts);
        }
    }
}
