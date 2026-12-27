using System.Text.RegularExpressions;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.Players;
using Pelican4Ever.Core.Security;
using Pelican4Ever.Core.Time;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests;

public class RemoteCommandsTests
{
    private static string? Validate(string name, params string[] args) =>
        RemoteCommandCatalog.Validate(name, args, out _);

    [Theory]
    [InlineData("p4e_status")]
    [InlineData("p4e_doors")]
    [InlineData("p4e_claim_list")]
    [InlineData("p4e_pair_list")]
    [InlineData("p4e_checkpoint_now")]
    [InlineData("p4e_forage_wave")]
    [InlineData("P4E_STATUS")]        // sin distinguir mayúsculas
    public void AllowedCommandsWithoutArguments_AreAccepted(string name)
    {
        Assert.Null(Validate(name));
    }

    [Theory]
    [InlineData("p4e_rollover_now")]   // adelanta el día
    [InlineData("p4e_safe_restart")]   // tiene su propia ruta con avisos
    [InlineData("p4e_migrate_save")]
    [InlineData("p4e_give_gold")]
    [InlineData("p4e_give_item")]
    [InlineData("p4e_farm_found")]     // comandos de prueba
    [InlineData("p4e_checkpoint_spike")]
    [InlineData("p4e_render")]         // tiene su propia ruta
    [InlineData("help")]
    [InlineData("")]
    [InlineData("../p4e_status")]
    public void CommandsOutsideTheAllowlist_AreRejected(string name)
    {
        string? reason = RemoteCommandCatalog.Validate(name, Array.Empty<string>(), out var spec);

        Assert.NotNull(reason);
        Assert.Null(spec);
    }

    [Fact]
    public void Allowlist_NeverContainsTheDangerousCommands()
    {
        string[] banned = { "p4e_rollover_now", "p4e_safe_restart", "p4e_migrate_save", "p4e_give_gold", "p4e_give_item" };
        Assert.DoesNotContain(RemoteCommandCatalog.Commands, c => banned.Contains(c.Name, StringComparer.OrdinalIgnoreCase));
        Assert.DoesNotContain(RemoteCommandCatalog.Commands, c => c.Name.StartsWith("p4e_farm_", StringComparison.Ordinal));
    }

    [Fact]
    public void ArgumentCount_IsEnforced()
    {
        Assert.NotNull(Validate("p4e_status", "extra"));
        Assert.NotNull(Validate("p4e_claim_reset"));
        Assert.Null(Validate("p4e_claim_reset", "mTx"));
        Assert.NotNull(Validate("p4e_claim_reset", "uno", "dos"));
        Assert.NotNull(Validate("p4e_time"));
        Assert.NotNull(Validate("p4e_time", "set", "14:30", "extra"));
    }

    [Theory]
    [InlineData("mTx", true)]
    [InlineData("-1375562964767351794", true)]
    [InlineData("Pelican4Ever_Farm_02", true)]
    [InlineData("a b", false)]
    [InlineData("x;y", false)]
    [InlineData("$(id)", false)]
    [InlineData("../x", false)]
    [InlineData("", false)]
    public void Arguments_AreRestrictedToASafeAlphabet(string arg, bool valid)
    {
        Assert.Equal(valid, Validate("p4e_claim_reset", arg) == null);
    }

    [Theory]
    [InlineData("Begoña")]
    [InlineData("Íñigo")]
    [InlineData("Güell_2")]
    [InlineData("Çelik")]
    [InlineData("Ольга")]
    [InlineData("小明")]
    [InlineData("ルーシー")]
    public void Arguments_AcceptLettersOfAnyAlphabet(string arg)
    {
        Assert.Null(Validate("p4e_pair_revoke", arg));
        Assert.Null(Validate("p4e_pair_approve", "abcdef012345", arg));
    }

    [Theory]
    [InlineData("Bego ña")]           // espacio
    [InlineData("Bego\u00A0ña")]      // espacio duro
    [InlineData("Bego\u2003ña")]      // espacio largo
    [InlineData("Bego\u3000ña")]      // espacio ideográfico
    [InlineData("Bego\u3164ña")]      // relleno hangul: letra invisible
    [InlineData("Bego\u200Bña")]      // espacio de ancho cero
    [InlineData("Bego\u202Eña")]      // inversión del sentido de lectura
    [InlineData("Begoña\n")]          // salto final: «$» lo aceptaría
    [InlineData("Bego\nña")]
    [InlineData("Bego\rña")]
    [InlineData("Bego\u2028ña")]      // separador de línea
    [InlineData("Bego\tña")]
    [InlineData("Bego\0ña")]
    [InlineData("Bego\u001Bña")]
    [InlineData("Bego\u0085ña")]
    [InlineData("\"Begoña\"")]
    [InlineData("'Begoña'")]
    [InlineData("`Begoña`")]
    [InlineData("«Begoña»")]
    [InlineData("“Begoña”")]
    [InlineData("Begoña\u02BC")]      // apóstrofo modificador: letra que parece comilla
    [InlineData("Begoña;id")]
    [InlineData("Begoña|id")]
    [InlineData("Begoña&id")]
    [InlineData("$Begoña")]
    [InlineData("Begoña/..")]
    [InlineData("Begoña\\")]
    [InlineData("<Begoña>")]
    public void Arguments_RejectSpacesQuotesControlsAndShellCharacters(string arg)
    {
        Assert.NotNull(Validate("p4e_pair_revoke", arg));
    }

    [Fact]
    public void NormalizeArg_TrimsAndComposesAccents()
    {
        Assert.Equal("Begoña", RemoteCommandCatalog.NormalizeArg("  Begon\u0303a "));
        Assert.Equal(string.Empty, RemoteCommandCatalog.NormalizeArg(null));

        // Unicode mal formado: no lanza y Validate lo rechaza.
        string broken = RemoteCommandCatalog.NormalizeArg("a" + (char)0xD800);
        Assert.NotNull(Validate("p4e_pair_revoke", broken));
    }

    [Fact]
    public void AccentedName_PassesValidationAndIsRevoked()
    {
        var state = new ServerWorldState();
        state.Players[7] = new PlayerRecord { UniqueMultiplayerID = 7, PlayerName = "Begoña", OwnerToken = "token-de-prueba" };
        string arg = RemoteCommandCatalog.NormalizeArg("begon\u0303a");

        Assert.Null(Validate("p4e_pair_revoke", arg));
        Assert.True(ClientPairingLogic.Revoke(state, arg, out List<long> affected, out _));
        Assert.Equal(new long[] { 7 }, affected);
    }

    [Fact]
    public void ArgumentLength_IsLimited()
    {
        Assert.Null(Validate("p4e_claim_reset", new string('a', RemoteCommandCatalog.MaxArgLength)));
        Assert.NotNull(Validate("p4e_claim_reset", new string('a', RemoteCommandCatalog.MaxArgLength + 1)));
    }

    [Theory]
    [InlineData("spring", "13", "14", true)]
    [InlineData("WINTER", "1", "28", true)]
    [InlineData("autumn", "13", "14", false)]
    [InlineData("spring", "0", "14", false)]
    [InlineData("spring", "13", "29", false)]
    [InlineData("spring", "trece", "14", false)]
    public void FestivalMove_ValidatesSeasonAndDays(string season, string from, string to, bool valid)
    {
        Assert.Equal(valid, Validate("p4e_festival_move", season, from, to) == null);
    }

    [Theory]
    [InlineData("-2", true)]
    [InlineData("+2", true)]
    [InlineData("2", true)]
    [InlineData("2.5", true)]
    [InlineData("-2.5", true)]
    [InlineData("2h", true)]
    [InlineData("2.5h", true)]
    [InlineData("-2.5h", true)]
    [InlineData("30m", true)]
    [InlineData("-30m", true)]
    [InlineData("2.5m", true)]
    [InlineData("reset", true)]
    [InlineData("RESET", true)]
    [InlineData("abc", false)]
    [InlineData("2x", false)]
    [InlineData("-", false)]
    public void TimeOffset_UsesTheSameGrammarAsTheConsoleCommand(string arg, bool valid)
    {
        Assert.Equal(valid, Validate("p4e_time", arg) == null);
    }

    [Theory]
    [InlineData("14:30", true)]
    [InlineData("09:05", true)]
    [InlineData("23:59", true)]
    [InlineData("14:30:00", true)]
    [InlineData("1430", true)]
    [InlineData("25:00", false)]   // TimeSpan.TryParse no acepta 25 como hora; el comando tampoco
    [InlineData("14:30:99", false)]
    [InlineData("1430x", false)]
    public void TimeSet_UsesTheSameGrammarAsTheConsoleCommand(string value, bool valid)
    {
        Assert.Equal(valid, Validate("p4e_time", "set", value) == null);
        Assert.Equal(valid, Validate("p4e_time", "set=" + value) == null);
    }

    [Fact]
    public void Risks_MatchWhatEachCommandDoes()
    {
        RemoteCommandRisk Risk(string name) => RemoteCommandCatalog.Find(name)!.Risk;

        Assert.Equal(RemoteCommandRisk.Read, Risk("p4e_status"));
        Assert.Equal(RemoteCommandRisk.Read, Risk("p4e_doors"));
        Assert.Equal(RemoteCommandRisk.Read, Risk("p4e_claim_list"));
        Assert.Equal(RemoteCommandRisk.Read, Risk("p4e_pair_list"));
        Assert.Equal(RemoteCommandRisk.Read, Risk("p4e_device_list"));
        Assert.Equal(RemoteCommandRisk.Read, Risk("p4e_probation_status"));
        Assert.Equal(RemoteCommandRisk.Safe, Risk("p4e_checkpoint_now"));
        Assert.Equal(RemoteCommandRisk.Safe, Risk("p4e_probation_admit"));
        Assert.Equal(RemoteCommandRisk.Safe, Risk("p4e_probation_watch"));
        Assert.Equal(RemoteCommandRisk.Safe, Risk("p4e_probation_graduate"));
        Assert.Equal(RemoteCommandRisk.Safe, Risk("p4e_probation_blacklist"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_pair_approve"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_migrate_player"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_device_link"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_device_unlink"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_claim_reset"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_pair_revoke"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_blacklist_remove"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_forage_wave"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_festival_move"));
        Assert.Equal(RemoteCommandRisk.Sensitive, Risk("p4e_time"));
    }

    [Theory]
    [InlineData("p4e_pair_allow", new[] { "Dextrure", "83.44.12.34" })]
    [InlineData("p4e_probation_ticket", new[] { "123456789012345678", "alice" })]
    [InlineData("p4e_probation_approve", new[] { "123456789012345678", "abcdef012345" })]
    [InlineData("p4e_probation_cancel", new[] { "alice" })]
    public void RemovedLegacyPairingCommands_AreRejected(string command, string[] args)
    {
        Assert.Null(RemoteCommandCatalog.Find(command));
        Assert.NotNull(RemoteCommandCatalog.Validate(command, args, out _));
    }

    [Fact]
    public void ConsolidatedProbationAndPairingCommands_ValidateArguments()
    {
        Assert.Null(Validate("p4e_probation_admit", "123456789012345678", "alice_dc", "abcdef012345"));
        Assert.NotNull(Validate("p4e_probation_admit", "123456789012345678", "alice_dc"));

        Assert.Null(Validate("p4e_probation_watch", "abcdef012345"));
        Assert.NotNull(Validate("p4e_probation_watch"));

        Assert.Null(Validate("p4e_pair_approve", "abcdef012345"));
        Assert.Null(Validate("p4e_pair_approve", "abcdef012345", "alice_dc"));
        Assert.NotNull(Validate("p4e_pair_approve"));

        Assert.Null(Validate("p4e_pair_revoke", "alice_dc"));
        Assert.NotNull(Validate("p4e_pair_revoke"));

        Assert.Null(Validate("p4e_device_list", "mTx"));
        Assert.NotNull(Validate("p4e_device_list"));
        Assert.NotNull(Validate("p4e_device_list", "mTx", "extra"));

        Assert.Null(Validate("p4e_device_link", "abcdef012345", "mTx"));
        Assert.NotNull(Validate("p4e_device_link", "abcdef012345"));

        Assert.Null(Validate("p4e_device_unlink", "abcdef012345"));
        Assert.NotNull(Validate("p4e_device_unlink"));
    }

    [Fact]
    public void CommandNames_AreUnique()
    {
        var names = RemoteCommandCatalog.Commands.Select(c => c.Name.ToLowerInvariant()).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void Output_IsCapturedOnlyInsideAScope_AndOnlyForThatThread()
    {
        RemoteCommandOutput.Append("fuera de captura");
        Assert.Empty(RemoteCommandOutput.Snapshot());

        using (RemoteCommandOutput.Begin())
        {
            RemoteCommandOutput.Append("línea 1\nlínea 2\r\n\n  ");
            var otherThread = new Thread(() => RemoteCommandOutput.Append("otro hilo"));
            otherThread.Start();
            otherThread.Join();

            Assert.True(RemoteCommandOutput.IsCapturing);
            Assert.Equal(new[] { "línea 1", "línea 2" }, RemoteCommandOutput.Snapshot());
        }

        Assert.False(RemoteCommandOutput.IsCapturing);
        Assert.Empty(RemoteCommandOutput.Snapshot());
    }

    [Fact]
    public void Output_IsBoundedInLinesAndLength()
    {
        using (RemoteCommandOutput.Begin())
        {
            for (int i = 0; i < 500; i++)
                RemoteCommandOutput.Append(new string('x', 1000));

            var lines = RemoteCommandOutput.Snapshot();

            Assert.Equal(RemoteCommandCatalog.MaxOutputLines, lines.Count);
            Assert.All(lines, l => Assert.True(l.Length <= RemoteCommandCatalog.MaxOutputLineLength + 1));
        }
    }

    [Fact]
    public void Runner_ReportsARejectionAsAFailureWithItsReason()
    {
        bool reachedEnd = false;
        bool unexpected = false;

        bool ok = RemoteCommandRunner.Run(
            () =>
            {
                RemoteCommandOutput.Append("motivo del rechazo");
                RemoteCommandRunner.Reject("motivo del rechazo");
                reachedEnd = true;
            },
            out IReadOnlyList<string> output,
            out string? error,
            _ => unexpected = true);

        Assert.False(ok);
        Assert.Equal("motivo del rechazo", error);
        Assert.Equal(new[] { "motivo del rechazo" }, output);
        Assert.False(reachedEnd);
        Assert.False(unexpected);
        Assert.False(RemoteCommandOutput.IsCapturing);
    }

    [Fact]
    public void Runner_ReportsSuccessAndUnexpectedExceptions()
    {
        Assert.True(RemoteCommandRunner.Run(() => RemoteCommandOutput.Append("hecho"), out var output, out string? error));
        Assert.Null(error);
        Assert.Equal(new[] { "hecho" }, output);

        Exception? seen = null;
        Assert.False(RemoteCommandRunner.Run(() => throw new InvalidOperationException("avería"), out _, out error, ex => seen = ex));
        Assert.Equal("InvalidOperationException: avería", error);
        Assert.IsType<InvalidOperationException>(seen);
        Assert.False(RemoteCommandOutput.IsCapturing);
    }

    [Fact]
    public void Reject_OutsideARemoteExecution_DoesNothing()
    {
        RemoteCommandRunner.Reject("desde la consola de SMAPI");
    }

    /// <summary>Aprobación sin observación ECDSA vigente, por los dos caminos de <c>p4e_pair_approve</c>.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectedApproval_ReturnsAnErrorWithTheReason(bool existingPlayer)
    {
        const string fingerprint = "abcdef012345";
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var state = new ServerWorldState();
        state.Players[7] = new PlayerRecord { UniqueMultiplayerID = 7, PlayerName = "Begoña" };
        var expired = new[]
        {
            new UnpairedHandshakeObservation
            {
                Fingerprint = fingerprint.PadRight(64, '0'),
                PublicKeyBase64 = "AA==",
                RemoteIp = "192.0.2.1",
                ObservedAtUtc = now - ProbationAndBlacklistLogic.UnpairedObservationTtl - TimeSpan.FromSeconds(1)
            }
        };

        bool ok = RemoteCommandRunner.Run(
            () =>
            {
                string message;
                bool applied = existingPlayer
                    ? DeviceMigrationLogic.MigratePlayer(state, fingerprint, "Begoña", now, out _, out _, out message, expired)
                    : DeviceEnrollmentLogic.ApproveObservedDevice(state, fingerprint, "alias", expired, now, out _, out message);
                if (!applied)
                    RemoteCommandRunner.Reject(message);
            },
            out _,
            out string? error);

        Assert.False(ok);
        Assert.Contains(fingerprint, error);
        Assert.Contains(existingPlayer ? "no ha completado el desafío" : "ninguna conexión ECDSA reciente", error);
        Assert.Empty(state.AuthorizedDevices);
    }

    /// <summary>
    /// El proyecto del mod no se puede cargar aquí (depende del juego), así que se vigila su fuente: ningún manejador de
    /// emparejamiento puede escribir un aviso y salir con <c>return</c>, porque la API lo daría por bueno.
    /// </summary>
    [Fact]
    public void PairingHandlers_NeverWarnAndReturnWithoutRejecting()
    {
        string source = File.ReadAllText(Path.Combine(FindRepoRoot(), "Pelican4Ever", "Modules", "ClientSecurityModule.cs"));
        var handlers = Regex.Matches(source, @"\n        private void (OnConsole\w+)\(string command, string\[\] args\)\r?\n        \{(.*?)\n        \}", RegexOptions.Singleline);

        string[] expected =
        {
            "OnConsoleClaimReset", "OnConsolePairApprove", "OnConsoleMigratePlayer",
            "OnConsoleDeviceLink", "OnConsoleDeviceUnlink", "OnConsolePairRevoke"
        };
        Assert.Subset(handlers.Select(m => m.Groups[1].Value).ToHashSet(), expected.ToHashSet());

        foreach (Match handler in handlers)
        {
            string body = handler.Groups[2].Value;
            Assert.False(
                Regex.IsMatch(body, @"LogLevel\.(Warn|Error)\);\s*return;"),
                $"{handler.Groups[1].Value} avisa y sale sin FailCommand: la API devolvería Ok: true.");
            Assert.Contains("FailCommand(", body);
        }
    }

    /// <summary>
    /// Un <c>p4e_time</c> sin confirmar se rechaza con <c>Ok: false</c>, pero la petición queda pendiente: repetirla
    /// dentro de la ventana la aplica, igual que en la consola.
    /// </summary>
    [Fact]
    public void UnconfirmedTime_IsRejected_AndRepeatingItWithinTheWindowApplies()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var gate = new TimeCommandConfirmationGate(() => now);
        int applied = 0;

        bool RunTime(string input, out string? error) => RemoteCommandRunner.Run(
            () =>
            {
                TimeCommandParser.Parsed parsed = TimeCommandParser.ParseWithConfirmation(input, out bool confirmed);
                if (!gate.Evaluate(parsed, confirmed, TimeCommandSafetyContext.Empty).Allowed)
                    RemoteCommandRunner.Reject("falta confirmar");
                applied++;
            },
            out _,
            out error);

        Assert.False(RunTime("+2", out string? error));
        Assert.Equal("falta confirmar", error);
        Assert.Equal(0, applied);

        now += TimeSpan.FromSeconds(10);
        Assert.True(RunTime("+2", out error));
        Assert.Null(error);
        Assert.Equal(1, applied);

        Assert.True(RunTime("reset confirmar", out _));
        Assert.Equal(2, applied);
    }

    [Fact]
    public void TimeHandler_RejectsWhatItDoesNotApply_OnlyFromTheConsoleCommand()
    {
        string source = ReadModule("RealTimeClockModule.cs");

        Assert.Matches(@"LogLevel\.Warn\);\s*RemoteCommandRunner\.Reject\(message\);\s*\z", MethodBody(source, "OnConsoleTime"));
        // AdjustTime también lo usa el chat (/time), que muestra el mensaje y no debe lanzar.
        Assert.Single(Regex.Matches(source, @"RemoteCommandRunner\.Reject\("));
    }

    [Fact]
    public void CheckpointHandler_NeverWarnsAndReturnsWithoutRejecting()
    {
        string source = ReadModule("CheckpointModule.cs");
        string body = MethodBody(source, "RequestManual");

        Assert.DoesNotContain("Monitor.Log(", body);
        Assert.Equal(3, Regex.Matches(body, @"\breturn;").Count);
        Assert.Equal(3, Regex.Matches(body, @"RejectManual\([^\n]*\);\s*return;").Count);
        Assert.Matches(@"LogLevel\.Warn\);\s*RemoteCommandRunner\.Reject\(reason\);", MethodBody(source, "RejectManual"));
    }

    private static string ReadModule(string file) =>
        File.ReadAllText(Path.Combine(FindRepoRoot(), "Pelican4Ever", "Modules", file)).Replace("\r\n", "\n");

    private static string MethodBody(string source, string method)
    {
        Match match = Regex.Match(source, $@"\n        private void {method}\([^\n]*\)\n        \{{(.*?)\n        \}}", RegexOptions.Singleline);
        Assert.True(match.Success, $"No se encontró {method}.");
        return match.Groups[1].Value;
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Pelican4Ever.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }
}
