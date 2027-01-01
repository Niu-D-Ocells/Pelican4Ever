using System;
using System.Collections.Generic;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests;

public class PresenceSnapshotLogicTests
{
    private static PresenceSnapshotDto Build(long localPlayerId) => PresenceSnapshotLogic.Build(
        knownPlayers: new Dictionary<long, string> { [1] = "Host", [2] = "Polvorón", [3] = "Aion", [4] = "Vecina" },
        onlinePlayers: new Dictionary<long, (string, string)>
        {
            [1] = ("Host", "Farm"),
            [2] = ("Polvorón", "Pelican4Ever_Farm_06"),
        },
        residences: new Dictionary<string, DoorAssignment>
        {
            ["Door_06"] = new()
            {
                DoorId = "Door_06",
                FarmSlotId = "Pelican4Ever_Farm_06",
                FarmType = "Forest",
                OwnerId = 2,
                TenantId = 3,
                Policy = AccessPolicy.Friends,
                VisitorsCanEdit = true,
                Friends = new HashSet<long> { 3, 4 },
            },
            ["Door_01"] = new()
            {
                DoorId = "Door_01",
                FarmSlotId = "Pelican4Ever_Farm_01",
                FarmType = "Standard",
                OwnerId = 4,
                Policy = AccessPolicy.Locked,
                VisitorsCanEdit = false,
            },
        },
        hostPlayerId: 1,
        localPlayerId: localPlayerId,
        gameDay: 49,
        timeOfDay: 930,
        generatedAtUtc: DateTimeOffset.UnixEpoch);

    [Fact]
    public void Build_PublishesOnlineResidenceAndRoles()
    {
        PresenceSnapshotDto snapshot = Build(localPlayerId: 2);

        Assert.Equal("pelican-presence-v1", snapshot.SchemaVersion);
        Assert.Equal(4, snapshot.Players.Count);

        PresencePlayerDto owner = snapshot.Players.Find(p => p.PlayerId == 2)!;
        Assert.True(owner.IsOnline);
        Assert.Equal("Pelican4Ever_Farm_06", owner.LocationName);
        Assert.Equal("owner", owner.ResidenceRole);
        Assert.Equal("player", owner.NameSource);

        PresencePlayerDto tenant = snapshot.Players.Find(p => p.PlayerId == 3)!;
        Assert.False(tenant.IsOnline);
        Assert.Equal(string.Empty, tenant.LocationName);
        Assert.Equal("tenant", tenant.ResidenceRole);
        Assert.Equal("Pelican4Ever_Farm_06", tenant.ResidenceSlotId);

        Assert.True(snapshot.Players.Find(p => p.PlayerId == 1)!.IsHost);
    }

    [Fact]
    public void Build_PublishesPolicyAndEffectiveLocalPermissions()
    {
        PresenceSnapshotDto asOwner = Build(localPlayerId: 2);
        PresenceResidenceDto own = asOwner.Residences.Find(r => r.DoorId == "Door_06")!;
        Assert.Equal("Polvorón", own.OwnerName);
        Assert.Equal("Aion", own.TenantName);
        Assert.Equal("Friends", own.Policy);
        Assert.True(own.VisitorsCanEdit);
        Assert.Equal(new long[] { 3, 4 }, own.FriendIds);
        Assert.Equal("owner", own.LocalPlayerRole);
        Assert.True(own.LocalPlayerCanEnter);
        Assert.True(own.LocalPlayerCanEdit);

        PresenceResidenceDto locked = asOwner.Residences.Find(r => r.DoorId == "Door_01")!;
        Assert.Equal("none", locked.LocalPlayerRole);
        Assert.False(locked.LocalPlayerCanEnter);
        Assert.False(locked.LocalPlayerCanEdit);

        // Una amiga de la lista entra y, con VisitorsCanEdit, también edita; sin ser residente.
        PresenceSnapshotDto asFriend = Build(localPlayerId: 4);
        PresenceResidenceDto friends = asFriend.Residences.Find(r => r.DoorId == "Door_06")!;
        Assert.Equal("none", friends.LocalPlayerRole);
        Assert.True(friends.LocalPlayerCanEnter);
        Assert.True(friends.LocalPlayerCanEdit);
    }

    [Fact]
    public void Serialize_ContainsSchemaAndNoSecrets()
    {
        string json = PresenceSnapshotLogic.Serialize(Build(localPlayerId: 2));
        Assert.Contains("\"SchemaVersion\": \"pelican-presence-v1\"", json);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fingerprint", json, StringComparison.OrdinalIgnoreCase);
    }
}
