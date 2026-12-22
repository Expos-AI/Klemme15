// Klemme15: open-source BMW diagnostics
// Copyright (C) 2026 Kindric Castro
//
// This program is free software: you can redistribute it and/or modify it under the terms of the GNU General
// Public License as published by the Free Software Foundation, either version 3 of the License, or (at your
// option) any later version. This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// General Public License for more details. You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Net.Sockets;
using Klemme15.Core;
using Klemme15.Core.Coding;
using Klemme15.Dashboard;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>The checks the command line makes before and after something is written to a car, and what it leaves on the disk.</summary>
public class CommandLineSafetyTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));
    private static readonly VehicleFamily E9x = Db.FindVehicle("E9x")!;
    private static readonly EcuDefinition Dsc = E9x.Modules.First(m => m.Id == "E9x.DSC");

    static CommandLineSafetyTests() => Console.SetIn(TextReader.Null);   // a question gets no answer, instead of waiting for one

    /// <summary>A car with a chosen battery voltage and engine speed that counts what's done to it.</summary>
    private sealed class Car : IDiagnosticBackend, IJobRunner
    {
        public double Voltage = 12.6, Rpm;
        public List<string> Jobs { get; } = [];
        public bool KeepsBackground, SilentAfterClearing, Cleared;
        public List<Fault> Stored { get; } = [];
        public string Name => "test";
        public BackendCapabilities Capabilities => BackendCapabilities.Jobs;
        public bool? IgnitionOn => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<string?> ReadVinAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<EcuIdentity?>(new EcuIdentity { PartNumber = "7515645" });
        public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) =>
            Cleared && SilentAfterClearing ? throw new DiagnosticException("no answer") : Task.FromResult<IReadOnlyList<Fault>>(Stored.ToList());
        public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default)
        {
            Cleared = true;
            Stored.RemoveAll(f => f.Code != "5E1A" && !(KeepsBackground && f.IsInfo));
            return KeepsBackground ? throw new BackgroundNotClearedException("The module didn't confirm it. Its fault memory was cleared.") : Task.CompletedTask;
        }
        public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) =>
            [new() { Id = "voltage", Name = "Voltage", Unit = "V", Source = "v" }, new() { Id = "rpm", Name = "Engine speed", Unit = "rpm", Source = "r" }];
        public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LiveValue>>(parameters.Select(p => new LiveValue(p, p.Id == "voltage" ? Voltage : Rpm, null, DateTimeOffset.Now)).ToList());
        public Task<IReadOnlyList<string>> ListJobsAsync(string sgbd, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> RunJobAsync(string sgbd, string job, string arguments, CancellationToken ct = default)
        {
            Jobs.Add(job);
            return Task.FromResult<IReadOnlyList<IReadOnlyDictionary<string, string>>>([]);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static Task<int> Job(Car car, params string[] args) => Cli.Job(car, E9x, Args.Parse(["job", .. args]), real: false, default);

    [Fact]
    public async Task A_job_that_drives_a_part_needs_the_experimental_switch_a_yes_and_a_good_battery()
    {
        var file = Dsc.Sgbd[0];
        var car = new Car();
        Assert.Equal(0, await Job(car, file, "IDENT"));
        Assert.Equal(["IDENT"], car.Jobs);
        Assert.Equal(2, await Job(car, file, "STEUERN_PUMPE"));
        Assert.Equal(1, await Job(car, file, "STEUERN_PUMPE", "--experimental"));              // nobody said yes
        Assert.Equal(2, await Job(car, "NOSUCH", "STEUERN_PUMPE", "--experimental", "--yes"));  // which module is that?
        Assert.Equal(1, await Job(car, file, "FLASH_SCHREIBEN", "--experimental", "--yes"));
        Assert.Equal(1, await Job(new Car { Voltage = 9.5 }, file, "STEUERN_PUMPE", "--experimental", "--yes"));
        Assert.Equal(["IDENT"], car.Jobs);
        Assert.Equal(0, await Job(car, file + ".grp", "STEUERN_PUMPE", "--experimental", "--yes"));
        Assert.Equal(["IDENT", "STEUERN_PUMPE"], car.Jobs);
    }

    private static Fault F(string code, bool info = false) => new() { EcuId = Dsc.Id, Code = code, Source = FaultSource.Bmw, IsInfo = info };

    [Fact]
    public async Task Clearing_claims_only_what_reading_again_shows()
    {
        async Task<Cli.ClearResult> Clear(Car car) => await Cli.ClearAndReadAgain(car, Db, Dsc, default);

        var gone = new Car(); gone.Stored.Add(F("5D90"));
        Assert.Contains("it has no faults", (await Clear(gone)).Text);

        var back = new Car(); back.Stored.AddRange([F("5D90"), F("5E1A")]);
        var result = await Clear(back);
        Assert.Contains("1 fault is there again already", result.Text);
        Assert.Equal("5E1A", result.Left.Single().Code);

        var kept = new Car { KeepsBackground = true }; kept.Stored.AddRange([F("5D90"), F("5D91", info: true)]);
        result = await Clear(kept);
        Assert.Contains("kept 1 background entry", result.Text);
        Assert.Empty(result.Left);

        var silent = new Car { SilentAfterClearing = true }; silent.Stored.Add(F("5D90"));
        result = await Clear(silent);
        Assert.Contains("couldn't be read again", result.Text);
        Assert.DoesNotContain("no faults", result.Text);
    }

    [Fact]
    public async Task A_service_function_doesnt_start_when_the_car_changed_while_the_owner_answered()
    {
        var checks = new ServiceChecks(Ignition: false, EngineOff: true, EngineRunning: false, MinVoltage: 12.0, Stationary: false, Confirm: []);
        Task<string?> Ask(double volts, double? rpm, params string[] confirmed) =>
            Cli.NotReadyAnyMore(checks, confirmed.ToHashSet(), Dsc, null, () => Task.FromResult(new VehicleState(volts, rpm, 0, true)));
        Assert.Null(await Ask(12.6, 0));
        Assert.NotNull(await Ask(12.6, 750));    // the engine was started
        Assert.NotNull(await Ask(11.0, 0));      // the battery dropped
        Assert.NotNull(await Ask(12.6, null));   // can't be measured any more, and nobody confirmed it
    }

    [Fact]
    public void A_backup_is_never_written_over_an_older_one()
    {
        var dir = Directory.CreateTempSubdirectory("k15-backup").FullName;
        try
        {
            var backup = new CodingBackup { ModuleId = "E9x.FRM", ModuleName = "FRM", Taken = DateTimeOffset.Now, Blocks = [new CodingBlock(0x3000, [1, 2, 3])] };
            var first = Cli.SaveBackup(backup, null, dir);
            Assert.NotEqual(first, Cli.SaveBackup(backup, null, dir));
            var named = Path.Combine(dir, "mine.json");
            Assert.Equal(named, Cli.SaveBackup(backup, named, dir));
            Assert.Throws<DiagnosticException>(() => Cli.SaveBackup(backup, named, dir));
            Assert.Equal([1, 2, 3], CodingBackup.FromJson(File.ReadAllText(named)).Blocks.Single().Data);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("localhost:8080", true)]
    [InlineData("192.168.1.20:8080", true)]
    [InlineData("[fe80::1]:8080", true)]
    [InlineData("raspberrypi:8080", true)]
    [InlineData("raspberrypi.local", true)]
    [InlineData("pi.fritz.box:8080", true)]
    [InlineData("car.example.org:8080", true)]
    [InlineData("attacker.example.com:8080", false)]
    [InlineData("192.168.1.20.nip.io", false)]
    [InlineData("local.example.com", false)]
    [InlineData("[evil.com]:8080", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_dashboard_answers_only_to_names_of_the_home_network(string? host, bool allowed) =>
        Assert.Equal(allowed, DashboardServer.IsHomeName(host, ["car.example.org"]));

    [Fact]
    public async Task Publishing_starts_again_after_the_broker_restarts()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var broker = new TcpListener(IPAddress.Loopback, 0);
        broker.Start();
        var web = new TcpListener(IPAddress.Loopback, 0);
        web.Start();
        var webPort = ((IPEndPoint)web.LocalEndpoint).Port;
        web.Stop();
        var car = new Car { Rpm = 800 };
        var engine = E9x.Modules.First(m => m.IsEngine);
        var server = new DashboardServer(car, engine, car.GetLiveParameters(engine), new DashboardOptions(webPort, "127.0.0.1", ((IPEndPoint)broker.LocalEndpoint).Port, IntervalSeconds: 0.2))
            { BrokerRetry = TimeSpan.FromMilliseconds(100) };
        var running = server.RunAsync(stop.Token);
        try
        {
            for (var visit = 0; visit < 2; visit++)   // the second time after the first connection was dropped
            {
                using var client = await broker.AcceptTcpClientAsync(stop.Token);
                var stream = client.GetStream();
                var buffer = new byte[1024];
                Assert.Equal(0x10, buffer[await stream.ReadAsync(buffer, stop.Token) * 0]);   // CONNECT
                await stream.WriteAsync(new byte[] { 0x20, 2, 0, 0 }, stop.Token);
                Assert.True(await stream.ReadAsync(buffer, stop.Token) > 0);
                Assert.Equal(0x30, buffer[0]);   // PUBLISH
            }
        }
        finally { stop.Cancel(); await running.WaitAsync(TimeSpan.FromSeconds(10)); broker.Stop(); }
    }
}

[CollectionDefinition("AppFolder", DisableParallelization = true)]
public class AppFolderCollection;

/// <summary>Alone, because it moves Klemme15's folder for the whole process.</summary>
[Collection("AppFolder")]
public class CommandLineJournalTests
{
    [Fact]
    public async Task A_cut_off_write_leaves_its_advice_and_a_finished_one_leaves_nothing()
    {
        var dir = Directory.CreateTempSubdirectory("k15-cli-journal").FullName;
        AppFolder.Use(dir);
        try
        {
            var op = new RunningOperation { Kind = OperationKind.CodingWrite, Title = "x", ModuleId = "E9x.FRM", ModuleName = "FRM", Started = DateTimeOffset.Now };
            await Cli.Journaled(true, op, () => { Assert.NotNull(Cli.Journal.Pending()); return Task.FromResult(1); }, _ => false, _ => true);
            Assert.Null(Cli.Journal.Pending());
            await Assert.ThrowsAsync<TimeoutException>(() => Cli.Journaled<int>(true, op, () => throw new TimeoutException(), _ => false, ServiceOutcome.IsCutOff));
            Assert.Equal("E9x.FRM", Cli.Journal.Pending()!.ModuleId);
            Cli.Journal.Dismiss();
            await Cli.Journaled(false, op, () => { Assert.Null(Cli.Journal.Pending()); return Task.FromResult(1); }, _ => true, _ => true);   // the demo car
            Assert.Null(Cli.Journal.Pending());
        }
        finally { AppFolder.Use(null!); Directory.Delete(dir, true); }
    }
}
