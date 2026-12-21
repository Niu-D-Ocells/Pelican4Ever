using System.Linq;
using System.Text.Json;
using Pelican4Ever.Core.Players;
using Pelican4Ever.Core.Quests;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class JunimoEchoLogicTests
    {
        [Fact]
        public void Catalog_HasSixUniqueRoomsWithPositiveDuplicatedRewards()
        {
            Assert.Equal(6, JunimoEchoCatalog.Steps.Count);
            Assert.Equal(6, JunimoEchoCatalog.Steps.Select(s => s.StepId).Distinct().Count());
            Assert.Equal(6, JunimoEchoCatalog.Steps.Select(s => s.AreaNumber).Distinct().Count());
            Assert.All(JunimoEchoCatalog.Steps, step =>
            {
                Assert.NotEmpty(step.Requirements);
                Assert.NotEmpty(step.Rewards);
                Assert.All(step.Requirements, r => Assert.True(r.Amount > 0));
                Assert.All(step.Rewards, r => Assert.True(r.Amount > 0 && r.Amount % JunimoEchoCatalog.RewardMultiplier == 0));
            });
            Assert.All(JunimoEchoCatalog.GrandRewardItems, r => Assert.True(r.Amount % JunimoEchoCatalog.RewardMultiplier == 0));
        }

        [Fact]
        public void StepClaim_RespectsRoomLock_AndDeliversExactlyOncePerPlayerPerStep()
        {
            var p1 = new JunimoEchoRecord();
            var p2 = new JunimoEchoRecord();

            // Sala aún no completada globalmente
            var locked = JunimoEchoCatalog.RecordStepCompletion("Pantry", 100L, p1, isRoomGloballyComplete: false);
            Assert.False(locked.Success);
            Assert.Equal(JunimoEchoClaimFailure.RoomNotCompletedGlobally, locked.Failure);
            Assert.Equal(0, p1.TotalStepsCompleted);

            // Una vez completada globalmente, el jugador 1 reclama una única vez
            var first = JunimoEchoCatalog.RecordStepCompletion("Pantry", 100L, p1, isRoomGloballyComplete: true);
            Assert.True(first.Success);
            Assert.Equal(1, first.NewStepCount);
            Assert.Equal(1, first.NewTotalCompleted);
            Assert.Equal(1, p1.GetStepCounter("Pantry"));

            var duplicate = JunimoEchoCatalog.RecordStepCompletion("Pantry", 100L, p1, isRoomGloballyComplete: true);
            Assert.False(duplicate.Success);
            Assert.Equal(JunimoEchoClaimFailure.AlreadyCompleted, duplicate.Failure);
            Assert.Equal(1, p1.GetStepCounter("Pantry"));

            // El jugador 2 conserva su progreso independiente y puede completarla también
            var otherPlayer = JunimoEchoCatalog.RecordStepCompletion("Pantry", 200L, p2, isRoomGloballyComplete: true);
            Assert.True(otherPlayer.Success);
            Assert.Equal(1, p2.GetStepCounter("Pantry"));
        }

        [Fact]
        public void GrandReward_UnlocksOnlyAtSixOfSix_AndClaimsOnce()
        {
            var record = new JunimoEchoRecord();
            foreach (JunimoEchoStep step in JunimoEchoCatalog.Steps.Take(5))
                Assert.True(JunimoEchoCatalog.RecordStepCompletion(step.StepId, 10L, record, isRoomGloballyComplete: true).Success);

            var tooEarly = JunimoEchoCatalog.RecordGrandRewardClaim(10L, record);
            Assert.False(tooEarly.Success);
            Assert.Equal(JunimoEchoClaimFailure.NotAllStepsCompleted, tooEarly.Failure);

            var sixth = JunimoEchoCatalog.RecordStepCompletion(JunimoEchoCatalog.Steps[5].StepId, 10L, record, isRoomGloballyComplete: true);
            Assert.True(sixth.Success);
            Assert.Equal(6, record.TotalStepsCompleted);

            var grand = JunimoEchoCatalog.RecordGrandRewardClaim(10L, record);
            Assert.True(grand.Success);
            Assert.True(record.GrandRewardClaimed);
            Assert.Equal(1, record.GetStepCounter(JunimoEchoCatalog.GrandRewardStepId));

            var grandTwice = JunimoEchoCatalog.RecordGrandRewardClaim(10L, record);
            Assert.False(grandTwice.Success);
            Assert.Equal(JunimoEchoClaimFailure.AlreadyClaimed, grandTwice.Failure);
        }

        [Fact]
        public void ServerWorldState_V10Migration_InitializesJunimoEchoAndPersistsRoundTrip()
        {
            var state = new ServerWorldState { SchemaVersion = 10 };
            var legacyPlayer = new PlayerRecord { UniqueMultiplayerID = 42L, PlayerName = "Ada", JunimoEcho = null! };
            state.Players[42L] = legacyPlayer;

            Assert.True(state.Migrate());
            Assert.Equal(ServerWorldState.CurrentSchemaVersion, state.SchemaVersion);
            Assert.NotNull(state.Players[42L].JunimoEcho);

            Assert.True(JunimoEchoCatalog.RecordStepCompletion("Vault", 42L, state.Players[42L].JunimoEcho, isRoomGloballyComplete: true).Success);
            string json = JsonSerializer.Serialize(state);
            var restored = JsonSerializer.Deserialize<ServerWorldState>(json)!;

            Assert.Equal(1, restored.Players[42L].JunimoEcho.TotalStepsCompleted);
            Assert.Equal(1, restored.Players[42L].JunimoEcho.GetStepCounter("Vault"));
            Assert.Contains("Vault", restored.Players[42L].JunimoEcho.CompletedSteps);
        }

        [Theory]
        [InlineData("Pelican4Ever_JunimoEcho", true)]
        [InlineData("pelican4ever_junimoecho extra", true)]
        [InlineData("Billboard 1", false)]
        [InlineData(null, false)]
        public void IsJunimoEchoAction_MatchesExactToken(string? action, bool expected)
        {
            Assert.Equal(expected, JunimoEchoCatalog.IsJunimoEchoAction(action));
        }
    }
}
