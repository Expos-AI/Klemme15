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

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Klemme15.Core;
using Klemme15.Dashboard;
using Klemme15.Data;
using Klemme15.DataImport;
using Klemme15.Protocols;
using Klemme15.Protocols.Simulation;
using Xunit;

namespace Klemme15.Tests;

/// <summary>The command line run as a program, the way an owner or a script runs it.</summary>
public sealed class CommandLineTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("k15-cli").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private (int Code, string Out, string Err) Run(params string[] args) => RunIn("en", args);

    /// <summary>Runs the tool with KLEMME15_LANGUAGE set, so the result doesn't depend on the computer's own language.</summary>
    private (int Code, string Out, string Err) RunIn(string language, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = _dir };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "klemme15.dll"));
        foreach (var a in args) start.ArgumentList.Add(a);
        start.Environment["KLEMME15_HOME"] = _dir;
        start.Environment["KLEMME15_LANGUAGE"] = language;
        // Read as a terminal would show it, whatever code page the test runs under.
        start.StandardOutputEncoding = start.StandardErrorEncoding = language == "en" ? null : OutputEncodingFor(language);
        using var p = Process.Start(start)!;
        p.StandardInput.Close();
        var err = p.StandardError.ReadToEndAsync();
        var text = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(60_000));
        return (p.ExitCode, text, err.Result);
    }

    [Theory]
    [InlineData("clear", "--all", "--demo", "--yes")]
    [InlineData("mileage", "--miles", "--demo")]
    public void A_switch_never_swallows_the_demo_option_after_it(params string[] args)
    {
        // "--all" took "--demo" as its value, so this went to the real car instead of the demo one.
        var r = Run(args);
        Assert.Contains("[demo car]", r.Out);
        Assert.Equal(0, r.Code);
    }

    [Theory]
    [InlineData(2, "scna")]
    [InlineData(2, "scan", "--dmeo")]
    [InlineData(2, "scan", "--port", "--demo")]
    [InlineData(2, "scan", "--demo", "--report")]
    [InlineData(2, "serve", "--demo", "--http", "abc")]
    [InlineData(2, "open")]
    [InlineData(2, "clear", "all", "--demo", "--yes")]
    [InlineData(2, "faults", "--demo", "--module", "NOPE")]
    [InlineData(2, "test", "nope", "--demo")]
    [InlineData(2, "service", "nope", "--demo")]
    [InlineData(1, "open", "missing.k15")]
    [InlineData(1, "diff", "a.k15", "b.k15")]
    [InlineData(1, "sgbd", "missing.prg")]
    [InlineData(1, "db", "install", "missing.tar.gz")]
    [InlineData(1, "scan", "--demo", "--report", "no/such/folder/x.html")]
    public void A_mistake_gives_one_line_and_the_right_exit_code_before_anything_is_sent(int code, params string[] args)
    {
        var r = Run(args);
        Assert.Equal(code, r.Code);
        Assert.StartsWith("error: ", r.Err.Split('\n').Last(l => l.Trim().Length > 0));
        Assert.DoesNotContain("   at ", r.Err);
        if (code == 2) Assert.DoesNotContain("Connecting", r.Out);
    }

    /// <summary>The tool keeps the console's code page for redirected output when that has the letters, and uses UTF-8 otherwise.</summary>
    private static Encoding OutputEncodingFor(string language)
    {
        if (!OperatingSystem.IsWindows()) return Encoding.UTF8;
        var letters = language == "de" ? "äöüÄÖÜß" : "абвгджзиклмнопрстуфхцчшщъьюя";
        var now = Console.OutputEncoding;
        return now.GetString(now.GetBytes(letters)) == letters ? now : Encoding.UTF8;
    }

    [Theory]
    [InlineData("de", "Aufruf: klemme15", "Fehler: Unbekannter Befehl 'scna'", "[Demo-Auto]")]
    [InlineData("bg", "Употреба: klemme15", "грешка: Непозната команда 'scna'", "[демо кола]")]
    [InlineData("ru", "Использование: klemme15", "ошибка: Неизвестная команда 'scna'", "[демо-автомобиль]")]
    public void The_tool_speaks_the_chosen_language_and_exits_with_the_same_codes(string language, string help, string mistake, string demo)
    {
        Assert.Contains(help, RunIn(language, "help").Out);
        var wrong = RunIn(language, "scna");
        Assert.Equal(2, wrong.Code);
        Assert.Contains(mistake, wrong.Err);
        var mileage = RunIn(language, "mileage", "--odometer", "1000", "--demo");
        Assert.Contains(demo, mileage.Out);
        var english = Run("mileage", "--odometer", "1000", "--demo");
        Assert.Equal(1, english.Code);          // the figures don't add up, and that's found in every language
        Assert.Equal(english.Code, mileage.Code);
        Assert.Equal(english.Out.Split('\n').Length, mileage.Out.Split('\n').Length);
    }

    [Fact]
    public void The_language_option_wins_over_the_variable_and_an_unknown_one_is_refused()
    {
        Assert.Contains("Usage: klemme15", RunIn("de", "help", "--language", "en").Out);
        Assert.Contains("Aufruf: klemme15", RunIn("de", "help", "--language", "de-AT").Out);
        var unknown = Run("scan", "--demo", "--language", "xx");
        Assert.Equal(2, unknown.Code);
        Assert.Contains("Unknown language 'xx'", unknown.Err);
        Assert.DoesNotContain("Connecting", unknown.Out);
    }

    [Fact]
    public void Files_for_other_programs_are_the_same_in_every_language()
    {
        static string[] Names(string json) => System.Text.RegularExpressions.Regex.Matches(json, "\"([A-Za-z]+)\":").Select(m => m.Groups[1].Value)
            .Where(n => n != "EnglishDescription").ToArray();   // only there when the description itself is translated
        Assert.Equal(0, Run("scan", "--demo", "--report", "en.json").Code);
        Assert.Equal(0, RunIn("ru", "scan", "--demo", "--report", "ru.json").Code);
        Assert.Equal(Names(File.ReadAllText(Path.Combine(_dir, "en.json"))), Names(File.ReadAllText(Path.Combine(_dir, "ru.json"))));
    }

    [Theory]
    [InlineData(null, null, "de", "de")]
    [InlineData(null, null, "fr", "en")]
    [InlineData(null, "ru_RU.UTF-8", "de", "ru")]
    [InlineData(null, "fr", "bg", "bg")]
    [InlineData("en", "ru", "de", "en")]
    [InlineData("DE-at", "ru", "en", "de")]
    [InlineData("fr", "ru", "de", null)]
    public void The_language_is_the_option_then_the_variable_then_the_computers(string? option, string? variable, string computer, string? expected) =>
        Assert.Equal(expected, Cli.PickLanguage(option, variable, computer));

    [Fact]
    public void Every_help_text_has_the_same_commands_and_options()
    {
        static List<string> Commands(string help) => help.Split('\n').Select(l => l.TrimEnd())
            .Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, "^ {2}[a-z-]")).Select(l => System.Text.RegularExpressions.Regex.Split(l.Trim(), " {2,}(?!--)| (?=\\p{Lu}|\\p{IsCyrillic})")[0]).ToList();
        static List<string> Options(string help) => System.Text.RegularExpressions.Regex.Matches(help, "--[a-z][a-z0-9-]*").Select(m => m.Value).Distinct().Order().ToList();
        var english = Cli.Help("en");
        Assert.True(Commands(english).Count > 50);
        foreach (var language in Cli.Languages.Skip(1))
        {
            Assert.Equal(Commands(english), Commands(Cli.Help(language)));
            Assert.Equal(Options(english), Options(Cli.Help(language)));
        }
        Assert.All(Cli.Languages.Skip(1), l => Assert.NotEmpty(DbText.TableFor(l)));
    }

    [Fact]
    public void Help_after_a_command_shows_the_help()
    {
        var r = Run("scan", "--help");
        Assert.Equal(0, r.Code);
        Assert.Contains("Usage: klemme15", r.Out);
    }

    [Fact]
    public void Saying_no_to_clearing_isnt_reported_as_done()
    {
        var r = Run("clear", "--demo", "--module", "DME");   // no answer: the input is closed
        Assert.Equal(1, r.Code);
    }

    [Fact]
    public void Clearing_says_what_the_module_holds_when_read_again()
    {
        var r = Run("clear", "--demo", "--module", "DME", "--yes");
        Assert.Equal(0, r.Code);
        Assert.Contains("ead again just now", r.Out);
    }

    [Fact]
    public void A_saved_traffic_log_and_snapshot_carry_no_vin()
    {
        var r = Run("scan", "--demo", "--log", "log.txt", "--snapshot", "car", "--note", "wbavb13586pt12345 rough idle");
        Assert.Equal(0, r.Code);
        var vin = System.Text.RegularExpressions.Regex.Match(r.Out, "VIN ([A-Z0-9]{17})").Groups[1].Value;
        Assert.Equal(17, vin.Length);
        var log = File.ReadAllText(Path.Combine(_dir, "log.txt"));
        Assert.True(log.Length > 1000);
        Assert.DoesNotContain(vin, log);
        Assert.DoesNotContain(string.Join(" ", Encoding.ASCII.GetBytes(vin).Select(b => b.ToString("X2"))), log);
        Assert.DoesNotContain("wbavb13586pt12345", SnapshotFile.Read(File.ReadAllBytes(Path.Combine(_dir, "car.k15"))).Manifest.Note);
    }

    [Fact]
    public void A_coding_backup_never_replaces_an_older_file()
    {
        File.WriteAllText(Path.Combine(_dir, "old.json"), "older backup");
        var r = Run("coding", "--demo", "--module", "FRM", "backup", "--out", "old.json");
        Assert.Equal(1, r.Code);
        Assert.Equal("older backup", File.ReadAllText(Path.Combine(_dir, "old.json")));
    }
}

/// <summary>Files people pass around, and what Klemme15 writes about a car.</summary>
public class SharedFileTests
{
    private const string Vin = "WBAVB13586PT12345";
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));

    private static EcuScanResult Module(string id, EcuScanStatus status, string[] faults, bool unread = false) => new()
    {
        Ecu = Db.Modules.First(m => m.Id == id), Status = status, FaultsUnread = unread,
        Faults = faults.Select(c => new Fault { EcuId = id, Code = c, Source = FaultSource.Bmw }).ToList(),
        Identity = status == EcuScanStatus.NoResponse ? null : new EcuIdentity { PartNumber = "7515461" },
    };

    private static CarSnapshot Snap(string? vin, SnapshotManifest? manifest, params EcuScanResult[] ecus) => new()
    {
        Manifest = manifest ?? new SnapshotManifest { Created = DateTimeOffset.Now },
        Scan = new VehicleScanResult { Started = DateTimeOffset.Now, Backend = "test", Vin = vin, Ecus = ecus },
    };

    [Fact]
    public void Text_typed_into_a_snapshot_loses_the_vin_in_small_letters_even_when_the_car_didnt_report_it()
    {
        var file = SnapshotFile.Write(Snap(null, new SnapshotManifest { Created = DateTimeOffset.Now, Note = $"mine is {Vin.ToLowerInvariant()}", ModelName = $"325i {Vin}" }, Module("E9x.DME", EcuScanStatus.Ok, [])));
        var m = SnapshotFile.Read(file).Manifest;
        Assert.Equal("mine is [VIN removed]", m.Note);
        Assert.Equal("325i [VIN removed]", m.ModelName);
    }

    private static byte[] Pack(string scan, string manifest = "")
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(scan)));
        if (manifest.Length == 0) manifest = $$"""{"Format":"klemme15-snapshot","Version":1,"Sections":[{"Name":"scan.json","Sha256":"{{hash}}","Bytes":1}]}""";
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (name, text) in new[] { ("manifest.json", manifest), ("scan.json", scan) })
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(text);
            }
        return ms.ToArray();
    }

    [Theory]
    [InlineData("""{"Started":"2026-01-01T00:00:00Z","Backend":"x","Ecus":null}""")]
    [InlineData("""{"Started":"2026-01-01T00:00:00Z","Backend":"x","Ecus":[null]}""")]
    [InlineData("""{"Started":"2026-01-01T00:00:00Z","Backend":"x","Ecus":[],"CheckControl":null}""")]
    [InlineData("""{"Started":"2026-01-01T00:00:00Z","Backend":"x","Ecus":[{"Ecu":null,"Status":"Ok"}]}""")]
    [InlineData("""{"Started":"2026-01-01T00:00:00Z","Backend":"x","Ecus":[],"Story":{"Events":null,"LastKm":null,"Entries":0}}""")]
    public void A_snapshot_with_holes_is_refused_with_a_message(string scan) =>
        Assert.Throws<SnapshotException>(() => SnapshotFile.Read(Pack(scan)));

    [Fact]
    public void A_snapshot_without_its_list_of_parts_is_refused() =>
        Assert.Throws<SnapshotException>(() => SnapshotFile.Read(Pack("{}", """{"Format":"klemme15-snapshot","Version":1,"Sections":null}""")));

    [Fact]
    public void A_damaged_snapshot_never_crashes()
    {
        var good = SnapshotFile.Write(Snap(Vin, null, Module("E9x.DME", EcuScanStatus.Faults, ["2A82"])));
        var random = new Random(15);
        for (var i = 0; i < 3000; i++)
        {
            var bad = good.ToArray();
            for (var n = random.Next(1, 6); n > 0; n--) bad[random.Next(bad.Length)] = (byte)random.Next(256);
            if (i % 5 == 0) bad = bad[..random.Next(bad.Length)];
            try { SnapshotFile.Read(bad); } catch (SnapshotException) { }
        }
    }

    [Fact]
    public void A_fault_isnt_simply_gone_when_its_module_couldnt_be_read()
    {
        var item = SnapshotDiff.Compare(Snap(null, null, Module("E9x.DSC", EcuScanStatus.Faults, ["5E1A"])), Snap(null, null, Module("E9x.DSC", EcuScanStatus.Ok, [], unread: true)))
            .Items.Single(i => i.Area == "Fault");
        Assert.Contains("isn't proof", item.Detail);
    }

    [Theory]
    [InlineData(true, EcuScanStatus.NoResponse)]
    [InlineData(true, EcuScanStatus.Ok)]
    [InlineData(false, EcuScanStatus.Ok)]
    public void The_history_calls_a_fault_gone_only_when_its_module_was_read(bool unread, EcuScanStatus status)
    {
        VehicleScanResult Scan(int day, EcuScanResult dsc) => new()
            { Started = new DateTimeOffset(2026, 12, day, 12, 0, 0, TimeSpan.Zero), Backend = "test", Vin = Vin, Ecus = [Module("E9x.DME", EcuScanStatus.Ok, []), dsc] };
        var none = new Dictionary<string, double>();
        var trends = HealthTrends.Analyze([
            HealthSnapshot.From(Scan(1, Module("E9x.DSC", EcuScanStatus.Faults, ["5E1A"])), null, null, none)!,
            HealthSnapshot.From(Scan(2, Module("E9x.DSC", status, [], unread)), null, null, none)!]);
        Assert.Equal(!unread, trends.Any(t => t.Title.Contains("Gone", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void A_crash_report_carries_no_vin_and_no_user_name()
    {
        var dir = Directory.CreateTempSubdirectory("k15-crash").FullName;
        try
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var text = File.ReadAllText(CrashReport.Write(new IOException($"Can't open {Path.Combine(home, "Documents", Vin + ".k15log")}"), dir, "1.0")!);
            Assert.DoesNotContain(Vin, text);
            Assert.DoesNotContain(home, text);
            Assert.Contains("IOException", text);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_recording_across_midnight_keeps_running_forward()
    {
        var log = DataLog.Parse("time,rpm\n23:59:59.000,800\n00:00:01.000,810\n00:00:02.000,820\n");
        Assert.Equal([0, 2, 3], log.Times.Select(t => t.TotalSeconds));
    }

    [Fact]
    public void A_recording_saved_again_by_a_german_excel_still_opens()
    {
        var log = DataLog.Parse("\uFEFFtime;Engine speed (rpm);Lambda\r\n0,000;750,5;0,98\r\n0,500;760;1,01\r\n");
        Assert.Equal(2, log.Channels.Count);
        Assert.Equal("rpm", log.Channels[0].Unit);
        Assert.Equal(750.5, log.Channels[0].Samples[0]);
        Assert.Equal(1.01, log.Channels[1].Samples[1]);
        Assert.Equal(0.5, log.Duration.TotalSeconds);
    }

    [Fact]
    public void Numbers_that_arent_numbers_are_left_out_of_a_recording()
    {
        var log = DataLog.Parse("time,rpm\n0,800\nNaN,1\n1e300,2\n1,NaN\n2,Infinity\n3,1e999\n4,900\n");
        Assert.Equal([0, 1, 2, 3, 4], log.Times.Select(t => t.TotalSeconds));
        Assert.Equal([800, null, null, null, 900], log.Channels[0].Samples);
    }

    [Fact]
    public void What_klemme15_writes_reads_back_the_same_on_a_german_computer()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var buffer = new LiveBuffer();
            buffer.Add(DateTimeOffset.UnixEpoch, new Dictionary<string, double?> { ["Engine speed (rpm)"] = 1234.5 });
            buffer.Add(DateTimeOffset.UnixEpoch.AddSeconds(0.25), new Dictionary<string, double?> { ["Engine speed (rpm)"] = -0.125 });
            var log = DataLog.Parse(buffer.ToCsv());
            Assert.Equal([1234.5, -0.125], log.Channels[0].Samples);
            Assert.Equal(0.25, log.Duration.TotalSeconds);
            Assert.Contains("\n0.25,-0.125\n", BaselineContribution.ToCsv(log, "N52B30", "E90", "325i", "1.0"));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void One_recording_in_use_doesnt_hide_the_ones_left_behind()
    {
        var dir = Directory.CreateTempSubdirectory("k15-rec").FullName;
        try
        {
            using (var old = new RecordingAutosave(dir, new DateTime(2026, 1, 1)))
                for (var i = 0; i < 20; i++) old.AppendLine($"{i},800,90,12.5");
            using var other = new RecordingAutosave(dir, new DateTime(2026, 1, 2));   // another window, recording now
            for (var i = 0; i < 20; i++) other.AppendLine($"{i},800,90,12.5");
            Assert.Contains(RecordingAutosave.Leftovers(dir), f => f.Contains("20260101"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Installing_a_file_that_isnt_the_database_keeps_the_tables_that_are_there()
    {
        var dir = Directory.CreateTempSubdirectory("k15-import").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "tables"));
            File.WriteAllText(Path.Combine(dir, "tables", "msv70.json"), "{}");
            var file = Path.Combine(dir, "x.sqlite");
            File.WriteAllText(file, "this is not a database, only some text long enough to look at");
            Assert.Throws<DiagnosticException>(() => FullDatabaseImport.ImportFromFile(file, Db, dir));
            File.WriteAllText(file + ".gz", "not gzip either");
            Assert.Throws<DiagnosticException>(() => FullDatabaseImport.ImportFromFile(file + ".gz", Db, dir));
            Assert.True(File.Exists(Path.Combine(dir, "tables", "msv70.json")));
        }
        finally { Directory.Delete(dir, true); }
    }
}

/// <summary>The headless server on a real socket, with the demo car and a small stand-in for an MQTT broker.</summary>
public class HeadlessServerTests
{
    internal static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; } finally { l.Stop(); }
    }

    internal sealed class Car(double value, params Fault[] faults) : IDiagnosticBackend
    {
        public int FaultReads;
        public string Name => "test";
        public BackendCapabilities Capabilities => BackendCapabilities.LiveData;
        public bool? IgnitionOn => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<string?> ReadVinAsync(CancellationToken ct = default) => Task.FromResult<string?>("WBAVB13586PT12345");
        public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<EcuIdentity?>(null);
        public async Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) { Interlocked.Increment(ref FaultReads); await Task.Delay(200, ct); return faults; }
        public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => throw new InvalidOperationException("never");
        public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) => [new LiveParameter { Id = "rpm", Name = "Engine speed", Unit = "rpm", Source = "x" }];
        public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LiveValue>>([new LiveValue(parameters[0], value, null, DateTimeOffset.Now)]);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    internal static async Task With(Car car, DashboardOptions options, Func<HttpClient, Task> test, IFaultCodeDatabase? codes = null)
    {
        var engine = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides")).FindVehicle("E9x")!.Modules.First(m => m.IsEngine);
        using var stop = new CancellationTokenSource();
        var running = new DashboardServer(car, engine, car.GetLiveParameters(engine), options, codes: codes).RunAsync(stop.Token);
        using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{options.HttpPort}/"), Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            for (var i = 0; ; i++)   // until it has started and read the first value
            {
                try { if (i >= 100 || (await http.GetStringAsync("live.json")).Contains("rpm")) break; await Task.Delay(100); }
                catch (HttpRequestException) when (i < 100) { await Task.Delay(100); }
            }
            await test(http);
        }
        finally { stop.Cancel(); await running.WaitAsync(TimeSpan.FromSeconds(10)); }
    }

    [Fact]
    public async Task Live_values_are_valid_json_even_when_a_value_isnt_a_number_and_other_requests_are_refused() =>
        await With(new Car(double.NaN), new DashboardOptions(FreePort()), async http =>
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync("live.json"));
            Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("values").GetProperty("rpm").GetProperty("value").ValueKind);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await http.PostAsync("faults", new StringContent(""))).StatusCode);
            var page = await http.GetAsync("");
            Assert.Contains("connect-src 'self'", page.Headers.GetValues("Content-Security-Policy").Single());
            foreach (var path in new[] { "", "info", "health", "live.json", "faults", "../../Klemme15/settings.json" })
                Assert.DoesNotContain("WBAVB13586PT12345", await http.GetStringAsync(path));
        });

    [Fact]
    public async Task Many_pages_asking_for_faults_at_once_read_the_car_once()
    {
        var car = new Car(800);
        await With(car, new DashboardOptions(FreePort()), async http =>
        {
            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => http.GetStringAsync("faults")));
            Assert.Equal(1, car.FaultReads);
        });
    }

    [Fact]
    public async Task A_broker_that_isnt_there_doesnt_stop_the_dashboard() =>
        await With(new Car(800), new DashboardOptions(FreePort(), "127.0.0.1", FreePort()), async http =>
            Assert.Contains("800", await http.GetStringAsync("live.json")));
}
