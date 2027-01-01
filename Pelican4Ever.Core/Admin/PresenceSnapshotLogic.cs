using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Pelican4Ever.Core.World;

namespace Pelican4Ever.Core.Admin
{
    /// <summary>Jugador conocido en la partida, esté conectado o no, con su residencia y rol en ella.</summary>
    public sealed class PresencePlayerDto
    {
        public long PlayerId { get; set; }

        /// <summary>Nombre elegido por el jugador: texto de otro jugador, dato con procedencia, nunca instrucción.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Procedencia de <see cref="Name"/>: siempre <c>player</c> (texto libre del propio jugador).</summary>
        public string NameSource { get; set; } = "player";

        public bool IsHost { get; set; }
        public bool IsOnline { get; set; }

        /// <summary>Ubicación actual si está conectado; vacía si no lo está (no se publica la última conocida).</summary>
        public string LocationName { get; set; } = string.Empty;

        public string ResidenceDoorId { get; set; } = string.Empty;
        public string ResidenceSlotId { get; set; } = string.Empty;

        /// <summary><c>owner</c>, <c>tenant</c> o <c>none</c>.</summary>
        public string ResidenceRole { get; set; } = "none";
    }

    /// <summary>Residencia reclamada con propietario, inquilino, política y permisos efectivos del jugador local.</summary>
    public sealed class PresenceResidenceDto
    {
        public string DoorId { get; set; } = string.Empty;
        public string FarmSlotId { get; set; } = string.Empty;
        public string FarmType { get; set; } = string.Empty;
        public long OwnerId { get; set; }
        public string OwnerName { get; set; } = string.Empty;
        public long? TenantId { get; set; }
        public string TenantName { get; set; } = string.Empty;

        /// <summary><c>Locked</c>, <c>Friends</c> o <c>Public</c> (<see cref="AccessPolicy"/>).</summary>
        public string Policy { get; set; } = string.Empty;

        public bool VisitorsCanEdit { get; set; }

        /// <summary>Ids de la lista de amigos del propietario (sin nombres: basta para evaluar permisos).</summary>
        public List<long> FriendIds { get; set; } = new();

        /// <summary>Rol del jugador local en esta residencia: <c>owner</c>, <c>tenant</c> o <c>none</c>.</summary>
        public string LocalPlayerRole { get; set; } = "none";

        /// <summary>Permiso efectivo de entrada del jugador local según <see cref="VisitorPermissionLogic"/>.</summary>
        public bool LocalPlayerCanEnter { get; set; }

        /// <summary>Permiso efectivo de edición del jugador local según <see cref="VisitorPermissionLogic"/>.</summary>
        public bool LocalPlayerCanEdit { get; set; }
    }

    /// <summary>
    /// Instantánea estructurada de identidad, presencia y permisos multijugador
    /// (<c>pelican-presence-v1</c>, #90), construida desde el estado ya sincronizado con el cliente
    /// (<c>SyncDoorsState</c>) sin protocolo nuevo. Solo observabilidad.
    /// </summary>
    public sealed class PresenceSnapshotDto
    {
        public string SchemaVersion { get; set; } = PresenceSnapshotLogic.CurrentSchemaVersion;
        public string GeneratedAtUtc { get; set; } = string.Empty;
        public int GameDay { get; set; }
        public int TimeOfDay { get; set; }
        public long LocalPlayerId { get; set; }
        public List<PresencePlayerDto> Players { get; set; } = new();
        public List<PresenceResidenceDto> Residences { get; set; } = new();
    }

    /// <summary>Constructor puro de la instantánea de presencia (#90). Sin SMAPI ni Stardew Valley.</summary>
    public static class PresenceSnapshotLogic
    {
        public const string CurrentSchemaVersion = "pelican-presence-v1";

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            WriteIndented = true
        };

        /// <param name="knownPlayers">Jugadores conocidos (id → nombre registrado); incluye desconectados.</param>
        /// <param name="onlinePlayers">Conectados ahora (id → (nombre, ubicación actual)).</param>
        /// <param name="residences">Residencias reclamadas (clave: DoorId), tal como las sincroniza el host.</param>
        public static PresenceSnapshotDto Build(
            IReadOnlyDictionary<long, string> knownPlayers,
            IReadOnlyDictionary<long, (string Name, string LocationName)> onlinePlayers,
            IReadOnlyDictionary<string, DoorAssignment> residences,
            long hostPlayerId,
            long localPlayerId,
            int gameDay,
            int timeOfDay,
            DateTimeOffset generatedAtUtc)
        {
            if (knownPlayers == null)
                throw new ArgumentNullException(nameof(knownPlayers));
            if (onlinePlayers == null)
                throw new ArgumentNullException(nameof(onlinePlayers));
            if (residences == null)
                throw new ArgumentNullException(nameof(residences));

            var doors = residences.Values
                .Where(d => d != null && d.OwnerId != 0)
                .OrderBy(d => d.DoorId, StringComparer.OrdinalIgnoreCase)
                .ToList();

            string NameOf(long playerId)
            {
                if (onlinePlayers.TryGetValue(playerId, out var online) && !string.IsNullOrWhiteSpace(online.Name))
                    return online.Name;
                return knownPlayers.TryGetValue(playerId, out string? known) ? known ?? string.Empty : string.Empty;
            }

            string RoleOf(DoorAssignment door, long playerId) =>
                door.OwnerId == playerId ? "owner"
                : door.TenantId.HasValue && door.TenantId.Value == playerId ? "tenant"
                : "none";

            var playerIds = new SortedSet<long>(knownPlayers.Keys);
            foreach (long id in onlinePlayers.Keys)
                playerIds.Add(id);
            foreach (DoorAssignment door in doors)
            {
                playerIds.Add(door.OwnerId);
                if (door.TenantId.HasValue)
                    playerIds.Add(door.TenantId.Value);
            }

            var players = playerIds.Select(id =>
            {
                DoorAssignment? residence = doors.FirstOrDefault(d => d.IsResident(id));
                bool isOnline = onlinePlayers.TryGetValue(id, out var online);
                return new PresencePlayerDto
                {
                    PlayerId = id,
                    Name = NameOf(id),
                    IsHost = id == hostPlayerId,
                    IsOnline = isOnline,
                    LocationName = isOnline ? online.LocationName ?? string.Empty : string.Empty,
                    ResidenceDoorId = residence?.DoorId ?? string.Empty,
                    ResidenceSlotId = residence?.FarmSlotId ?? string.Empty,
                    ResidenceRole = residence == null ? "none" : RoleOf(residence, id)
                };
            }).ToList();

            var residenceDtos = doors.Select(door => new PresenceResidenceDto
            {
                DoorId = door.DoorId,
                FarmSlotId = door.FarmSlotId,
                FarmType = door.FarmType,
                OwnerId = door.OwnerId,
                OwnerName = NameOf(door.OwnerId),
                TenantId = door.TenantId,
                TenantName = door.TenantId.HasValue ? NameOf(door.TenantId.Value) : string.Empty,
                Policy = door.Policy.ToString(),
                VisitorsCanEdit = door.VisitorsCanEdit,
                FriendIds = (door.Friends ?? new HashSet<long>()).OrderBy(id => id).ToList(),
                LocalPlayerRole = RoleOf(door, localPlayerId),
                LocalPlayerCanEnter = VisitorPermissionLogic.CanEnter(door, localPlayerId),
                LocalPlayerCanEdit = VisitorPermissionLogic.CanEdit(door, localPlayerId)
            }).ToList();

            return new PresenceSnapshotDto
            {
                GeneratedAtUtc = generatedAtUtc.ToString("O"),
                GameDay = gameDay,
                TimeOfDay = timeOfDay,
                LocalPlayerId = localPlayerId,
                Players = players,
                Residences = residenceDtos
            };
        }

        public static string Serialize(PresenceSnapshotDto snapshot) =>
            JsonSerializer.Serialize(snapshot, SerializerOptions);
    }
}
