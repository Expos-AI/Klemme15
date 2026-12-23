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

using System.Globalization;
using Klemme15;
using Klemme15.Core;
using Klemme15.Data;
using Klemme15.Serial;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Klemme15.Tests")]

return await Cli.MainAsync(args);

internal static class Cli
{
    private const string Usage = """
        Klemme15 - open-source BMW E-series diagnostics

        Usage: klemme15 <command> [options]

        Commands
          ports                         List serial ports (K+DCAN cables are marked)
          vehicles                      List supported vehicles and their modules
          scan                          Quick test: identify every module and read faults
          open <file.k15>               Show a snapshot someone shared (add --report or --forum to export it)
          diff <before.k15> <after.k15> Compare two snapshots: faults gone, new and unchanged (add --report out.html)
          faults  --module <id>         Read one module's fault memory
          readings --module <id>        Read every status value a module offers (needs --ediabas, or --demo)
                   [--filter lambda] [--job STATUS_X]
          clear   --module <id> [--yes] Clear one module's fault memory and Shadow / Info memory
          clear   --all [--yes]         Clear every module that answers
                                        (each module is read again afterwards, so you see what came straight back)
          test                          List guided tests (fuel trims, VANOS, cylinder roughness)
          test <id>                     Run one: measures while telling you what to do, then explains the result
          service                       List service functions (battery registration, calibrations, tests)
          service <id> [--experimental] Run one, e.g. 'service battery-registration --port COM3 --experimental'
                                        Choices as options: 'service service-reset --item oil', 'service cylinder-cutout --cyl 3'
                                        (checks the car, asks you to confirm each step; --yes skips the questions)
          live    [--pids rpm,coolant]  Stream live engine data (Ctrl+C to stop)
          serve   [--http 8080]         Headless mode: live data as JSON over HTTP (and MQTT)
                  [--mqtt host[:port]]  for a Raspberry Pi, Grafana or a home dashboard
                  [--pids ...] [--interval 1] [--mqtt-topic klemme15] [--mqtt-user u --mqtt-pass p]
                  [--cors]              let web pages from other sites read the values (off by default)
                  [--host name]         another name you open the dashboard by, e.g. car.example.org
          coding --module <id> backup   Save a comfort module's coding to a file (no BMW data needed)
                 [--out file]
          coding --module <id> restore <file> --experimental [--yes]
                                        Put a backup back (each block read back)
          coding --module <id> compare <file>           Show what changed since a backup
          coding --module <id> show --ncs <DATEN> [--trc FSW_PSW.TRC]   Settings by name, from your NCS Expert data
          coding --module <id> set <option> on|off --experimental [--ncs <DATEN> --trc <FSW_PSW.TRC>]
                                        Switch a comfort option (see 'coding options'). Needs either NCS Expert's
                                        reading of this module to verify the map, or a community-verified map for it.
          coding --module <id> export --ncs <DATEN> --trc <FSW_PSW.TRC> [--out f] [--by name]
                                        After verifying, save this module's map to contribute to the shared database
          coding options                List the comfort options
          mileage [--odometer N] [--miles]
                                        Read the mileage every module remembers (read-only) and compare it with
                                        the odometer: catches a wound-back cluster. Every module needs --ediabas.
          discover                      Probe every other address for modules the database doesn't list
          jobs    <sgbd>                List EDIABAS jobs in an SGBD (EDIABAS mode)
          job     <sgbd> <job> [args]   Run an EDIABAS job (EDIABAS mode). A job that writes or drives something needs
                                        --experimental, asks first and checks the battery
          dismiss                       Forget the note about a job that was cut off, once you've dealt with it
          db status                     Show which official BMW fault texts are available
          db download                   Download the optional BMW fault database (bmw-unified-db, ~13 MB)
          db download-full              Also add engine readings without BMW files (~130 MB once, keeps a few MB)
          db install <json.tar.gz>      Install that database from a file you downloaded yourself
          guides [id]                   List the how-to guides, or print one (where modules are, wiring, battery drain...)
          code <module> <code>          Look up what a code means, e.g. 'code E9x.DSC 5E1A --model 325i'
          sgbd <file.prg> [TABLE]       List the tables in one of your BMW files, or print one
          recording <file.k15log>       Show what a session recording holds (add --text for every request and reply)
          capture <file.json>           Check a service capture (saved on the Service page in EDIABAS mode) and print
                                        the recipe that lets the function work without BMW files, if it qualifies
          decode --map <map.json> --recording <file.k15log>
                                        Apply a community reading map to a recording (or to one reply: --reply <hex>)
          mapped --map <map.json> --module <id>
                                        Read a module's values with a community reading map (read-only; pending field validation)
          explore --module <id> [--minutes 15] [--out file.csv]
                                        Find where a module keeps a value, without BMW files: reads every local
                                        identifier it answers during a warm-up and lists the bytes that follow
                                        coolant temperature or engine speed (read-only; D-CAN modules)
          mcp [--lang en|de|bg] [--demo | --port COMx]
                                        Run as a Model Context Protocol (MCP) server over stdio for AI agents

        Options
          --vehicle <id>     E46, E39, E53, E38, E85, E83 beta, E36 beta (K-line) or E9x, E8x, E60, E70, E84, E89 (D-CAN); default E9x
          --model <name>     your car's model, e.g. 318i or 335i (its engine narrows down fault meanings; see 'klemme15 vehicles')
          --port <name>      Cable port, e.g. COM3 or /dev/ttyUSB0
          --demo             Use the built-in virtual car instead of a cable
          --ediabas <dir>    Use your own SGBD files from this folder (Windows build)
          --elm327           The port is an ELM327 adapter (Bluetooth or USB), not a K+DCAN cable;
                             D-CAN cars only, with or without --ediabas
          --ecu <dir>        Read official fault texts from this BMW Ecu folder (any OS; auto-detected on Windows)
          --trust-dsr        Your cable reports ignition on DSR; refuse to run with ignition off
          --report <file>    Save the scan as .html, .md or .json
          --forum            After a scan, print a short summary for a forum post (VIN removed)
          --snapshot <file>  After a scan, save a .k15 snapshot others can open in Klemme15 (VIN removed)
          --note "<text>"    With --snapshot: what's wrong, shown to whoever opens it
          --csv <file>       Log live data to CSV
          --log <file>       Save the raw cable traffic for a bug report (the VIN is removed where it's in one
                             message; skim the file if that matters to you)
          --record <file>    Record the whole session to a .k15log file, to play back later without the car
          --replay <file>    Play a .k15log recording back instead of using a cable (nothing is sent anywhere)
          --speed <n>        With --replay: play n times faster (default 1, the original timing)
          --lang <code>      Output language for database texts: en, de, or bg

        Exit codes
          0 done   1 it didn't work (or the car needs attention)   2 the command was typed wrong or needs an option
          3 a guided test found a problem   130 stopped with Ctrl+C

        Examples
          klemme15 scan --vehicle E9x --port COM3 --report scan.html
          klemme15 live --vehicle E46 --port /dev/ttyUSB0 --pids rpm,coolant,stft1,ltft1
          klemme15 scan --demo --vehicle E9x --model 335i
        """;

    /// <summary>klemme15 recording FILE.k15log [--text]: what a session recording holds.</summary>
    private static int ShowRecording(Args a)
    {
        if (a.Positional.Count == 0) { Console.Error.WriteLine("usage: klemme15 recording <file.k15log> [--text]"); return 2; }
        Klemme15.Protocols.Recording.K15Log log;
        try { log = Klemme15.Protocols.Recording.K15Log.Read(File.ReadAllBytes(a.Positional[0])); }
        catch (Exception e) when (e is DiagnosticException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"error: {e.Message}"); return 1; }
        Console.WriteLine($"Vehicle:   {log.Info.Vehicle} {log.Info.Model}".TrimEnd());
        Console.WriteLine($"Cable:     {log.Info.Cable}");
        Console.WriteLine($"Recorded:  {log.Info.Started:yyyy-MM-dd HH:mm} with Klemme15 {log.Info.App}");
        Console.WriteLine($"Length:    {log.Duration:h\\:mm\\:ss}, {log.Exchanges.Count} requests, {log.Exchanges.Count(e => e.Replies.Count == 0)} without a reply");
        if (!log.Complete) Console.WriteLine("Note:      the file stops mid-record (the recording wasn't closed). Everything before that is here.");
        Console.WriteLine("A recording holds what the car's modules answered, which includes the VIN. Share it only with people you trust.");
        if (a.Has("text")) Console.Write(log.ToText());
        return 0;
    }

    private static IReadOnlyList<ReadingMap>? LoadMaps(Args a)
    {
        if (a.Get("map") is not { } file) { Console.Error.WriteLine("Pass the map file: --map <map.json>"); return null; }
        try { return ReadingMaps.Load(File.ReadAllText(file)); }
        catch (Exception e) when (e is DiagnosticException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"error: {e.Message}"); return null; }
    }

    /// <summary>klemme15 decode --map M.json (--reply HEX | --recording FILE.k15log): applies a reading map without a car.</summary>
    private static int Decode(Args a)
    {
        if (LoadMaps(a) is not { } maps) return 2;
        if (a.Get("reply") is { } hex)
        {
            byte[] reply;
            try { reply = Convert.FromHexString(hex.Replace(" ", "").Replace("-", "")); }
            catch (FormatException) { Console.Error.WriteLine("--reply isn't valid hex."); return 2; }
            var found = 0;
            foreach (var map in maps)
                foreach (var v in ReadingMaps.Decode(map, reply)) { Console.WriteLine($"{map.Module,-10} {ReadingMaps.Format(v)}"); found++; }
            if (found == 0) Console.WriteLine("No map in that file describes this reply.");
            return found > 0 ? 0 : 1;
        }
        if (a.Get("recording") is not { } file) { Console.Error.WriteLine("Pass what to decode: --recording <file.k15log> or --reply <hex>"); return 2; }
        Klemme15.Protocols.Recording.K15Log log;
        try { log = Klemme15.Protocols.Recording.K15Log.Read(File.ReadAllBytes(file)); }
        catch (Exception e) when (e is DiagnosticException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"error: {e.Message}"); return 1; }
        var lines = 0;
        foreach (var exchange in log.Exchanges)
        {
            var asked = Klemme15.Protocols.Framing.KwpFrame.ParseAll(exchange.Request);
            if (asked.Count == 0) continue;
            var answers = Klemme15.Protocols.Framing.KwpFrame.ParseAll(exchange.Replies.SelectMany(r => r.Data).ToArray());
            foreach (var map in maps.Where(m => asked[0].Data.AsSpan().SequenceEqual(m.RequestBytes)))
                foreach (var answer in answers.Where(f => f.Source == asked[0].Target))
                    foreach (var v in ReadingMaps.Decode(map, answer.Data))
                    {
                        Console.WriteLine($"{TimeSpan.FromMicroseconds(exchange.AtMicros):hh\\:mm\\:ss\\.fff}  {map.Module,-10} {ReadingMaps.Format(v)}");
                        lines++;
                    }
        }
        if (lines == 0) Console.WriteLine("The recording has no reply these maps describe.");
        return lines > 0 ? 0 : 1;
    }

    /// <summary>klemme15 mapped --map M.json --module ID: reads a module's values with a community map. Read requests only.</summary>
    private static async Task<int> Mapped(IDiagnosticBackend backend, EcuDefinition ecu, Args a, CancellationToken ct)
    {
        if (LoadMaps(a) is not { } maps) return 2;
        if (backend is not IRawRequests raw) { Console.Error.WriteLine("Reading maps need Klemme15's own connection (not --ediabas)."); return 2; }
        var identity = await backend.IdentifyAsync(ecu, ct);
        var mine = maps.Where(m => m.Module.Equals(ecu.Id, StringComparison.OrdinalIgnoreCase)
                                   || (identity?.Variant is { } variant && m.Module.Equals(variant, StringComparison.OrdinalIgnoreCase))).ToList();
        if (mine.Count == 0)
        {
            Console.Error.WriteLine($"No map in that file is for {ecu.Id}{(identity?.Variant is { } v ? $" ({v})" : "")}. It has: {string.Join(", ", maps.Select(m => m.Module).Distinct())}");
            return 1;
        }
        Console.WriteLine("Community map: these values are only as good as the map. Pending field validation.");
        foreach (var map in mine)
        {
            var reply = await raw.RequestAsync(ecu, map.RequestBytes, ct);
            var values = reply is null ? [] : ReadingMaps.Decode(map, reply);
            if (values.Count == 0) { Console.WriteLine($"  {map.Request}: {(reply is null ? "no reply" : "the module answered " + Convert.ToHexString(reply) + ", which isn't what the map describes")}"); continue; }
            foreach (var value in values) Console.WriteLine($"  {ReadingMaps.Format(value)}");
        }
        return 0;
    }

    /// <summary>
    /// klemme15 explore --module ID: finds where a module keeps values, without BMW files (docs/READING-MAPS.md). Sends
    /// only "21 xx" (read data by local identifier) to the module, and OBD-II reads to the engine for the references.
    /// </summary>
    private static async Task<int> Explore(IDiagnosticBackend backend, VehicleFamily vehicle, EcuDefinition ecu, Args a, CancellationToken ct)
    {
        if (backend is not IRawRequests raw) { Console.Error.WriteLine("Exploring needs Klemme15's own connection (not --ediabas)."); return 2; }
        if (ecu.Protocol != BusProtocol.BmwFast) { Console.Error.WriteLine($"{ecu.Name} isn't a D-CAN (KWP2000) module; exploring works on D-CAN modules only."); return 2; }
        var minutes = Minutes(a);

        Console.WriteLine($"Exploring {ecu.Name}. Only read requests are sent: '21 xx' to the module, OBD-II to the engine.");
        Console.WriteLine("Step 1: which local identifiers does it answer?");
        var answering = new List<byte>();
        Task<byte[]?> Ask(byte[] request) => raw.RequestAsync(ecu, request, ct);
        for (var id = 1; id <= 0xFE && !ct.IsCancellationRequested; id++)
        {
            var reply = await ValueExplorer.AskAsync((byte)id, Ask);
            if (ValueExplorer.IsAnswer((byte)id, reply)) answering.Add((byte)id);
        }
        if (answering.Count == 0)
        {
            Console.WriteLine($"{ecu.Name} answered none. It doesn't read values this way, so a map for it needs other requests.");
            return 1;
        }
        Console.WriteLine($"  It answers {answering.Count}: {string.Join(" ", answering.Select(i => i.ToString("X2")))}");

        var engine = vehicle.Modules.First(x => x.IsEngine);
        var references = backend.GetLiveParameters(engine).Where(p => p.Id is "coolant" or "rpm" or "iat").ToList();
        Console.WriteLine($"Step 2: recording for {minutes:0} minutes. Start the engine cold if you can and let it idle, with a few");
        Console.WriteLine("        revs now and then. Ctrl+C stops early; what's recorded is still analysed.");
        var samples = new List<ExploreSample>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lastNote = -10.0;
        try
        {
            while (clock.Elapsed.TotalMinutes < minutes && !ct.IsCancellationRequested)
            {
                var refs = new Dictionary<string, double>();
                if (references.Count > 0)
                    foreach (var v in await backend.ReadLiveAsync(engine, references, ct))
                        if (v.Value is { } value) refs[v.Parameter.Id] = value;
                var replies = new Dictionary<byte, byte[]>();
                foreach (var id in answering)
                    if (await ValueExplorer.AskAsync(id, Ask) is { } reply && ValueExplorer.IsAnswer(id, reply))
                        replies[id] = reply;
                var seconds = clock.Elapsed.TotalSeconds;
                samples.Add(new ExploreSample(seconds, refs, replies));
                if (seconds - lastNote >= 30)
                {
                    lastNote = seconds;
                    Console.WriteLine($"  {TimeSpan.FromSeconds(seconds):mm\\:ss}  coolant {(refs.TryGetValue("coolant", out var c) ? $"{c:0} °C" : "--")}  engine {(refs.TryGetValue("rpm", out var r) ? $"{r:0} rpm" : "--")}  samples {samples.Count}");
                }
                await Task.Delay(500, ct);
            }
        }
        catch (OperationCanceledException) { }

        var file = a.Get("out") ?? $"explore-{ecu.Id.Replace('.', '-')}-{DateTime.Now:yyyyMMdd-HHmm}.csv";
        File.WriteAllText(file, ValueExplorer.ToCsv(samples));
        Console.WriteLine($"Saved {samples.Count} samples to {file}. It has no VIN, only the module's replies and the reference values.");

        var missed = ValueExplorer.Unanswered(samples, answering.Count);
        if (missed >= 0.05) Console.WriteLine(FormattableString.Invariant($"{missed:P0} of the module's answers are missing even after asking twice. Please say so when you share the file."));

        Console.WriteLine("Step 3: bytes that moved with a reference value");
        var any = false;
        foreach (var reference in new[] { "coolant", "rpm", "iat" })
        {
            var found = ValueExplorer.Analyse(samples, reference);
            if (found.Count == 0) continue;
            any = true;
            Console.WriteLine($"  With {references.FirstOrDefault(p => p.Id == reference)?.Name ?? reference}:");
            foreach (var c in found)
                Console.WriteLine(FormattableString.Invariant($"    {c.Request}  byte {c.Byte}{(c.Bits == 16 ? "-" + (c.Byte + 1) : "")}  r = {c.Correlation:0.000}  raw {c.FirstRaw:0} -> {c.LastRaw:0}  (fits as raw x {c.Factor} {(c.Offset < 0 ? "-" : "+")} {Math.Abs(c.Offset)})"));
        }
        if (!any) Console.WriteLine("  None moved clearly with them. A longer warm-up, or a cold start, gives the values room to move.");
        Console.WriteLine();
        Console.WriteLine("These are candidates, not answers. A byte that follows the coolant may be the oil temperature, an intake or");
        Console.WriteLine("coolant model, or something else that warms up. Confirm one against something you can measure, then");
        Console.WriteLine("write it up as a reading map with what you observed (docs/READING-MAPS.md) and share it.");
        return 0;
    }

    /// <summary>klemme15 capture FILE.json: what a reviewer needs to know about a shared service capture.</summary>
    private static int ReviewCapture(Args a)
    {
        if (a.Positional.Count == 0) { Console.Error.WriteLine("usage: klemme15 capture <file.json>"); return 2; }
        ServiceCapture capture;
        try { capture = ServiceCapture.Load(File.ReadAllText(a.Positional[0])); }
        catch (Exception e) when (e is DiagnosticException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"error: {e.Message}");
            return 2;
        }
        var review = CaptureReviewer.Review(capture);
        foreach (var r in capture.Requests)
            Console.WriteLine($"  {r.Seconds,7:0.00} s  {r.Target} <- {r.Request}  ->  {r.Reply ?? "no answer"}");
        Console.WriteLine();
        foreach (var f in review.Findings) Console.WriteLine($"- {f}");
        if (review.Recipe is { } recipe)
        {
            Console.WriteLine("\nRecipe for tools/service-catalog/build_service.py (add to the function's R(...), then rerun the generator):");
            Console.WriteLine($"  {recipe}");
        }
        return review.Usable ? 0 : 1;
    }

    /// <summary>klemme15 sgbd FILE.prg [TABLE]: lists the tables in a local EDIABAS file, or prints one as TSV.</summary>
    private static int DumpSgbd(Args a)
    {
        if (a.Positional.Count == 0) { Console.Error.WriteLine("usage: klemme15 sgbd <file.prg|file.grp> [TABLE]"); return 2; }
        var f = SgbdFile.Open(a.Positional[0]);
        if (a.Positional.Count == 1)
        {
            foreach (var t in f.TableNames.OrderBy(n => n)) Console.WriteLine($"{t,-32} {f.ReadTable(t)!.Count} rows");
            return 0;
        }
        var rows = f.ReadTable(a.Positional[1]);
        if (rows is null) { Console.Error.WriteLine($"No table {a.Positional[1]} in {f.Name}."); return 1; }
        if (rows.Count == 0) return 0;
        Console.WriteLine(string.Join('\t', rows[0].Keys));
        foreach (var r in rows) Console.WriteLine(string.Join('\t', r.Values));
        return 0;
    }

    /// <summary>The third-party data notice; carries on with --yes, or after "y" at an interactive prompt.</summary>
    private static bool ConfirmThirdPartyData(Args a)
    {
        Console.WriteLine(FaultDataDownload.Notice);
        if (a.Has("yes")) return true;
        if (Console.IsInputRedirected) { Console.Error.WriteLine("Add --yes to download it without asking."); return false; }
        Console.Write("Download it? [y/N] ");
        return Console.ReadLine()?.Trim().StartsWith('y') == true;
    }

    private static async Task<int> Database(VehicleDatabase db, Args a)
    {
        switch (a.Positional.FirstOrDefault() ?? "status")
        {
            case "status":
                Console.WriteLine(OfficialSetup.Apply(db, a.Get("ecu")).Summary);
                Console.WriteLine($"Optional database: {FaultDataDownload.ProjectUrl} (third-party; BMW-derived data, see {FaultDataDownload.LicenseUrl})");
                return 0;
            case "download":
                if (!ConfirmThirdPartyData(a)) return 2;
                Console.WriteLine($"Downloading {FaultDataDownload.AssetName} from {FaultDataDownload.ProjectUrl} ...");
                var last = -1;
                var m = await FaultDataDownload.DownloadAsync(db, progress: new DirectProgress<double>(p =>
                {
                    var pct = (int)(p * 100);
                    if (pct / 10 > last / 10) { last = pct; Console.Error.Write($" {pct}%"); }
                }));
                Console.Error.WriteLine();
                Console.WriteLine($"Installed {m.Variants} module dictionaries ({m.Release ?? "latest"}, sha256 {m.Sha256[..12]}...) in {FaultDataDownload.DefaultFolder}");
                return 0;
            case "install":
                if (a.Positional.Count < 2) { Console.Error.WriteLine("usage: klemme15 db install <json.tar.gz | bmw.sqlite.gz>"); return 2; }
                if (a.Positional[1].Contains(".sqlite", StringComparison.OrdinalIgnoreCase))
                    Console.WriteLine($"Added measurement tables for {Klemme15.DataImport.FullDatabaseImport.ImportFromFile(a.Positional[1], db)} engine computers.");
                else
                    Console.WriteLine($"Installed {FaultDataDownload.InstallFromFile(a.Positional[1], db)} module dictionaries in {FaultDataDownload.DefaultFolder}");
                return 0;
            case "download-full":
            {
                if (!ConfirmThirdPartyData(a)) return 2;
                if (FaultDataDownload.ReadManifest() is null)
                {
                    Console.WriteLine("Downloading the fault database first ...");
                    await FaultDataDownload.DownloadAsync(db);
                }
                Console.WriteLine($"Downloading the full database ({Klemme15.DataImport.FullDatabaseImport.ApproxSize}) to extract engine measurement tables ...");
                var shown = -1;
                var n = await Klemme15.DataImport.FullDatabaseImport.DownloadAsync(db, progress: new DirectProgress<double>(p =>
                {
                    var pct = (int)(p * 100);
                    if (pct / 10 > shown / 10) { shown = pct; Console.Error.Write($" {pct}%"); }
                }));
                Console.Error.WriteLine();
                Console.WriteLine($"Added measurement tables for {n} engine computers; the large download was deleted again.");
                return 0;
            }
            default:
                Console.Error.WriteLine("usage: klemme15 db status|download|install <file>");
                return 2;
        }
    }

    /// <summary>klemme15 code E9x.DSC 5E1A [--model 325i] [--variant dsc_87]</summary>
    private static int LookupCode(VehicleDatabase db, Args a)
    {
        if (a.Positional.Count < 2) { Console.Error.WriteLine("usage: klemme15 code <module id> <code> [--model 325i] [--variant name]"); return 2; }
        var ecu = db.Modules.FirstOrDefault(m => m.Id.Equals(a.Positional[0], StringComparison.OrdinalIgnoreCase));
        if (ecu is null) { Console.Error.WriteLine($"Unknown module {a.Positional[0]}. See 'klemme15 vehicles'."); return 1; }
        var model = a.Get("model") is { } mn ? db.FindModel(mn) ?? db.FindVehicle(ecu.Chassis[0])?.FindModel(mn) : null;
        var identity = a.Get("variant") is { } v ? new EcuIdentity { Variant = v } : null;
        var code = a.Positional[1].ToUpperInvariant();
        var fault = new Fault { EcuId = ecu.Id, Code = code, Source = code.Length == 5 && char.IsLetter(code[0]) ? FaultSource.Obd2 : FaultSource.Bmw };
        var f = db.Describe(fault, ecu, identity, model?.EngineCode);
        Console.WriteLine($"{ecu.Id} {f.Code}: {f.DisplayDescription}");
        if (f.ModuleVariant is not null) Console.WriteLine($"  module variant: {f.ModuleVariant}{(f.VariantConfirmed ? "" : " (most likely; read the car to confirm)")}");
        if (f.OfficialText is not null && f.OfficialText != f.Description) Console.WriteLine($"  BMW text: {f.OfficialText}");
        foreach (var alt in f.Alternatives) Console.WriteLine($"  on other variants: {alt}");
        if (f.Hint is not null) Console.WriteLine($"  tip: {f.Hint}");
        if (db.Guides.For(f, ecu) is { } guide)
        {
            Console.WriteLine($"  troubleshooting: {guide.Title}");
            var n = 0;
            foreach (var step in guide.StepsFor(model?.EngineCode)) Console.WriteLine($"    {++n}. {step.Text}");
            foreach (var src in guide.SourceList) Console.WriteLine($"    guide source: {src}");
        }
        if (f.OfficialSource is not null) Console.WriteLine($"  source: {f.OfficialSource}");
        foreach (var src in f.Sources) Console.WriteLine($"  community source: {src}");
        return 0;
    }

    private static readonly HashSet<string> Commands = new(StringComparer.Ordinal)
    {
        "ports", "vehicles", "scan", "open", "diff", "faults", "readings", "clear", "test", "service", "live", "serve", "coding", "mileage",
        "discover", "jobs", "job", "db", "guides", "code", "sgbd", "recording", "capture", "decode", "mapped", "explore", "dismiss", "mcp",
    };

    /// <summary>Runs a command and turns anything that goes wrong into one line and an exit code, never a stack trace for a typo.</summary>
    public static async Task<int> MainAsync(string[] argv)
    {
        // Keeps Klemme15's own files (backups, the note about a cut-off job) somewhere else, for a service or a test.
        if (Environment.GetEnvironmentVariable("KLEMME15_HOME") is { Length: > 0 } home) AppFolder.Use(Path.GetFullPath(home));
        try { return await RunAsync(argv); }
        catch (UsageException e) { return Fail(e.Message, 2); }
        catch (Exception e) when (e is DiagnosticException or SnapshotException or InvalidDataException or TimeoutException) { return Fail(e.Message); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Fail((e as FileNotFoundException)?.FileName is { } file ? $"There's no file {file}." : e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return Fail(e.Message); }
        catch (System.Net.Http.HttpRequestException e) { return Fail($"The download didn't work: {e.Message}"); }
        catch (OperationCanceledException) { Console.Error.WriteLine("Stopped."); return 130; }
        catch (Exception e)
        {
            Fail("Klemme15 ran into a problem it didn't expect. Please report it with the lines below.");
            Console.Error.WriteLine(e);
            return 1;
        }
        static int Fail(string message, int code = 1) { Console.Error.WriteLine($"error: {message}"); return code; }
    }

    public static async Task<int> RunAsync(string[] argv)
    {
        var a = Args.Parse(argv);
        if (a.Command is null or "help" || a.Has("help"))
        {
            if (a.Command is null && a.Has("version")) { Console.WriteLine($"Klemme15 {typeof(Cli).Assembly.GetName().Version?.ToString(3)}"); return 0; }
            if (a.Command is null && argv.Length > 0 && !a.Has("help")) throw new UsageException("Which command? Run 'klemme15 help' for the list.");
            Console.WriteLine(Usage);
            return 0;
        }
        if (!Commands.Contains(a.Command)) throw new UsageException($"Unknown command '{a.Command}'. Run 'klemme15 help'.");

        if (a.Get("lang") is { } lang)
        {
            if (lang.Trim().ToLowerInvariant() is not ("en" or "de" or "bg"))
                throw new UsageException($"Unknown language '{lang}'. Use en, de, or bg.");
            DbText.Use(lang.Trim().ToLowerInvariant());
        }

        if (a.Command == "mcp")
        {
            var probe = VehicleDatabase.Load();
            a.Check(probe.Service.All.SelectMany(f => f.Inputs).Select(i => i.Id));
            using var mcpCts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; mcpCts.Cancel(); };
            return await Klemme15.CliTools.McpServer.RunStdioAsync(new Klemme15.CliTools.McpDefaults(
                Language: a.Get("lang"),
                Vehicle: a.Get("vehicle"),
                Model: a.Get("model"),
                Port: a.Get("port"),
                Demo: a.Has("demo"),
                EdiabasPath: a.Get("ediabas"),
                Elm327: a.Has("elm327"),
                TrustDsr: a.Has("trust-dsr"),
                EcuFolder: a.Get("ecu"),
                ReplayPath: a.Get("replay")), mcpCts.Token);
        }

        var db = VehicleDatabase.Load();
        foreach (var w in db.LoadWarnings) Console.Error.WriteLine($"warning: {w}");
        a.Check(db.Service.All.SelectMany(f => f.Inputs).Select(i => i.Id));

        switch (a.Command)
        {
            case "dismiss":
                Journal.Dismiss();
                Console.WriteLine("Forgotten.");
                return 0;
            case "ports":
                var ports = PortDiscovery.List();
                if (ports.Count == 0) Console.WriteLine("No serial ports found. Is the cable plugged in and its driver installed?");
                foreach (var p in ports) Console.WriteLine($"{p.Name,-22} {p.Description}{(p.LikelyKDCan ? "   <- likely K+DCAN" : "")}");
                return 0;
            case "open":
                return OpenSnapshot(a);
            case "diff":
                return DiffSnapshots(a);
            case "test" when a.Positional.Count == 0:
                foreach (var t in GuidedTests.All.Concat(db.Chains.Select(c => c.Info))) Console.WriteLine($"  {t.Id,-20} {t.Title}\n                       {t.Requirements}");
                return 0;
            case "service" when a.Positional.Count == 0:
                return ListService(db);
            case "coding" when a.Positional.FirstOrDefault() is "options" or null:
                foreach (var t in Klemme15.Core.Coding.CodingToggles.All)
                    Console.WriteLine($"  {t.Id,-20} [{t.Module}] {t.Title}\n{"",23}{t.Description}");
                return 0;
            case "vehicles":
                foreach (var v in db.Vehicles)
                {
                    Console.WriteLine($"{v.Id,-5} {v.Name} {v.Years}  (cable switch: {v.Cable})");
                    if (v.Note is { } vnote) Console.WriteLine($"      {vnote}");
                    foreach (var m in v.Models)
                        Console.WriteLine($"      model {m.Name,-7} {m.Years,-10} {m.Engine}, {m.Drive}");
                    foreach (var m in v.Modules)
                        Console.WriteLine($"      {m.Id,-12} {m.AddressHex}  {m.Name}{(m.Verified ? "" : "  [unverified]")}");
                }
                return 0;
            case "sgbd":
                return DumpSgbd(a);
            case "recording":
                return ShowRecording(a);
            case "decode":
                return Decode(a);
            case "capture":
                return ReviewCapture(a);
            case "guides":
                if (a.Positional.FirstOrDefault() is not { } gid)
                {
                    foreach (var g in db.Guides.All) Console.WriteLine($"  {g.Id,-22} {g.Title}");
                    return 0;
                }
                if (db.Guides.All.FirstOrDefault(g => g.Id.Equals(gid, StringComparison.OrdinalIgnoreCase)) is not { } guide)
                {
                    Console.Error.WriteLine("Unknown guide. Run 'klemme15 guides'.");
                    return 2;
                }
                Console.WriteLine($"{guide.Title}\n{guide.Summary}\n");
                foreach (var w in guide.Safety) Console.WriteLine($"  ! {w}");
                var number = 0;
                foreach (var step in guide.StepsFor(a.Get("engine"))) Console.WriteLine($"  {++number}. {step.Text}");
                foreach (var src in guide.SourceList) Console.WriteLine($"  source: {src}");
                return 0;
            case "db":
                return await Database(db, a);
        }

        var official = OfficialSetup.Apply(db, a.Get("ecu"));
        if (a.Command is "scan" or "faults" or "code") Console.Error.WriteLine(official.Summary);
        if (a.Command == "code") return LookupCode(db, a);

        Klemme15.Protocols.Recording.K15Log? replay = null;
        if (a.Get("replay") is { } replayFile)
        {
            try { replay = Klemme15.Protocols.Recording.K15Log.Read(File.ReadAllBytes(replayFile)); }
            catch (Exception e) when (e is DiagnosticException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"error: {e.Message}"); return 1; }
            Console.Error.WriteLine($"Playing back a recording of {replay.Duration:h\\:mm\\:ss} ({replay.Exchanges.Count} requests). Nothing is sent to a car.");
        }
        var vehicle = db.FindVehicle(a.Get("vehicle") ?? (replay?.Info.Vehicle is { Length: > 0 } recorded ? recorded : "E9x"));
        if (vehicle is null)
        {
            Console.Error.WriteLine($"Unknown vehicle. Known: {string.Join(", ", db.Vehicles.Select(v => v.Id))}");
            return 2;
        }
        if (vehicle.Note is { } note && !a.Has("demo")) Console.Error.WriteLine($"Beta: {note}");

        var model = (a.Get("model") ?? replay?.Info.Model) is { } wanted
            ? vehicle.FindModel(wanted)
            : a.Has("demo") ? vehicle.FindModel("325i") ?? vehicle.Models.FirstOrDefault()
            : null;   // a real car's model is only known when the owner says so
        if (a.Get("model") is { } asked && model is null)
        {
            Console.Error.WriteLine($"Unknown model '{asked}' for {vehicle.Id}. Known: {string.Join(", ", vehicle.Models.Select(m => m.Name))}");
            return 2;
        }
        if (model is null)
            Console.Error.WriteLine($"No --model given. Klemme15 can say more about a fault when it knows the engine, e.g. --model \"{vehicle.Models.FirstOrDefault()?.Name}\" (see 'klemme15 vehicles').");
        CheckBeforeConnecting(db, vehicle, a);
        IFaultCodeDatabase codes = a.Has("demo") && model is not null ? db.ForDemo(model) : db.ForEngine(model?.EngineCode);

        var settings = new ConnectionSettings
        {
            VehicleId = vehicle.Id,
            ModelId = model?.Id,
            Port = a.Get("port") ?? (a.Has("demo") || replay is not null ? null : PortDiscovery.List().FirstOrDefault(p => p.LikelyKDCan)?.Name),
            Demo = a.Has("demo"),
            EdiabasPath = a.Get("ediabas"),
            Elm327 = a.Has("elm327"),
            TrustDsr = a.Has("trust-dsr"),
            RecordTo = replay is null ? a.Get("record") : null,
            Replay = replay,
            ReplaySpeed = a.Number("speed", 1, 0.01, 1000),
        };
        if (!settings.Demo && settings.Replay is null && settings.Port is null)
        {
            Console.Error.WriteLine("No cable found. Pass --port (see 'klemme15 ports') or try --demo.");
            return 2;
        }

        var log = new TrafficLog();
        using var cts = new CancellationTokenSource();
        // The first Ctrl+C stops tidily. A second one ends Klemme15 at once (when it's waiting for an answer, say), but never
        // while something is being written to the car.
        Console.CancelKeyPress += (_, e) => { e.Cancel = !cts.IsCancellationRequested || _changingTheCar; cts.Cancel(); };

        try
        {
            await using var backend = BackendFactory.Create(settings, vehicle, log, model);
            Console.WriteLine($"Connecting: {vehicle.Id}{(model is null ? "" : " " + model.Name)} via {backend.Name}{(settings.Demo ? " [demo car]" : "")}");
            await backend.ConnectAsync(cts.Token);
            if (backend.IgnitionOn is { } ign) Console.WriteLine($"Ignition: {(ign ? "on" : "OFF")}");
            var real = !settings.Demo && settings.Replay is null;
            if (real) TellAboutCutOffJob();

            return a.Command switch
            {
                "scan" => await Scan(backend, codes, vehicle, a, cts.Token),
                "faults" => await Faults(backend, codes, Module(vehicle, a), cts.Token),
                "readings" => await Readings(backend, db, model, settings.Demo ? new Klemme15.Protocols.Simulation.DemoReadings(model) : backend as IModuleReadings, Module(vehicle, a), a, cts.Token),
                "test" => await GuidedTest(backend, db, vehicle, model, settings.Demo, log, a, cts.Token),
                "service" => await Service(backend, db, vehicle, model, settings.Demo, real, log, a, cts.Token),
                "clear" when a.Has("all") => await ClearAll(backend, codes, vehicle, a.Has("yes"), cts.Token),
                "clear" => await Clear(backend, codes, Module(vehicle, a), a.Has("yes"), cts.Token, vehicle),
                "live" => await Live(backend, vehicle, a, cts.Token),
                "serve" => await Serve(backend, vehicle, log, a, cts.Token, codes),
                "discover" => await Discover(backend, vehicle, cts.Token),
                "mileage" => await Mileage(backend, codes, vehicle, model, settings.Demo ? null : backend as IModuleReadings, a, cts.Token),
                "coding" => await Coding(backend, db, vehicle, settings.Demo, real, log, a, cts.Token),
                "mapped" => await Mapped(backend, Module(vehicle, a), a, cts.Token),
                "explore" => await Explore(backend, vehicle, Module(vehicle, a), a, cts.Token),
                "jobs" => await Jobs(backend, a, cts.Token),
                "job" => await Job(backend, vehicle, a, real, cts.Token),
                _ => throw new UsageException($"Unknown command '{a.Command}'. Run 'klemme15 help'."),
            };
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Stopped.");
            return 130;
        }
        finally
        {
            if (a.Get("log") is { } logFile)
            {
                // People attach this file to public bug reports, so the VIN goes, like in a snapshot's traffic log.
                try
                {
                    File.WriteAllText(logFile, SnapshotFile.Scrub(log.Export(), null));
                    Console.WriteLine($"Traffic log saved to {logFile}. The VIN is removed where it's in one message; skim the file if that matters to you.");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"error: the traffic log couldn't be saved: {e.Message}"); }
            }
        }
    }

    /// <summary>Everything that can be wrong with what was typed is found before anything is sent to the car.</summary>
    private static void CheckBeforeConnecting(VehicleDatabase db, VehicleFamily vehicle, Args a)
    {
        if (a.Command is "faults" or "readings" or "coding" or "mapped" or "explore" || a.Command == "clear" && !a.Has("all")) Module(vehicle, a);
        // "clear all" or "clear DSC" would otherwise clear the engine computer, which is what no --module means.
        if (a.Command == "clear" && a.Positional.Count > 0)
            throw new UsageException($"Clear what? Type 'klemme15 clear --module {a.Positional[0]}' for one module or 'klemme15 clear --all' for every module.");
        if (a.Command == "clear" && a.Has("all") && a.Has("module")) throw new UsageException("Pass --all or --module, not both.");
        _ = (Broker(a), Interval(a), HttpPort(a), Minutes(a), Odometer(a));
        var id = a.Positional.FirstOrDefault();
        if (a.Command == "test" && !GuidedTests.All.Select(t => t.Id).Concat(db.Chains.Select(c => c.Id)).Contains(id, StringComparer.OrdinalIgnoreCase))
            throw new UsageException($"Unknown test '{id}'. See 'klemme15 test'.");
        if (a.Command == "service" && !db.Service.All.Any(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            throw new UsageException($"Unknown service function '{id}'. See 'klemme15 service'.");
        if (a.Command == "job" && a.Positional.Count < 2) throw new UsageException("Usage: klemme15 job <sgbd> <job> [args]");
        if (a.Command == "jobs" && id is null) throw new UsageException("Usage: klemme15 jobs <sgbd>");
    }

    // ---------------------------------------------------------------- jobs that change the car

    private static volatile bool _changingTheCar;

    /// <summary>The same note the app keeps, so either of them can say what to do after a cut-off.</summary>
    internal static OperationJournal Journal => new(AppFolder.In("running-job.json"));

    /// <summary>Runs a job that changes the car, noted on the disk while it runs. <paramref name="cutOff"/> says whether an ending left it half done.</summary>
    internal static async Task<T> Journaled<T>(bool real, RunningOperation op, Func<Task<T>> run, Func<T, bool> cutOff, Func<Exception, bool> cutOffBy)
    {
        var journal = Journal;
        if (real) journal.Begin(op);
        _changingTheCar = true;
        var lost = false;
        try
        {
            var result = await run();
            lost = cutOff(result);
            return result;
        }
        catch (Exception e) when (cutOffBy(e)) { lost = true; throw; }
        finally
        {
            _changingTheCar = false;
            if (real)
            {
                if (lost) { journal.CutOff(); Console.Error.WriteLine(); Console.Error.WriteLine(OperationJournal.Advice(op)); }
                else journal.End();
            }
        }
    }

    private static void TellAboutCutOffJob()
    {
        if (Journal.CutOff() is not { } op) return;
        Console.Error.WriteLine();
        Console.Error.WriteLine($"! {OperationJournal.Headline(op)}, on {op.ModuleName}.");
        Console.Error.WriteLine($"  {OperationJournal.Advice(op)}");
        if (op.Kind == OperationKind.CodingWrite)
            Console.Error.WriteLine($"  On the command line: klemme15 coding --module {op.ModuleId} restore <backup file> --experimental. Backups are in {BackupFolder}.");
        Console.Error.WriteLine("  Dealt with it? Run 'klemme15 dismiss' and this note goes away.");
        Console.Error.WriteLine();
    }

    /// <summary>Where the app keeps its coding backups, so one made here is listed on its Coding page too.</summary>
    private static string BackupFolder => AppFolder.In("coding-backups");

    /// <summary>
    /// Saves a coding backup and returns the file. To <paramref name="to"/> when given (a folder, or a file that doesn't exist
    /// yet), otherwise to <paramref name="folder"/>. An older backup is never replaced.
    /// </summary>
    internal static string SaveBackup(Klemme15.Core.Coding.CodingBackup backup, string? to, string folder)
    {
        if (to is null || Directory.Exists(to)) return backup.Save(to ?? folder);
        if (File.Exists(to)) throw new DiagnosticException($"{to} is already there and may be an older backup, so Klemme15 won't replace it. Nothing was written to the module. Choose another name with --out.");
        try
        {
            SafeFile.Write(to, backup.ToJson(), overwrite: false);
            if (Klemme15.Core.Coding.CodingBackup.FromJson(File.ReadAllText(to)).ToJson() != backup.ToJson()) throw new InvalidDataException("it reads back differently");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new DiagnosticException($"The coding backup couldn't be saved ({e.Message}), so nothing was written to the module.", e);
        }
        return to;
    }

    /// <summary>klemme15 coding --module FRM backup|restore|compare|show|set ...</summary>
    private static async Task<int> Coding(IDiagnosticBackend backend, VehicleDatabase db, VehicleFamily vehicle, bool demo, bool real, TrafficLog log, Args a, CancellationToken ct)
    {
        if (backend is not IRawRequests raw) { Console.Error.WriteLine("Coding needs Klemme15's own connection (not --ediabas)."); return 2; }
        var ecu = Module(vehicle, a);
        if (!Klemme15.Core.Coding.CodingProtocol.IsCodable(ecu))
        {
            Console.Error.WriteLine($"Klemme15 doesn't code {ecu.Name}. Codable: {string.Join(", ", vehicle.Modules.Where(Klemme15.Core.Coding.CodingProtocol.IsCodable).Select(m => m.Id))}");
            return 2;
        }
        var identity = await backend.IdentifyAsync(ecu, ct);
        if (identity is null) { Console.Error.WriteLine($"{ecu.Name} didn't answer. Check the ignition is on and try again."); return 1; }
        Console.WriteLine($"{ecu.Name}: {identity.Summary}");
        if (FrmGuard.IsFootwellModule(ecu)) Console.WriteLine($"  {FrmGuard.Assess(identity).Label}: {FrmGuard.Assess(identity).Advice}");
        var verb = a.Positional.FirstOrDefault() ?? "backup";
        RunningOperation Writing(string title, Klemme15.Core.Coding.CodingBackup before) => new()
        {
            Kind = OperationKind.CodingWrite, Title = title, ModuleId = ecu.Id, ModuleName = ecu.Name, Car = $"{vehicle.Id} {a.Get("model")}".Trim(),
            Started = DateTimeOffset.Now, BackupTaken = before.Taken,
        };
        // Written to, and the original couldn't be put back: the module may be half coded.
        static bool HalfWritten(Klemme15.Core.Coding.CodingResult r) => !r.Success && r.Written.Count > 0 && !r.Restored;
        var progress = new DirectProgress<string>(text => Console.Error.Write($"\r  {text}".PadRight(70)));

        async Task<bool> Guard()
        {
            if (demo) return true;
            // Asked again each time: the cable may be on another car by now.
            if (Klemme15.Core.Coding.CodingProtocol.Changed(ecu, identity, await backend.IdentifyAsync(ecu, ct)) is { } changed) { Console.WriteLine($"Not written: {changed}"); return false; }
            var guard = await WriteGuard.CheckAsync(backend, ecu, identity, WriteKind.Coding, vehicle.Modules.FirstOrDefault(m => m.IsEngine), null, ct);
            if (!guard.Allowed) Console.WriteLine($"Not written: {guard.Reason}");
            return guard.Allowed;
        }

        async Task<Klemme15.Core.Coding.CodingBackup> Backup(string? note, bool useOut = true)
        {
            var blocks = await Klemme15.Core.Coding.CodingProtocol.DiscoverAsync(raw, ecu, progress, ct);
            Console.Error.WriteLine();
            if (blocks.Count == 0) throw new DiagnosticException($"{ecu.Name} didn't return any coding blocks.");
            var b = new Klemme15.Core.Coding.CodingBackup
            {
                ModuleId = ecu.Id, ModuleName = ecu.Name, PartNumber = identity.PartNumber, CodingIndex = identity.CodingIndex,
                Variant = identity.Variant, Taken = DateTimeOffset.Now, Note = note, Blocks = blocks,
            };
            // One you ask for goes where you are. One taken before a change goes with the app's, where the Coding page lists it.
            var file = SaveBackup(b, useOut ? a.Get("out") : null, note is null || !real ? Directory.GetCurrentDirectory() : BackupFolder);
            Console.WriteLine($"Backup of {blocks.Count} blocks saved to {file}");
            return b;
        }

        Klemme15.Core.Coding.NcsModule? LoadMap(IReadOnlyList<Klemme15.Core.Coding.CodingBlock> blocks, IReadOnlyDictionary<string, string>? trace)
        {
            if (a.Get("ncs") is not { } folder) { Console.Error.WriteLine("Pass --ncs <your NCS Expert DATEN folder>."); return null; }
            var lib = Klemme15.Core.Coding.NcsLibrary.Open(folder, vehicle.Id);
            if (lib is null) { Console.Error.WriteLine($"No NCS data for {vehicle.Id} in {folder}."); return null; }
            var candidates = lib.Candidates(Klemme15.Core.Coding.CodingProtocol.ShortName(ecu), identity.CodingIndex, blocks, trace);
            foreach (var c in candidates.Take(3)) Console.WriteLine($"  candidate {c.FileName}: {c.Why}");
            return candidates.Count == 0 ? null : lib.Load(candidates[0].FileName);
        }

        switch (verb)
        {
            case "backup":
                await Backup(null);
                return 0;
            case "restore":
            case "compare":
            {
                if (a.Positional.Count < 2) { Console.Error.WriteLine($"usage: klemme15 coding --module <id> {verb} <backup file>"); return 2; }
                var backup = Klemme15.Core.Coding.CodingBackup.FromJson(File.ReadAllText(a.Positional[1]));
                if (Klemme15.Core.Coding.CodingProtocol.Mismatch(backup, ecu, identity) is { } why) { Console.Error.WriteLine(why); return 1; }
                if (verb == "compare")
                {
                    var now = await Klemme15.Core.Coding.CodingProtocol.ReadBlocksAsync(raw, ecu, backup.Blocks.Select(b => b.Id), progress, ct);
                    Console.Error.WriteLine();
                    var diffs = Klemme15.Core.Coding.CodingProtocol.Compare(backup.Blocks, now);
                    Console.WriteLine(diffs.Count == 0 ? "Identical to the backup." : $"{diffs.Count} byte(s) differ:");
                    foreach (var d in diffs) Console.WriteLine($"  {d}");
                    return 0;
                }
                if (!a.Has("experimental")) { Console.Error.WriteLine("Restoring writes to the module: add --experimental."); return 2; }
                if (!Confirm($"Write the backup from {backup.Taken.LocalDateTime:g} back to {ecu.Name}?", a)) return 1;
                if (!await Guard()) return 1;
                var undo = await Backup("before restoring", useOut: false);
                if (!await Guard()) return 1;   // again, right before writing: reading the backup takes a while
                var written = await Journaled(real, Writing("Restore coding backup", undo), () => Klemme15.Core.Coding.CodingProtocol.RestoreAsync(raw, ecu, backup, identity, progress, ct),
                    _ => false, e => e is DiagnosticException or TimeoutException);
                Console.Error.WriteLine();
                log.Note($"Coding of {ecu.Name} restored: {written} blocks");
                Console.WriteLine(written == 0 ? "Already identical: nothing written." : $"Restored {written} block(s), each read back. Switch the ignition off for 10 s and on again.");
                return 0;
            }
            case "set" when a.Get("ncs") is null && a.Get("trc") is null:
            {
                // No NCS data this run: the only way to write is a shipped community-verified map for this exact module.
                if (a.Positional.Count < 3 || a.Positional[2] is not ("on" or "off")) { Console.Error.WriteLine("usage: klemme15 coding --module <id> set <option> on|off --experimental"); return 2; }
                var toggle = Klemme15.Core.Coding.CodingToggles.All.FirstOrDefault(t => t.Id.Equals(a.Positional[1], StringComparison.OrdinalIgnoreCase));
                if (toggle is null) { Console.Error.WriteLine("Unknown option. See 'klemme15 coding options'."); return 2; }
                if (!toggle.Module.Equals(Klemme15.Core.Coding.CodingProtocol.ShortName(ecu), StringComparison.OrdinalIgnoreCase)) { Console.Error.WriteLine($"'{toggle.Id}' is a {toggle.Module} option, not for {ecu.Name}."); return 2; }
                if (!a.Has("experimental")) { Console.Error.WriteLine("Coding is experimental: add --experimental."); return 2; }
                if (db.VerifiedCoding.For(ecu, identity) is not { } shared || !shared.Toggles.ContainsKey(toggle.Id))
                {
                    Console.Error.WriteLine("No community-verified map for this module is built in. Pass --ncs <DATEN> --trc <FSW_PSW.TRC> to verify it yourself. See docs/CODING.md.");
                    return 1;
                }
                Console.WriteLine($"Using a community-verified map for this module (part {shared.PartNumber}, CI {shared.CodingIndex}).");
                if (!Confirm($"Code {ecu.Name} now? A backup is saved first.", a)) return 1;
                if (!await Guard()) return 1;
                var sbackup = await Backup($"before {toggle.Id} {a.Positional[2]}");
                if (!await Guard()) return 1;   // again, right before writing: reading the backup takes a while
                var sresult = await Journaled(real, Writing(toggle.Title, sbackup),
                    () => Klemme15.Core.Coding.VerifiedWriter.ApplyAsync(raw, ecu, identity, shared, toggle.Id, a.Positional[2] == "on", sbackup, progress, ct), HalfWritten, ServiceOutcome.IsCutOff);
                Console.Error.WriteLine();
                log.Note($"Coding {ecu.Name} (verified map): {toggle.Id} {a.Positional[2]} -> {sresult.Message}");
                Console.WriteLine(sresult.Message);
                return sresult.Success ? 0 : 1;
            }
            case "show":
            case "set":
            {
                var trace = a.Get("trc") is { } trc ? Klemme15.Core.Coding.NcsFiles.ParseTrace(File.ReadAllText(trc, System.Text.Encoding.Latin1)) : null;
                var blocks = await Klemme15.Core.Coding.CodingProtocol.DiscoverAsync(raw, ecu, progress, ct);
                Console.Error.WriteLine();
                if (LoadMap(blocks, trace) is not { } map) return 1;
                var verified = trace is null ? [] : Klemme15.Core.Coding.NcsDecoder.VerifiedLayouts(map, blocks, trace);
                var layout = verified.FirstOrDefault()
                             ?? (trace is not null ? Klemme15.Core.Coding.NcsDecoder.Verify(map, blocks, trace).Layout : null)
                             ?? Klemme15.Core.Coding.NcsLayout.Candidates.MaxBy(l => Klemme15.Core.Coding.NcsDecoder.Plausibility(map, l, blocks))!;
                if (trace is not null)
                {
                    var check = Klemme15.Core.Coding.NcsDecoder.Verify(map, blocks, trace);
                    Console.WriteLine(verified.Count > 0 ? $"Verified against NCS Expert: {check.Summary}" : $"NOT verified: {check.Summary}");
                    foreach (var m in check.Mismatches) Console.WriteLine($"  {m}");
                }
                if (verb == "show")
                {
                    foreach (var (setting, value) in Klemme15.Core.Coding.NcsDecoder.Decode(map, layout, blocks))
                        Console.WriteLine($"  {setting.Key,-40} {value ?? "?"}");
                    return 0;
                }
                if (a.Positional.Count < 3 || a.Positional[2] is not ("on" or "off")) { Console.Error.WriteLine("usage: klemme15 coding --module <id> set <option> on|off ..."); return 2; }
                var toggle = Klemme15.Core.Coding.CodingToggles.All.FirstOrDefault(t => t.Id.Equals(a.Positional[1], StringComparison.OrdinalIgnoreCase));
                if (toggle is null) { Console.Error.WriteLine("Unknown option. See 'klemme15 coding options'."); return 2; }
                if (!toggle.Module.Equals(Klemme15.Core.Coding.CodingProtocol.ShortName(ecu), StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine($"'{toggle.Id}' is a {toggle.Module} option, not for {ecu.Name}.");
                    return 2;
                }
                if (!a.Has("experimental")) { Console.Error.WriteLine("Coding is experimental: add --experimental."); return 2; }
                if (verified.Count == 0) { Console.Error.WriteLine("Writing needs --trc with NCS Expert's FSW_PSW.TRC read from this module, and a full match. See docs/CODING.md."); return 1; }
                var changes = Klemme15.Core.Coding.CodingToggles.ChangesFor(toggle, map, a.Positional[2] == "on");
                if (changes.Count == 0) { Console.Error.WriteLine($"{map.FileName} has none of this option's settings."); return 1; }
                foreach (var (setting, value) in changes) Console.WriteLine($"  {setting.Key} -> {value}");
                if (!Confirm($"Code {ecu.Name} now? A backup is saved first.", a)) return 1;
                if (!await Guard()) return 1;
                var backup = await Backup($"before {toggle.Id} {a.Positional[2]}");
                var evidence = new Klemme15.Core.Coding.NcsEvidence(map, trace!, blocks);
                if (!await Guard()) return 1;   // again, right before writing: reading the backup takes a while
                var result = await Journaled(real, Writing(toggle.Title, backup),
                    () => Klemme15.Core.Coding.CodingWriter.ApplyAsync(raw, ecu, evidence, changes, backup, progress, ct), HalfWritten, ServiceOutcome.IsCutOff);
                Console.Error.WriteLine();
                log.Note($"Coding {ecu.Name}: {toggle.Id} {a.Positional[2]} -> {result.Message}");
                Console.WriteLine(result.Message);
                return result.Success ? 0 : 1;
            }
            case "export":
            {
                var trace = a.Get("trc") is { } trc ? Klemme15.Core.Coding.NcsFiles.ParseTrace(File.ReadAllText(trc, System.Text.Encoding.Latin1)) : null;
                if (trace is null) { Console.Error.WriteLine("Export needs --ncs <DATEN> and --trc <FSW_PSW.TRC> from a real reading of this module."); return 2; }
                var blocks = await Klemme15.Core.Coding.CodingProtocol.DiscoverAsync(raw, ecu, progress, ct);
                Console.Error.WriteLine();
                if (LoadMap(blocks, trace) is not { } map) return 1;
                var evidence = new Klemme15.Core.Coding.NcsEvidence(map, trace, blocks);
                var entry = Klemme15.Core.Coding.VerifiedCodingExport.FromEvidence(ecu, identity, vehicle.Id, evidence, a.Get("by"));
                if (entry is null) { Console.Error.WriteLine("Not verified against NCS Expert, so nothing to export. Check the trace was read from this module."); return 1; }
                var json = Klemme15.Core.Coding.VerifiedCodingExport.ToJson(entry);
                if (a.Get("out") is { } outFile) { File.WriteAllText(outFile, json); Console.WriteLine($"Verified coding map for {ecu.Name} (part {entry.PartNumber}, CI {entry.CodingIndex}) written to {outFile}."); }
                else Console.WriteLine(json);
                Console.Error.WriteLine("Please open a pull request adding this to db/coding-verified.json so others with the same module can use it.");
                return 0;
            }
            default:
                Console.Error.WriteLine("usage: klemme15 coding --module <id> backup|restore|compare|show|set|export");
                return 2;
        }
    }

    private static EcuDefinition Module(VehicleFamily vehicle, Args a)
    {
        var id = a.Get("module") ?? vehicle.Modules.First(m => m.IsEngine).Id;
        return vehicle.Modules.FirstOrDefault(m =>
                   m.Id.Equals(id, StringComparison.OrdinalIgnoreCase) ||
                   m.Id.EndsWith("." + id, StringComparison.OrdinalIgnoreCase))
               ?? throw new UsageException($"{vehicle.Id} has no module '{id}'. See 'klemme15 vehicles'.");
    }

    /// <summary>klemme15 mileage: every mileage figure the modules remember, against each other and the odometer. Read-only.</summary>
    private static async Task<int> Mileage(IDiagnosticBackend backend, IFaultCodeDatabase db, VehicleFamily vehicle, VehicleModel? model,
        IModuleReadings? readings, Args a, CancellationToken ct)
    {
        var miles = a.Has("miles");
        var odometer = Odometer(a);
        Console.WriteLine("Quick test first, to see which modules answer...");
        var scan = await new VehicleScanner(backend, db).ScanAsync(vehicle.Modules, vehicle.Id, null, ct);
        var answered = scan.Ecus.Where(e => e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults).Select(e => e.Ecu).ToList();
        Console.WriteLine($"{answered.Count} modules answered. Reading the mileage they remember (read-only)...");
        var stored = await MileageReader.ReadAsync(backend, readings, answered, new DirectProgress<string>(t => Console.Error.WriteLine("  " + t)), ct);
        var report = PurchaseCheck.Assess(scan, model, odometer, stored, miles);
        Console.WriteLine();
        foreach (var r in report.Mileage ?? [])
            Console.WriteLine($"  {(miles ? $"{r.Km / 1.609344:N0} mi" : $"{r.Km:N0} km"),14}  {r.Kind,-10}  {r.Module}: {r.What}");
        Console.WriteLine();
        foreach (var i in report.Items.Where(i => i.Title.Contains("ileage", StringComparison.Ordinal) || i.Title.Contains("counted", StringComparison.Ordinal)))
            Console.WriteLine($"[{i.Level}] {i.Title}\n  {i.Detail}");
        foreach (var note in report.NotChecked.Where(x => x.Contains("ileage", StringComparison.Ordinal)))
            Console.WriteLine($"Not checked: {note}");
        return report.Items.Any(i => i.Level == CheckLevel.Warn && (i.Title.Contains("ileage", StringComparison.Ordinal) || i.Title.Contains("counted", StringComparison.Ordinal))) ? 1 : 0;
    }

    private static async Task<int> Scan(IDiagnosticBackend backend, IFaultCodeDatabase db, VehicleFamily vehicle, Args a, CancellationToken ct)
    {
        var scanner = new VehicleScanner(backend, db);
        var progress = new DirectProgress<ScanProgress>(p =>
        {
            if (p.Latest is not { } r) return;
            var mark = r.Status switch
            {
                EcuScanStatus.Ok when r.FaultsUnread => "?    ",
                EcuScanStatus.Ok => "OK   ",
                EcuScanStatus.Faults => "FAULT",
                EcuScanStatus.NoResponse => " -   ",
                EcuScanStatus.Error => "ERROR",
                _ => "     ",
            };
            // Info / Shadow memory entries are background, not faults (the module's status is still OK).
            var real = r.Faults.Count(f => !f.IsInfo);
            var background = r.Faults.Count - real;
            var faults = real > 0 ? real + " fault(s)" : background > 0 ? background + (background == 1 ? " info entry" : " info entries") : "";
            Console.WriteLine($"  [{mark}] {r.Ecu.Name,-34} {r.Ecu.AddressHex}  {faults,-15} {r.Identity?.Summary} {r.Error}".TrimEnd());
        });
        var scan = await scanner.ScanAsync(vehicle.Modules, $"{vehicle.Id} {a.Get("model")}".Trim(), progress, ct);
        Console.WriteLine();
        Console.WriteLine($"VIN {scan.Vin ?? "not read"} | {scan.RespondingEcus}/{scan.Ecus.Count} modules answered | {scan.TotalFaults} fault(s) | {scan.Elapsed.TotalSeconds:0.0}s");
        if (scan.SilentExtrasNote is { } extras) Console.WriteLine(extras);
        if (scan.UnreadNote is { } unread) Console.WriteLine($"[?] {unread}");
        foreach (var e in scan.Ecus.Where(e => e.Faults.Count > 0))
        {
            Console.WriteLine();
            Console.WriteLine($"{e.Ecu.Name}:");
            PrintFaults(e.Faults);
        }
        foreach (var group in scan.Ecus.Where(e => e.Note is not null).GroupBy(e => e.Note))
            Console.WriteLine($"\nnote: {string.Join(", ", group.Select(e => e.Ecu.Id))}: {group.Key}");
        PrintCheckControl(scan);
        if (scan.Cancelled) { Console.WriteLine("\nStopped before every module was asked, so nothing was saved."); return 130; }

        if (a.Get("report") is { } file)
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            File.WriteAllText(file, ext switch
            {
                ".json" => ReportWriter.ToJson(scan),
                ".md" => ReportWriter.ToMarkdown(scan),
                _ => ReportWriter.ToHtml(scan),
            });
            Console.WriteLine($"Report saved to {file}");
        }
        if (a.Has("forum"))
        {
            Console.WriteLine();
            Console.WriteLine("----- forum post (VIN removed), copy from here -----");
            Console.WriteLine(ReportWriter.ToForumPost(scan));
        }
        if (a.Get("snapshot") is { } snapFile)
        {
            var snapshot = new CarSnapshot
            {
                Manifest = new SnapshotManifest
                {
                    App = typeof(Program).Assembly.GetName().Version?.ToString(3), Created = DateTimeOffset.Now,
                    FamilyId = vehicle.Id, ModelId = vehicle.FindModel(a.Get("model"))?.Id,
                    ModelName = a.Get("model"), Chassis = scan.Chassis ?? vehicle.Id, Note = a.Get("note"),
                },
                Scan = scan,
            };
            var path = snapFile.EndsWith(SnapshotFile.Extension, StringComparison.OrdinalIgnoreCase) ? snapFile : snapFile + SnapshotFile.Extension;
            var snapshotBytes = SnapshotFile.Write(snapshot);
            File.WriteAllBytes(path, snapshotBytes);
            Console.WriteLine($"Snapshot saved to {path} (VIN removed). Anyone can open it in Klemme15's Garage, with 'klemme15 open {Path.GetFileName(path)}', or in a browser at https://expos-ai.github.io/Klemme15/viewer.html.");
            Console.WriteLine($"Fingerprint: {SnapshotFile.Fingerprint(snapshotBytes)} (post it next to the file; it changes if the file is altered)");
        }
        if (scan.RespondingEcus == 0)
        {
            Console.Error.WriteLine("No module answered. Check that the ignition is on, that --vehicle is your car, and the cable's switch.");
            return 1;
        }
        return 0;
    }

    /// <summary>Prints what a shared .k15 snapshot holds, and exports it as a report or forum post.</summary>
    private static int DiffSnapshots(Args a)
    {
        if (a.Positional.Count < 2) throw new UsageException("Usage: klemme15 diff <before.k15> <after.k15> [--report out.html]");
        SnapshotComparison result;
        try { result = SnapshotDiff.Compare(SnapshotFile.Read(File.ReadAllBytes(a.Positional[0])), SnapshotFile.Read(File.ReadAllBytes(a.Positional[1]))); }
        catch (SnapshotException e) { Console.Error.WriteLine($"error: {e.Message}"); return 1; }
        Console.Write(SnapshotDiff.ToText(result));
        if (a.Get("report") is { } report)
        {
            File.WriteAllText(report, SnapshotDiff.ToHtml(result));
            Console.WriteLine($"\nComparison saved to {report}");
        }
        return 0;
    }

    private static int OpenSnapshot(Args a)
    {
        var file = a.Positional.ElementAtOrDefault(0) ?? throw new UsageException("Usage: klemme15 open <file.k15>");
        CarSnapshot snap;
        try { snap = SnapshotFile.Read(File.ReadAllBytes(file)); }
        catch (SnapshotException e) { Console.Error.WriteLine($"error: {e.Message}"); return 1; }
        var m = snap.Manifest;
        Console.WriteLine($"Snapshot of {m.ModelName ?? m.Chassis ?? "a BMW"} from {m.Created:yyyy-MM-dd HH:mm} (Klemme15 {m.App})");
        if (m.Note is { } note) Console.WriteLine($"Owner's note: {note}");
        Console.WriteLine($"Fingerprint: {snap.Fingerprint}");
        var scan = snap.Scan;
        Console.WriteLine($"{scan.RespondingEcus}/{scan.Ecus.Count} modules answered | {scan.TotalFaults} fault(s) | dash messages: {scan.ActiveCheckControl}" +
                          (scan.BatteryVoltage is { } v ? $" | battery {v:0.0} V" : ""));
        foreach (var e in scan.Ecus.Where(e => e.Faults.Count > 0))
        {
            Console.WriteLine();
            Console.WriteLine($"{e.Ecu.Name}:");
            PrintFaults(e.Faults);
        }
        PrintCheckControl(scan);
        if (scan.Health is { Trends.Count: > 0 } h)
        {
            Console.WriteLine();
            Console.WriteLine("Health over time:");
            foreach (var t in h.Trends) Console.WriteLine($"  [{t.Level}] {t.Title}: {t.Detail}");
        }
        foreach (var t in snap.Tests) Console.WriteLine($"\nTest: {t.Title} ({t.Time:yyyy-MM-dd}): {string.Join("; ", t.Report.Findings.Select(f => $"{f.Severity}: {f.Title}"))}");
        if (snap.HasLive) Console.WriteLine($"\nLive data: {DataLog.Parse(snap.LiveCsv).Duration.TotalSeconds:0} s recorded ({string.Join(", ", DataLog.Parse(snap.LiveCsv).Channels.Select(c => c.Name))})");
        if (snap.Coding.Count > 0) Console.WriteLine($"Coding included (view only): {string.Join(", ", snap.Coding.Select(c => c.Module))}");
        if (a.Get("report") is { } report)
        {
            var ext = Path.GetExtension(report).ToLowerInvariant();
            File.WriteAllText(report, ext switch { ".json" => ReportWriter.ToJson(scan), ".md" => ReportWriter.ToMarkdown(scan), _ => ReportWriter.ToHtml(scan) });
            Console.WriteLine($"Report saved to {report}");
        }
        if (a.Has("forum")) { Console.WriteLine(); Console.WriteLine(ReportWriter.ToForumPost(scan, m.ModelName)); }
        return 0;
    }

    /// <summary>
    /// BMW's measurement values for the engine: from BMW's files in EDIABAS mode, otherwise read by Klemme15 itself
    /// with the downloaded tables, for the engine computer version its part number identifies.
    /// </summary>
    /// <summary>The dash (Check Control) messages: why the triangle is on, even with no fault codes.</summary>
    private static void PrintCheckControl(VehicleScanResult scan)
    {
        if (scan.CheckControl.Count == 0)
        {
            if (scan.CheckControlNote is { } note) Console.WriteLine($"\ndash messages: {note}");
            return;
        }
        Console.WriteLine();
        Console.WriteLine($"Dash messages (Check Control): {scan.ActiveCheckControl} showing now");
        foreach (var m in scan.CheckControl.Where(m => m.Active))
        {
            var colour = m.Severity == CcSeverity.Critical ? "RED   " : "YELLOW";
            Console.WriteLine($"  [{colour}] {m.Code,-7} {m.Title}");
            if (m.Hint is { } tip) Console.WriteLine($"           Tip: {tip}");
            if (m.OfficialText is { } bmw && bmw != m.Title) Console.WriteLine($"           BMW: {bmw}");
        }
        foreach (var m in scan.CheckControl.Where(m => !m.Active).Take(10))
            Console.WriteLine($"  [earlier] {m.Code,-7} {m.Title}{(m.MileageKm is { } km ? $" (~{km:N0} km)" : "")}");
        if (scan.ActiveCheckControl > 0 && scan.TotalFaults == 0)
            Console.WriteLine("  These are messages, not fault codes, which is why the fault memory is empty.");
        if (scan.Story is { IsEmpty: false } story)
        {
            Console.WriteLine();
            Console.WriteLine($"The car's story ({story.Entries} warnings the cluster remembers, newest first):");
            foreach (var e in story.Events.Reverse())
            {
                Console.WriteLine($"  {e.When,-24} {e.Title}");
                Console.WriteLine($"  {"",-24} {e.Explanation}");
            }
        }
    }

    private static async Task<IMeasurementReader?> MeasurementsFor(IDiagnosticBackend backend, VehicleDatabase db, VehicleFamily vehicle,
        VehicleModel? model, TrafficLog log, CancellationToken ct)
    {
        if (backend is IMeasurementReader own) return own;
        if (backend is not IRawRequests raw || db.Measurements is not { } tables) return null;
        var engine = vehicle.Modules.FirstOrDefault(m => m.IsEngine);
        if (engine is null) return null;
        var identity = await backend.IdentifyAsync(engine, ct);
        return new Klemme15.Protocols.NativeReadings(raw, tables,
            e => OfficialLookup.ResolveVariant(db.OfficialSources, e, identity, model?.EngineCode, v => tables.Has(v)), log);
    }

    /// <summary>klemme15 readings --module DME [--job STATUS_X] [--filter lambda]: BMW status values, read-only.</summary>
    private static async Task<int> GuidedTest(IDiagnosticBackend backend, VehicleDatabase db, VehicleFamily vehicle, VehicleModel? model, bool demo,
        TrafficLog log, Args a, CancellationToken ct)
    {
        var id = a.Positional.ElementAtOrDefault(0);
        var chain = db.Chains.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        var info = chain?.Info ?? GuidedTests.All.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (info is null) { Console.Error.WriteLine($"Unknown test '{id}'. See 'klemme15 test'."); return 2; }
        if (chain?.NotForEngine(model) is { } notFor) { Console.Error.WriteLine(notFor); return 2; }
        var engine = vehicle.Modules.First(m => m.IsEngine);
        var measurements = demo ? new Klemme15.Protocols.Simulation.DemoReadings(model) : await MeasurementsFor(backend, db, vehicle, model, log, ct);
        ISignalSource signals = demo ? new Klemme15.Protocols.Simulation.DemoSignals(measurements!, engine) { IdleCheck = info.Id == "idle-ac" } : new EngineSignals(backend, engine, measurements);
        Console.WriteLine();
        Console.WriteLine(info.Title);
        Console.WriteLine($"  {info.Requirements}");
        var last = "";
        var progress = new DirectProgress<TestProgress>(p =>
        {
            if (p.Instruction != last) { Console.WriteLine(); Console.WriteLine($">> {p.Instruction}"); last = p.Instruction; }
            Console.Write($"\r   {p.Status}".PadRight(60));
        });
        Func<CancellationToken, Task<IReadOnlyList<NoStartTriage.ModuleFault>>>? faults = null;
        if (info.Id == "no-start")
        {
            var scanner = new VehicleScanner(backend, db.ForEngine(model?.EngineCode));
            faults = async c =>
            {
                var wanted = new[] { "DME", "DDE", "CAS", "ELV", "EWS", "EKPS" };
                var list = new List<NoStartTriage.ModuleFault>();
                foreach (var ecu in vehicle.Modules.Where(m => wanted.Any(w => m.Id.EndsWith("." + w, StringComparison.OrdinalIgnoreCase))))
                    try
                    {
                        var identity = await backend.IdentifyAsync(ecu, c);
                        foreach (var f in await backend.ReadFaultsAsync(ecu, c))
                            list.Add(new(ecu.Id.Split('.').Last(), scanner.Describe([f], ecu, identity)[0]));
                    }
                    catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException) { }
                return list;
            };
        }
        var displacement = model?.Engine is { } eng && System.Text.RegularExpressions.Regex.Match(eng, @"(\d\.\d)\s*L") is { Success: true } dm
            ? double.Parse(dm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        var report = chain is not null
            ? await ChainRunner.RunAsync(chain, signals, new ConsolePrompt(demo), progress, ct, demo ? 8 : 1, displacement)
            : await GuidedTests.RunAsync(info.Id, signals, progress, ct, demo ? 8 : 1, faults);
        Console.WriteLine();
        Console.WriteLine();
        foreach (var v in report.Values) Console.WriteLine($"  {v.Key,-28} {v.Value,8:0.0} {report.Unit}");
        foreach (var f in report.Findings)
        {
            Console.WriteLine();
            Console.WriteLine($"[{f.Severity}] {f.Title}");
            Console.WriteLine($"  {f.Explanation}");
        }
        return report.Findings.Any(f => f.Severity == TestSeverity.Problem) ? 3 : 0;
    }

    private static int ListService(VehicleDatabase db)
    {
        foreach (var group in db.Service.All.GroupBy(f => f.Category))
        {
            Console.WriteLine(group.Key);
            foreach (var f in group)
                Console.WriteLine($"  {f.Id,-30} {f.Title}{(f.Verified ? "" : "  [experimental]")}");
            Console.WriteLine();
        }
        Console.WriteLine("Run one with: klemme15 service <id> --port <cable port> [--ediabas <BMW Ecu folder>] [--experimental]");
        return 0;
    }

    /// <summary>klemme15 service ID: shows the function, checks the car, asks for every confirmation, runs it once.</summary>
    private static async Task<int> Service(IDiagnosticBackend backend, VehicleDatabase db, VehicleFamily vehicle, VehicleModel? model, bool demo, bool real,
        TrafficLog log, Args a, CancellationToken ct)
    {
        var id = a.Positional.ElementAtOrDefault(0);
        var f = db.Service.All.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (f is null) { Console.Error.WriteLine($"Unknown service function '{id}'. See 'klemme15 service'."); return 2; }

        Console.WriteLine();
        Console.WriteLine(f.Title);
        Console.WriteLine($"  {f.Summary}");
        Console.WriteLine($"  When: {f.When}");
        Console.WriteLine($"  Risk: {f.Risk}{(f.Verified ? "" : ", EXPERIMENTAL (pending field validation)")}");
        foreach (var b in f.Before) Console.WriteLine($"  Before: {b}");
        if (!ServiceRunner.Allowed(f, a.Has("experimental")))
        {
            Console.Error.WriteLine("This function is experimental. Add --experimental to run it at your own risk.");
            return 2;
        }

        var ecu = ServiceRunner.ModuleFor(f, vehicle.Modules);
        var identity = ecu is null ? null : await backend.IdentifyAsync(ecu, ct);
        string? variant = identity?.Variant
            ?? (ecu is not null && backend is IModuleReadings r && backend is IJobRunner ? r.VariantOf(ecu) : null)
            ?? (ecu is null ? null : OfficialLookup.ResolveVariant(db.OfficialSources, ecu, identity, model?.EngineCode,
                v => f.Implementations.Any(i => i.Variants.Contains(v.ToLowerInvariant()))));
        var plan = ServiceRunner.Availability(f, ecu, variant, identity is not null, backend is IJobRunner, backend is IRawRequests, demo);
        Console.WriteLine();
        Console.WriteLine(plan.Reason);
        if (!plan.Available) return 1;

        // Choices: --item oil, --cyl 3, --code ABC1234, or pick from a list.
        var values = new Dictionary<string, string>();
        foreach (var input in f.Inputs)
        {
            var offered = input.Choices.Where(c => plan.Mode == ServiceMode.Demo || plan.Implementation!.Supports(input.Id, c.Value)).ToList();
            var given = a.Get(input.Id);
            if (given is null && a.Has("yes")) { Console.Error.WriteLine($"Pass --{input.Id} <value> ({input.Label})."); return 2; }
            if (given is null && input.IsChoice)
            {
                Console.WriteLine($"  {input.Label}:");
                for (var i = 0; i < offered.Count; i++) Console.WriteLine($"    {i + 1}. {offered[i].Label} ({offered[i].Value})");
                Console.Write("  Number: ");
                given = int.TryParse(Console.ReadLine(), out var n) && n >= 1 && n <= offered.Count ? offered[n - 1].Value : null;
            }
            else if (given is null)
            {
                Console.Write($"  {input.Label}{(input.Hint is null ? "" : $" ({input.Hint})")}: ");
                given = Console.ReadLine();
            }
            if (string.IsNullOrWhiteSpace(given)) { Console.WriteLine("Not run."); return 1; }
            values[input.Id] = given.Trim();
        }
        if (ServiceRunner.ValidateInputs(f, plan.Mode == ServiceMode.Demo ? null : plan.Implementation, values) is { } problem)
        {
            Console.Error.WriteLine(problem);
            return 2;
        }

        var state = demo ? ServiceRunner.DemoState(f.Checks) : await ServiceRunner.ReadStateAsync(backend, vehicle.Modules.FirstOrDefault(m => m.IsEngine),
                await MeasurementsFor(backend, db, vehicle, model, log, ct), ct);
        var ok = true;
        var checks = f.Checks;
        EcuIdentity? frmIdentity = null;
        if (!demo)
        {
            var frmId = frmIdentity = FrmGuard.IsFootwellModule(ecu!) ? await backend.IdentifyAsync(ecu!, ct) : null;
            if (FrmGuard.IsFootwellModule(ecu!))
            {
                var frm = FrmGuard.Assess(frmId);
                Console.WriteLine($"  {frm.Label}: {frm.Advice}");
            }
            var guard = WriteGuard.Decide(ecu!, frmId, WriteKind.ServiceFunction, state.Voltage);
            if (!guard.Allowed) { Console.WriteLine($"Not run: {guard.Reason}"); return 1; }
            if (guard.Floor is { } floor && (checks.MinVoltage is null || checks.MinVoltage < floor)) checks = checks with { MinVoltage = floor };
        }
        var confirmed = new HashSet<string>();
        foreach (var c in ServiceRunner.Evaluate(checks, state))
        {
            Console.WriteLine($"  [{c.State switch { CheckState.Pass => "OK", CheckState.Fail => "NO", _ => "??" }}] {c.Text}{(c.Detail is null ? "" : $": {c.Detail}")}");
            if (c.State == CheckState.Fail) ok = false;
            else if (c.State == CheckState.Unknown) { if (Confirm($"Confirm: {c.Text}?", a)) confirmed.Add(c.Text); else ok = false; }
        }
        foreach (var item in f.Checks.Confirm)
            if (!Confirm(item, a)) ok = false;
        if (!ok) { Console.WriteLine("Not run: a requirement isn't met."); return 1; }
        if (!Confirm($"Run '{f.Title}' on {ecu!.Name} now?", a)) { Console.WriteLine("Not run."); return 1; }

        if (!demo && await NotReadyAnyMore(checks, confirmed, ecu, frmIdentity,
                async () => await ServiceRunner.ReadStateAsync(backend, vehicle.Modules.FirstOrDefault(m => m.IsEngine), await MeasurementsFor(backend, db, vehicle, model, log, ct), ct)) is { } why)
        {
            Console.WriteLine($"Not run: {why}");
            return 1;
        }
        var progress = new DirectProgress<string>(text => Console.Write($"\r  {text}".PadRight(70)));
        var outcome = await Journaled(real, new RunningOperation
        {
            Kind = OperationKind.ServiceFunction, Title = f.Title, ModuleId = ecu.Id, ModuleName = ecu.Name, Car = $"{vehicle.Id} {model?.Name}".Trim(), Started = DateTimeOffset.Now,
        }, () => ServiceRunner.RunAsync(f, plan, backend, ecu, values, progress, log, ct), o => o.CutOff, ServiceOutcome.IsCutOff);
        Console.WriteLine();
        Console.WriteLine(outcome.Success ? outcome.Message : $"Failed: {outcome.Message}");
        foreach (var d in outcome.Details) Console.WriteLine($"  {d}");
        if (outcome.Success) foreach (var s in f.After) Console.WriteLine($"Afterwards: {s}");
        return outcome.Success ? 0 : 1;
    }

    /// <summary>The car measured again after the last question: answering may have taken minutes, and the engine may be running by now.</summary>
    internal static async Task<string?> NotReadyAnyMore(ServiceChecks checks, IReadOnlySet<string> confirmed, EcuDefinition ecu, EcuIdentity? identity, Func<Task<VehicleState>> measure)
    {
        var now = await measure();
        var guard = WriteGuard.Decide(ecu, identity, WriteKind.ServiceFunction, now.Voltage);
        return guard.Allowed ? ServiceRunner.NoLongerReady(ServiceRunner.Evaluate(checks, now), confirmed) : guard.Reason;
    }

    private static bool Confirm(string question, Args a)
    {
        if (a.Has("yes")) { Console.WriteLine($"  {question} yes (--yes)"); return true; }
        Console.Write($"  {question} [y/N] ");
        var answer = Console.ReadLine()?.Trim();
        return answer is not null && (answer.Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<int> Readings(IDiagnosticBackend backend, VehicleDatabase db, VehicleModel? model, IModuleReadings? readings, EcuDefinition ecu, Args a, CancellationToken ct)
    {
        var identity = await backend.IdentifyAsync(ecu, ct);
        if (identity is null) { Console.Error.WriteLine($"{ecu.Name} did not answer."); return 1; }
        // Without BMW files: Klemme15 reads engine values itself from the downloaded measurement tables.
        readings ??= backend is IRawRequests raw && db.Measurements is { } tables
            ? new Klemme15.Protocols.NativeReadings(raw, tables,
                e => OfficialLookup.ResolveVariant(db.OfficialSources, e, identity, model?.EngineCode, v => tables.Has(v)))
            : null;
        if (readings is null || !readings.Supports(ecu))
        {
            Console.Error.WriteLine("No readings for this module yet. Engine readings without BMW files: run 'klemme15 db download-full'. Every module: add --ediabas <your BMW Ecu folder>.");
            return 2;
        }
        var list = await readings.ListReadingsAsync(ecu, ct);
        var filter = a.Get("filter");
        var jobs = list.Where(r => a.Get("job") is { } j ? r.Job.Equals(j, StringComparison.OrdinalIgnoreCase)
                : filter is null || ReadingLabels.JobTitle(r.Job, r.Comment).Contains(filter, StringComparison.OrdinalIgnoreCase)
                  || r.Job.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        Console.WriteLine($"{ecu.Name}, module version {readings.VariantOf(ecu) ?? "?"}: {list.Count} readings{(jobs.Count != list.Count ? $", showing {jobs.Count}" : "")}");
        foreach (var group in jobs.GroupBy(r => ReadingLabels.GroupOf(r.Job, r.Comment)).OrderBy(g => ReadingLabels.GroupOrder.ToList().IndexOf(g.Key)))
        {
            Console.WriteLine();
            Console.WriteLine($"== {group.Key}");
            foreach (var r in group)
            {
                Console.WriteLine($"  {ReadingLabels.JobTitle(r.Job, r.Comment)}  [{r.Job}]");
                try
                {
                    foreach (var v in await readings.ReadAsync(ecu, r.Job, ct))
                        Console.WriteLine($"      {ReadingLabels.ResultLabel(v.Name, v.Comment),-48} {(v.Number is null ? ReadingLabels.ValueText(v.Text) : v.Text)} {v.Unit}".TrimEnd());
                }
                catch (DiagnosticException e) { Console.WriteLine($"      ({e.Message})"); }
            }
        }
        return 0;
    }

    private static async Task<int> Faults(IDiagnosticBackend backend, IFaultCodeDatabase db, EcuDefinition ecu, CancellationToken ct)
    {
        var identity = await backend.IdentifyAsync(ecu, ct);
        var faults = new VehicleScanner(backend, db).Describe(await backend.ReadFaultsAsync(ecu, ct), ecu, identity);
        Console.WriteLine($"{ecu.Name}: {faults.Count} fault(s)");
        PrintFaults(faults);
        return 0;
    }

    private static void PrintFaults(IReadOnlyList<Fault> faults)
    {
        foreach (var f in faults.OrderBy(f => FaultTriage.Assess(f).Priority))
        {
            var v = FaultTriage.Assess(f);
            Console.WriteLine($"  {f.Code,-6} {(f.IsShadow || f.IsInfo ? "Shadow/Info" : f.State.ToString()),-12} {v.Label,-17} {f.DisplayDescription}");
            Console.WriteLine($"         {v.Advice}");
        }
    }

    internal static async Task<int> Clear(IDiagnosticBackend backend, IFaultCodeDatabase db, EcuDefinition ecu, bool yes, CancellationToken ct, VehicleFamily? vehicle = null)
    {
        if (!yes)
        {
            if (ecu.IsEngine) Console.WriteLine(ClearAdvice.EngineOff);
            Console.Write($"Clear all faults and the Shadow / Info memory in {ecu.Name}? Readiness monitors reset too. Type YES: ");
            if (Console.ReadLine()?.Trim() != "YES") { Console.WriteLine("Cancelled: nothing was cleared."); return 1; }
        }
        var identity = FrmGuard.IsFootwellModule(ecu) ? await backend.IdentifyAsync(ecu, ct) : null;
        var guard = await WriteGuard.CheckAsync(backend, ecu, identity, WriteKind.ClearFaults, vehicle?.Modules.FirstOrDefault(m => m.IsEngine), null, ct);
        if (!guard.Allowed) { Console.WriteLine($"Not cleared: {guard.Reason}"); return 1; }
        var result = await ClearAndReadAgain(backend, db, ecu, ct);
        Console.WriteLine($"{ecu.Name}: {result.Text}");
        PrintFaults(result.Left);
        if (result.Left.Count == 0) Console.WriteLine("Read it again after a drive to see what returns.");
        return 0;
    }

    /// <summary>What a cleared module holds when it's read again straight away, in words that claim no more than that.</summary>
    internal sealed record ClearResult(string Text, IReadOnlyList<Fault> Left);

    internal static async Task<ClearResult> ClearAndReadAgain(IDiagnosticBackend backend, IFaultCodeDatabase db, EcuDefinition ecu, CancellationToken ct)
    {
        IReadOnlyList<string> before = [];
        try { before = (await backend.ReadFaultsAsync(ecu, ct)).Where(f => !f.IsInfo && !f.IsShadow).Select(f => f.Code).ToList(); }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException) { }   // it can still be cleared

        string? kept = null;
        try { await backend.ClearFaultsAsync(ecu, ct); }
        catch (BackgroundNotClearedException e) { kept = e.Message; }

        IReadOnlyList<Fault> now;
        try { now = ClearCheck.Mark(new VehicleScanner(backend, db).Describe(await backend.ReadFaultsAsync(ecu, ct), ecu, null), before); }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException)
        {
            return new((kept ?? "the module confirmed that it cleared its faults.") + $" It couldn't be read again, so what's in it now isn't known ({e.Message})", []);
        }
        var real = now.Where(f => !f.IsInfo && !f.IsShadow).ToList();
        var background = now.Count - real.Count;
        var text = real.Count == 0 ? "cleared. Read again just now, it has no faults."
            : $"cleared, but {(real.Count == 1 ? "1 fault is" : $"{real.Count} faults are")} there again already: the cause is still present.";
        if (background > 0) text += $" It kept {background} background {(background == 1 ? "entry" : "entries")} (Shadow / Info memory), which some modules do.";
        else if (kept is not null) text += " It didn't confirm clearing its background entries (Shadow / Info memory).";
        return new(text, real);
    }

    /// <summary>Clears every module that answers, fault memory and Shadow / Info memory, with the same voltage guards.</summary>
    private static async Task<int> ClearAll(IDiagnosticBackend backend, IFaultCodeDatabase db, VehicleFamily vehicle, bool yes, CancellationToken ct)
    {
        Console.WriteLine(ClearAdvice.EngineOff);
        if (!yes)
        {
            Console.Write($"Clear the fault memory and Shadow / Info memory of every {vehicle.Id} module that answers? Type YES: ");
            if (Console.ReadLine()?.Trim() != "YES") { Console.WriteLine("Cancelled: nothing was cleared."); return 1; }
        }
        var engine = vehicle.Modules.FirstOrDefault(m => m.IsEngine);
        int cleared = 0, skipped = 0, failed = 0;
        foreach (var ecu in vehicle.Modules)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var identity = await backend.IdentifyAsync(ecu, ct);
                if (identity is null) continue;
                var guard = await WriteGuard.CheckAsync(backend, ecu, identity, WriteKind.ClearFaults, engine, null, ct);
                if (!guard.Allowed) { Console.WriteLine($"  skipped {ecu.Name}: {guard.Reason}"); skipped++; continue; }
                var result = await ClearAndReadAgain(backend, db, ecu, ct);
                Console.WriteLine($"  {ecu.Name}: {result.Text}{(result.Left.Count > 0 ? " " + string.Join(", ", result.Left.Select(f => f.Code)) : "")}");
                cleared++;
            }
            catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException)
            {
                Console.WriteLine($"  couldn't clear {ecu.Name}: {e.Message}");
                failed++;
            }
        }
        if (cleared + skipped + failed == 0) { Console.Error.WriteLine("No module answered, so nothing was cleared. Check that the ignition is on and that --vehicle is your car."); return 1; }
        Console.WriteLine($"Cleared {cleared} modules{(skipped > 0 ? $", skipped {skipped}" : "")}{(failed > 0 ? $", {failed} failed" : "")}. Scan again after a drive to see what returns.");
        return failed + skipped > 0 ? 1 : 0;
    }

    private static async Task<int> Live(IDiagnosticBackend backend, VehicleFamily vehicle, Args a, CancellationToken ct)
    {
        var engine = vehicle.Modules.First(m => m.IsEngine);
        var available = backend.GetLiveParameters(engine);
        var wanted = (a.Get("pids") ?? "rpm,speed,coolant,iat,load,throttle,stft1,ltft1,voltage").Split(',', StringSplitOptions.TrimEntries);
        var parameters = available.Where(p => wanted.Contains(p.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        if (parameters.Count == 0)
        {
            Console.Error.WriteLine($"None of those values are available. Available: {string.Join(", ", available.Select(p => p.Id))}");
            return 2;
        }
        if (a.Get("pids") is not null && wanted.Where(w => w.Length > 0 && !available.Any(p => p.Id.Equals(w, StringComparison.OrdinalIgnoreCase))).ToList() is { Count: > 0 } missing)
            Console.Error.WriteLine($"Not available here: {string.Join(", ", missing)}. Available: {string.Join(", ", available.Select(p => p.Id))}");

        StreamWriter? csv = null;
        if (a.Get("csv") is { } csvFile)
        {
            csv = new StreamWriter(csvFile);
            csv.WriteLine("time," + string.Join(",", parameters.Select(p => $"\"{p.Name.Replace("\"", "'")} ({p.Unit})\"")));
        }
        Console.WriteLine("Live data, Ctrl+C to stop\n");
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var values = await backend.ReadLiveAsync(engine, parameters, ct);
                Console.WriteLine(string.Join(" | ", values.Select(v => $"{v.Parameter.Id} {v.Display}")));
                csv?.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + "," +
                               string.Join(",", values.Select(v => v.Value?.ToString(CultureInfo.InvariantCulture) ?? "")));
                csv?.Flush();
                await Task.Delay(100, ct);
            }
        }
        catch (OperationCanceledException) { Console.WriteLine("\nStopped."); }
        finally { csv?.Dispose(); }
        return 0;
    }

    private static (string? Host, int Port) Broker(Args a)
    {
        if (a.Get("mqtt-topic") is { } topic && (topic.Length == 0 || topic.AsSpan().IndexOfAny('+', '#') >= 0)) throw new UsageException("An MQTT topic to publish to can't be empty or contain + or #.");
        if (a.Get("mqtt") is not { } m) return (null, 1883);
        var parts = m.Split(':', 2);
        var port = 1883;
        if (parts[0].Length == 0 || parts.Length > 1 && (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
            throw new UsageException($"'{m}' isn't a broker address. Type --mqtt host or --mqtt host:port, like 192.168.1.10:1883.");
        return (parts[0], port);
    }

    private static double Interval(Args a) => a.Number("interval", 1, 0.2, 3600);
    private static int HttpPort(Args a) => (int)a.Number("http", 8080, 1, 65535);
    private static double Minutes(Args a) => a.Number("minutes", 15, 0.01, 60);
    private static long? Odometer(Args a) => a.Get("odometer") is not { } o ? null
        : MileageReader.Parse(o) is { } n ? (long)Math.Round(a.Has("miles") ? n * DisplayUnits.KmPerMile : n)
        : throw new UsageException($"'{o}' isn't a mileage. Type the odometer's number, like --odometer 152000.");

    private static async Task<int> Serve(IDiagnosticBackend backend, VehicleFamily vehicle, TrafficLog log, Args a, CancellationToken ct, IFaultCodeDatabase? codes = null)
    {
        var engine = vehicle.Modules.First(m => m.IsEngine);
        var available = backend.GetLiveParameters(engine);
        var wanted = (a.Get("pids") ?? "rpm,speed,coolant,iat,load,throttle,stft1,ltft1,maf,voltage").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var parameters = available.Where(p => wanted.Contains(p.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        if (parameters.Count == 0)
        {
            Console.Error.WriteLine($"None of those values are available. Available: {string.Join(", ", available.Select(p => p.Id))}");
            return 2;
        }
        if (a.Get("pids") is not null && wanted.Where(w => w.Length > 0 && !available.Any(p => p.Id.Equals(w, StringComparison.OrdinalIgnoreCase))).ToList() is { Count: > 0 } missing)
            Console.Error.WriteLine($"Not available here: {string.Join(", ", missing)}. Available: {string.Join(", ", available.Select(p => p.Id))}");
        var (mqttHost, mqttPort) = Broker(a);
        var options = new Klemme15.Dashboard.DashboardOptions(
            HttpPort: HttpPort(a),
            MqttHost: mqttHost, MqttPort: mqttPort,
            // The password can come from KLEMME15_MQTT_PASS instead, so it doesn't show in the process list.
            MqttTopic: a.Get("mqtt-topic") ?? "klemme15", MqttUser: a.Get("mqtt-user"), MqttPass: a.Get("mqtt-pass") ?? Environment.GetEnvironmentVariable("KLEMME15_MQTT_PASS"),
            IntervalSeconds: Interval(a),
            CarName: $"{vehicle.Name} {a.Get("model")}".Trim(),
            AllowCrossOrigin: a.Has("cors"),
            HostNames: a.Get("host")?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

        Console.WriteLine($"Reading {parameters.Count} live values (Ctrl+C to stop)");
        Console.WriteLine($"  JSON: http://localhost:{options.HttpPort}/live.json   faults: /faults   health: /health");
        if (mqttHost is not null) Console.WriteLine($"  MQTT: publishing to {mqttHost}:{mqttPort} under topic '{options.MqttTopic}/<value>'");
        var server = new Klemme15.Dashboard.DashboardServer(backend, engine, parameters, options, log, codes) { Status = Console.WriteLine };
        try { await server.RunAsync(ct); }
        catch (OperationCanceledException) { Console.WriteLine("Stopped."); }
        return 0;
    }

    private static async Task<int> Discover(IDiagnosticBackend backend, VehicleFamily vehicle, CancellationToken ct)
    {
        if (backend is not IModuleDiscovery discovery) throw new DiagnosticException("Module discovery needs the native backend (no --ediabas).");
        var addresses = VehicleDatabase.UnlistedAddresses(vehicle);
        Console.WriteLine($"Probing {addresses.Count} addresses the database doesn't list (read-only, about {addresses.Count * 0.15:0} s)...");
        var progress = new DirectProgress<int>(n => { if (n % 32 == 0) Console.WriteLine($"  {n}/{addresses.Count}"); });
        var found = await discovery.DiscoverAsync(addresses, progress, ct);
        Console.WriteLine(found.Count == 0 ? "No other modules answered." : $"{found.Count} other module(s) answered:");
        foreach (var m in found) Console.WriteLine($"  {m.AddressHex}  {m.Identity.Summary}");
        if (found.Count > 0) Console.WriteLine("Please report these (with --log traffic.txt) so they can be added to the database.");
        return 0;
    }

    private static async Task<int> Jobs(IDiagnosticBackend backend, Args a, CancellationToken ct)
    {
        if (backend is not IJobRunner runner) throw new DiagnosticException("Listing jobs needs EDIABAS mode (--ediabas <folder>).");
        var sgbd = a.Positional.ElementAtOrDefault(0) ?? throw new UsageException("Usage: klemme15 jobs <sgbd>");
        foreach (var job in await runner.ListJobsAsync(sgbd, ct)) Console.WriteLine(job);
        return 0;
    }

    internal static async Task<int> Job(IDiagnosticBackend backend, VehicleFamily vehicle, Args a, bool real, CancellationToken ct)
    {
        if (backend is not IJobRunner runner) throw new DiagnosticException("Running jobs needs EDIABAS mode (--ediabas <folder>).");
        if (a.Positional.Count < 2) throw new UsageException("Usage: klemme15 job <sgbd> <job> [args]");
        string sgbd = a.Positional[0], job = a.Positional[1], arguments = string.Join(";", a.Positional.Skip(2));
        if (JobPolicy.Refusal(sgbd, job, arguments) is { } refusal) { Console.Error.WriteLine(refusal); return 1; }
        IReadOnlyList<IReadOnlyDictionary<string, string>> sets;
        if (JobPolicy.IsRead(job)) sets = await runner.RunJobAsync(sgbd, job, arguments, ct);
        else
        {
            // A job that writes, resets or drives something gets the same gates as on the Expert page.
            if (!a.Has("experimental")) { Console.Error.WriteLine($"{job} writes to the module or drives a part. Add --experimental to run it at your own risk."); return 2; }
            if (ModuleOfSgbd(backend, vehicle, sgbd) is not { } ecu)
            {
                Console.Error.WriteLine($"Klemme15 can't tell which {vehicle.Id} module {sgbd} belongs to, so it can't check that running {job} is safe. Use the module's own file or group file, and pass --vehicle.");
                return 2;
            }
            if (!Confirm($"Run {job} on {ecu.Name}? It writes to the module or drives a part, and Klemme15 doesn't know this job's effects.", a)) { Console.WriteLine("Not run."); return 1; }
            var guard = await WriteGuard.CheckAsync(backend, ecu, await backend.IdentifyAsync(ecu, ct), WriteKind.ServiceFunction, vehicle.Modules.FirstOrDefault(m => m.IsEngine), backend as IMeasurementReader, ct);
            if (!guard.Allowed) { Console.WriteLine($"Not run: {guard.Reason}"); return 1; }
            sets = await Journaled(real, new RunningOperation
            {
                Kind = OperationKind.ServiceFunction, Title = $"Job {job}", ModuleId = ecu.Id, ModuleName = ecu.Name, Car = $"{vehicle.Id} {a.Get("model")}".Trim(), Started = DateTimeOffset.Now,
            }, () => runner.RunJobAsync(sgbd, job, arguments, ct), _ => false, ServiceOutcome.IsCutOff);
        }
        for (var i = 0; i < sets.Count; i++)
        {
            Console.WriteLine($"--- set {i}");
            foreach (var kv in sets[i]) Console.WriteLine($"  {kv.Key,-32} {kv.Value}");
        }
        return 0;
    }

    /// <summary>The car's module an SGBD belongs to (its group file, or the version the module reported), or null.</summary>
    private static EcuDefinition? ModuleOfSgbd(IDiagnosticBackend backend, VehicleFamily vehicle, string sgbd)
    {
        var name = sgbd.Trim().Split('/', '\\')[^1];
        if (Path.GetExtension(name).ToLowerInvariant() is ".prg" or ".grp") name = Path.GetFileNameWithoutExtension(name);
        return vehicle.Modules.FirstOrDefault(m => m.Sgbd.Contains(name, StringComparer.OrdinalIgnoreCase))
               ?? vehicle.Modules.FirstOrDefault(m => m.Variants.Contains(name, StringComparer.OrdinalIgnoreCase))
               ?? vehicle.Modules.FirstOrDefault(m => string.Equals((backend as IModuleReadings)?.VariantOf(m), name, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Something typed wrong: exit code 2, before anything is sent to the car.</summary>
internal sealed class UsageException(string message) : DiagnosticException(message);

/// <summary>Reports at once and in order. The library's Progress hands lines to other threads, which can swap or lose the last ones.</summary>
internal sealed class DirectProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}

/// <summary>Asks a chain's questions on the console (the demo car answers the first choice by itself).</summary>
internal sealed class ConsolePrompt(bool demo) : IChainPrompt
{
    public Task<string> AskAsync(string question, IReadOnlyList<ChainChoice> choices, CancellationToken ct)
    {
        Console.WriteLine();
        Console.WriteLine($"?? {question}");
        for (var i = 0; i < choices.Count; i++) Console.WriteLine($"   {i + 1}. {choices[i].Label}");
        if (demo) { Console.WriteLine("   (demo car: answering 1)"); return Task.FromResult(choices[0].Value); }
        while (true)
        {
            Console.Write("   Your answer (number): ");
            var line = Console.ReadLine();
            if (line is null) return Task.FromResult(choices[^1].Value);
            if (int.TryParse(line.Trim(), out var n) && n >= 1 && n <= choices.Count) return Task.FromResult(choices[n - 1].Value);
        }
    }
}

/// <summary>Tiny argument parser: command, --flags, --key value (or --key=value), and positional values.</summary>
internal sealed class Args
{
    private readonly Dictionary<string, string?> _options = new(StringComparer.OrdinalIgnoreCase);
    public string? Command { get; private set; }
    public List<string> Positional { get; } = [];

    private static readonly HashSet<string> Flags = new(StringComparer.OrdinalIgnoreCase)
        { "demo", "yes", "trust-dsr", "experimental", "forum", "text", "elm327", "cors", "all", "miles", "help", "version" };

    private static readonly HashSet<string> Valued = new(StringComparer.OrdinalIgnoreCase)
    {
        "vehicle", "model", "port", "ediabas", "ecu", "report", "snapshot", "note", "csv", "log", "record", "replay", "speed", "module", "filter", "job",
        "pids", "http", "mqtt", "interval", "mqtt-topic", "mqtt-user", "mqtt-pass", "host", "out", "ncs", "trc", "by", "odometer", "minutes", "map",
        "reply", "recording", "variant", "engine", "lang",
    };

    public static Args Parse(string[] argv)
    {
        var a = new Args();
        for (var i = 0; i < argv.Length; i++)
        {
            var arg = argv[i];
            if (arg is "-h" or "-?") a._options["help"] = null;
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var key = arg[2..];
                if (Flags.Contains(key)) a._options[key] = null;
                else if (key.IndexOf('=') is > 0 and var equals) a._options[key[..equals]] = key[(equals + 1)..];
                // "--port --demo": the value was forgotten. Taking "--demo" for it would talk to a real car instead of the demo one.
                else if (i + 1 >= argv.Length || argv[i + 1].StartsWith("--", StringComparison.Ordinal)) a._options[key] = null;
                else a._options[key] = argv[++i];
            }
            else if (a.Command is null) a.Command = arg.ToLowerInvariant();
            else a.Positional.Add(arg);
        }
        return a;
    }

    /// <summary>Refuses an option Klemme15 doesn't know, or one without its value: ignoring it would do something other than what was asked.</summary>
    public void Check(IEnumerable<string> alsoValued)
    {
        var valued = Valued.Concat(alsoValued).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in _options)
        {
            if (Flags.Contains(key))
            {
                if (value is not null) throw new UsageException($"--{key} doesn't take a value.");
            }
            else if (!valued.Contains(key)) throw new UsageException($"Unknown option --{key}. Run 'klemme15 help'.");
            else if (string.IsNullOrEmpty(value)) throw new UsageException($"--{key} needs a value after it. (If the value itself starts with --, write --{key}=value.)");
        }
    }

    public bool Has(string key) => _options.ContainsKey(key);
    public string? Get(string key) => _options.TryGetValue(key, out var v) ? v : null;

    /// <summary>A number given as an option, with a point for decimals; <paramref name="otherwise"/> when it wasn't given.</summary>
    public double Number(string key, double otherwise, double min, double max)
    {
        if (Get(key) is not { } text) return otherwise;
        return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v >= min && v <= max ? v
            : throw new UsageException(FormattableString.Invariant($"--{key} takes a number from {min} to {max}, not '{text}'."));
    }
}
