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

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Klemme15.Core;
using Klemme15.Data;
using Klemme15.Protocols.Recording;
using Klemme15.Serial;

namespace Klemme15.CliTools;

/// <summary>Optional startup defaults passed from <c>klemme15 mcp [--lang ...] [--demo | --port ...]</c>.</summary>
internal sealed record McpDefaults(
    string? Language = null,
    string? Vehicle = null,
    string? Model = null,
    string? Port = null,
    bool Demo = false,
    string? EdiabasPath = null,
    bool Elm327 = false,
    bool TrustDsr = false,
    string? EcuFolder = null,
    string? ReplayPath = null);

/// <summary>
/// Zero-dependency Model Context Protocol (MCP) server over stdio (newline-delimited JSON-RPC 2.0).
/// Exposes full Klemme15 diagnostics, live data, module readings, fault lookup, guides, mileage check,
/// snapshots, recordings, and safety-gated fault clearing to AI agents.
/// </summary>
internal sealed class McpServer : IAsyncDisposable
{
    private const string DefaultProtocolVersion = "2024-11-05";

    private static readonly JsonSerializerOptions JsonOut = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions JsonPretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly McpDefaults _defaults;

    private string _language;
    private VehicleDatabase _db;
    private OfficialStatus _official;
    private IDiagnosticBackend? _backend;
    private VehicleFamily? _vehicle;
    private VehicleModel? _model;
    private IFaultCodeDatabase? _codes;
    private IModuleReadings? _readings;
    private TrafficLog _log = new();
    private bool _isDemo;
    private bool _isReal;
    private string? _ecuFolder;

    public McpServer(TextReader input, TextWriter output, McpDefaults? defaults = null)
    {
        _input = input;
        _output = output;
        _defaults = defaults ?? new McpDefaults();
        _ecuFolder = _defaults.EcuFolder;
        _language = NormalizeLanguage(_defaults.Language ?? DbText.Language);
        DbText.Use(_language);
        _db = VehicleDatabase.Load();
        _official = OfficialSetup.Apply(_db, _ecuFolder);
    }

    /// <summary>Runs the MCP stdio loop using UTF-8 (no BOM) on stdin/stdout.</summary>
    public static async Task<int> RunStdioAsync(McpDefaults defaults, CancellationToken ct)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.InputEncoding = utf8;
        Console.OutputEncoding = utf8;
        await using var server = new McpServer(Console.In, Console.Out, defaults);
        if (defaults.Demo || defaults.Port is not null || defaults.ReplayPath is not null)
        {
            try
            {
                await server.ConnectInternalAsync(new JsonObject
                {
                    ["vehicle"] = defaults.Vehicle ?? "E9x",
                    ["model"] = defaults.Model,
                    ["port"] = defaults.Port,
                    ["demo"] = defaults.Demo,
                    ["ediabasPath"] = defaults.EdiabasPath,
                    ["elm327"] = defaults.Elm327,
                    ["trustDsr"] = defaults.TrustDsr,
                    ["ecuFolder"] = defaults.EcuFolder,
                    ["replayPath"] = defaults.ReplayPath,
                }, ct);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"klemme15 mcp: startup auto-connect failed: {e.Message}");
            }
        }
        await server.RunAsync(ct);
        return 0;
    }

    public async Task RunAsync(CancellationToken ct = default)
    {
        while (!ct.IsCancellationRequested)
        {
            var line = await _input.ReadLineAsync(ct);
            if (line is null) break;
            if (string.IsNullOrWhiteSpace(line)) continue;

            JsonObject? request;
            try
            {
                request = JsonNode.Parse(line) as JsonObject;
            }
            catch (JsonException e)
            {
                await WriteAsync(ErrorResponse(null, -32700, $"Parse error: {e.Message}"));
                continue;
            }

            if (request is null)
            {
                await WriteAsync(ErrorResponse(null, -32600, "Invalid Request: expected JSON object."));
                continue;
            }

            var id = request["id"]?.DeepClone();
            var method = request["method"]?.GetValue<string>();
            var @params = request["params"] as JsonObject;

            if (string.IsNullOrEmpty(method))
            {
                if (id is not null) await WriteAsync(ErrorResponse(id, -32600, "Invalid Request: missing method."));
                continue;
            }

            // Notifications have no id and expect no response.
            if (id is null) continue;

            JsonObject response = method switch
            {
                "initialize" => OkResponse(id, HandleInitialize(@params)),
                "ping" => OkResponse(id, new JsonObject()),
                "tools/list" => OkResponse(id, new JsonObject { ["tools"] = BuildToolList() }),
                "tools/call" => OkResponse(id, await HandleToolCallAsync(@params, ct)),
                _ => ErrorResponse(id, -32601, $"Method not found: {method}"),
            };

            await WriteAsync(response);
        }
    }

    private JsonObject HandleInitialize(JsonObject? @params)
    {
        var requested = @params?["protocolVersion"]?.GetValue<string>();
        var version = string.IsNullOrWhiteSpace(requested) ? DefaultProtocolVersion : requested;
        return new JsonObject
        {
            ["protocolVersion"] = version,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject(),
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = "klemme15",
                ["version"] = typeof(McpServer).Assembly.GetName().Version?.ToString(3) ?? "0.99.76",
            },
        };
    }

    private async Task<JsonObject> HandleToolCallAsync(JsonObject? @params, CancellationToken ct)
    {
        var name = @params?["name"]?.GetValue<string>();
        var args = @params?["arguments"] as JsonObject ?? new JsonObject();
        if (string.IsNullOrWhiteSpace(name))
            return ToolResult("Missing tool name.", isError: true);

        try
        {
            object? payload = name switch
            {
                "klemme15_status" => Status(),
                "klemme15_set_language" => SetLanguage(args),
                "klemme15_list_ports" => ListPorts(),
                "klemme15_list_vehicles" => ListVehicles(args),
                "klemme15_connect" => await ConnectInternalAsync(args, ct),
                "klemme15_disconnect" => await DisconnectAsync(),
                "klemme15_scan" => await ScanAsync(args, ct),
                "klemme15_read_faults" => await ReadFaultsAsync(args, ct),
                "klemme15_read_live" => await ReadLiveAsync(args, ct),
                "klemme15_read_module_readings" => await ReadModuleReadingsAsync(args, ct),
                "klemme15_check_mileage" => await CheckMileageAsync(args, ct),
                "klemme15_discover_modules" => await DiscoverModulesAsync(ct),
                "klemme15_list_jobs" => await ListJobsAsync(args, ct),
                "klemme15_run_read_job" => await RunReadJobAsync(args, ct),
                "klemme15_lookup_code" => LookupCode(args),
                "klemme15_guides" => Guides(args),
                "klemme15_open_snapshot" => OpenSnapshot(args),
                "klemme15_diff_snapshots" => DiffSnapshots(args),
                "klemme15_inspect_recording" => InspectRecording(args),
                "klemme15_list_tests" => ListTests(),
                "klemme15_list_service_functions" => ListServiceFunctions(),
                "klemme15_clear_faults" => await ClearFaultsAsync(args, ct),
                _ => throw new UsageException($"Unknown tool '{name}'."),
            };
            return ToolResult(JsonSerializer.Serialize(payload, JsonPretty), isError: false);
        }
        catch (Exception e) when (e is DiagnosticException or SnapshotException or IOException or UnauthorizedAccessException or ArgumentException or FormatException or InvalidOperationException or TimeoutException or NotSupportedException)
        {
            return ToolResult(JsonSerializer.Serialize(new { error = e.Message }, JsonPretty), isError: true);
        }
    }

    // ------------------------------------------------------------------ tools

    private object Status() => new
    {
        connected = _backend is not null,
        backend = _backend?.Name,
        demo = _isDemo,
        realVehicle = _isReal,
        ignitionOn = _backend?.IgnitionOn,
        vehicle = _vehicle?.Id,
        vehicleName = _vehicle?.Name,
        model = _model?.Name,
        engineCode = _model?.EngineCode,
        language = _language,
        officialDatabase = _official.Summary,
        ediabasAvailable = BackendFactory.EdiabasAvailable,
        capabilities = _backend?.Capabilities.ToString(),
        warnings = _db.LoadWarnings,
    };

    private object SetLanguage(JsonObject args)
    {
        var requested = RequireString(args, "language");
        var normalized = NormalizeLanguage(requested);
        if (normalized != requested.Trim().ToLowerInvariant() && requested.Trim().ToLowerInvariant() is not ("en" or "de" or "bg"))
            throw new UsageException($"Unsupported language '{requested}'. Use 'en', 'de', or 'bg'.");

        _language = normalized;
        DbText.Use(_language);
        _db = VehicleDatabase.Load();
        _official = OfficialSetup.Apply(_db, _ecuFolder);
        if (_vehicle is not null)
        {
            _vehicle = _db.FindVehicle(_vehicle.Id) ?? _vehicle;
            _model = _model is not null ? _vehicle.FindModel(_model.Id) ?? _vehicle.FindModel(_model.Name) : null;
            _codes = _isDemo && _model is not null ? _db.ForDemo(_model) : _db.ForEngine(_model?.EngineCode);
            if (_isDemo) _readings = new Klemme15.Protocols.Simulation.DemoReadings(_model);
        }
        return new
        {
            language = _language,
            officialDatabase = _official.Summary,
            note = _isDemo ? "Reloaded database and demo readings in the new language." : "Reloaded database in the new language.",
        };
    }

    private static object ListPorts()
    {
        var ports = PortDiscovery.List();
        return new
        {
            count = ports.Count,
            ports = ports.Select(p => new { name = p.Name, description = p.Description, likelyKDCan = p.LikelyKDCan }).ToList(),
        };
    }

    private object ListVehicles(JsonObject args)
    {
        var filter = GetString(args, "vehicle");
        var list = filter is null
            ? _db.Vehicles
            : _db.Vehicles.Where(v => v.Id.Equals(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        if (filter is not null && list.Count == 0)
            throw new UsageException($"Unknown vehicle '{filter}'. Known: {string.Join(", ", _db.Vehicles.Select(v => v.Id))}");

        return new
        {
            language = _language,
            vehicles = list.Select(v => new
            {
                id = v.Id,
                name = v.Name,
                years = v.Years,
                cable = v.Cable,
                beta = v.IsBeta,
                note = v.Note,
                models = v.Models.Select(m => new { id = m.Id, name = m.Name, years = m.Years, engine = m.Engine, engineCode = m.EngineCode, drive = m.Drive }).ToList(),
                modules = v.Modules.Select(m => new { id = m.Id, addressHex = m.AddressHex, name = m.Name, verified = m.Verified, isEngine = m.IsEngine, sgbd = m.Sgbd }).ToList(),
            }).ToList(),
        };
    }

    private async Task<object> ConnectInternalAsync(JsonObject args, CancellationToken ct)
    {
        await DisconnectInternalAsync();

        if (GetString(args, "ecuFolder") is { } ecu)
        {
            _ecuFolder = ecu;
            _official = OfficialSetup.Apply(_db, _ecuFolder);
        }

        K15Log? replay = null;
        if (GetString(args, "replayPath") is { } replayPath)
            replay = K15Log.Read(File.ReadAllBytes(replayPath));

        var demo = GetBool(args, "demo") ?? false;
        var vehicleId = GetString(args, "vehicle")
                        ?? (replay?.Info.Vehicle is { Length: > 0 } rv ? rv : "E9x");
        var vehicle = _db.FindVehicle(vehicleId)
                      ?? throw new UsageException($"Unknown vehicle '{vehicleId}'. Known: {string.Join(", ", _db.Vehicles.Select(v => v.Id))}");

        var modelAsked = GetString(args, "model") ?? replay?.Info.Model;
        var model = modelAsked is not null
            ? vehicle.FindModel(modelAsked)
            : demo ? vehicle.FindModel("325i") ?? vehicle.Models.FirstOrDefault()
            : null;
        if (GetString(args, "model") is not null && model is null)
            throw new UsageException($"Unknown model '{modelAsked}' for {vehicle.Id}. Known: {string.Join(", ", vehicle.Models.Select(m => m.Name))}");

        var port = GetString(args, "port")
                   ?? (demo || replay is not null ? null : PortDiscovery.List().FirstOrDefault(p => p.LikelyKDCan)?.Name);
        if (!demo && replay is null && port is null)
            throw new UsageException("No cable found. Pass 'port' (see klemme15_list_ports) or set demo: true.");

        var settings = new ConnectionSettings
        {
            VehicleId = vehicle.Id,
            ModelId = model?.Id,
            Port = port,
            Demo = demo,
            EdiabasPath = GetString(args, "ediabasPath"),
            Elm327 = GetBool(args, "elm327") ?? false,
            TrustDsr = GetBool(args, "trustDsr") ?? false,
            Replay = replay,
            ReplaySpeed = 1,
        };

        var log = new TrafficLog();
        var backend = BackendFactory.Create(settings, vehicle, log, model);
        await backend.ConnectAsync(ct);

        _backend = backend;
        _vehicle = vehicle;
        _model = model;
        _log = log;
        _isDemo = demo;
        _isReal = !demo && replay is null;
        _codes = demo && model is not null ? _db.ForDemo(model) : _db.ForEngine(model?.EngineCode);
        _readings = demo ? new Klemme15.Protocols.Simulation.DemoReadings(model) : backend as IModuleReadings;

        return Status();
    }

    private async Task<object> DisconnectAsync()
    {
        var wasConnected = _backend is not null;
        await DisconnectInternalAsync();
        return new { disconnected = wasConnected };
    }

    private async Task DisconnectInternalAsync()
    {
        if (_backend is { } b)
        {
            _backend = null;
            _readings = null;
            await b.DisposeAsync();
        }
    }

    private async Task<object> ScanAsync(JsonObject args, CancellationToken ct)
    {
        var (backend, vehicle, codes) = RequireConnection();
        var label = $"{vehicle.Id} {_model?.Name}".Trim();
        var scan = await new VehicleScanner(backend, codes).ScanAsync(vehicle.Modules, label, progress: null, ct);

        string? savedReport = null;
        if (GetString(args, "saveReportPath") is { } reportPath)
        {
            var ext = Path.GetExtension(reportPath).ToLowerInvariant();
            File.WriteAllText(reportPath, ext switch
            {
                ".json" => ReportWriter.ToJson(scan),
                ".md" => ReportWriter.ToMarkdown(scan),
                _ => ReportWriter.ToHtml(scan),
            });
            savedReport = reportPath;
        }

        string? savedSnapshot = null;
        if (GetString(args, "saveSnapshotPath") is { } snapPath)
        {
            var snapshot = new CarSnapshot
            {
                Manifest = new SnapshotManifest
                {
                    App = typeof(McpServer).Assembly.GetName().Version?.ToString(3),
                    Created = DateTimeOffset.Now,
                    FamilyId = vehicle.Id,
                    ModelId = _model?.Id,
                    ModelName = _model?.Name,
                    Chassis = scan.Chassis ?? vehicle.Id,
                    Note = GetString(args, "snapshotNote"),
                },
                Scan = scan,
            };
            var path = snapPath.EndsWith(SnapshotFile.Extension, StringComparison.OrdinalIgnoreCase) ? snapPath : snapPath + SnapshotFile.Extension;
            File.WriteAllBytes(path, SnapshotFile.Write(snapshot));
            savedSnapshot = path;
        }

        return new
        {
            language = _language,
            vin = scan.Vin,
            chassis = scan.Chassis,
            vehicle = vehicle.Id,
            model = _model?.Name,
            respondingEcus = scan.RespondingEcus,
            totalEcus = scan.Ecus.Count,
            totalFaults = scan.TotalFaults,
            activeCheckControl = scan.ActiveCheckControl,
            batteryVoltage = scan.BatteryVoltage,
            elapsedSeconds = Math.Round(scan.Elapsed.TotalSeconds, 2),
            cancelled = scan.Cancelled,
            unreadNote = scan.UnreadNote,
            silentExtrasNote = scan.SilentExtrasNote,
            savedReport,
            savedSnapshot,
            ecus = scan.Ecus.Select(e => new
            {
                id = e.Ecu.Id,
                name = e.Ecu.Name,
                addressHex = e.Ecu.AddressHex,
                status = e.Status.ToString(),
                faultsUnread = e.FaultsUnread,
                identity = e.Identity?.Summary,
                variant = e.Identity?.Variant,
                partNumber = e.Identity?.PartNumber,
                error = e.Error,
                note = e.Note,
                faults = e.Faults.OrderBy(f => FaultTriage.Assess(f).Priority).Select(f => FormatFault(f, e.Ecu, includeGuideSteps: false)).ToList(),
            }).ToList(),
            checkControl = scan.CheckControl?.Select(cc => new
            {
                id = cc.Id,
                title = cc.Title,
                description = cc.Description,
                severity = cc.Severity.ToString(),
                hint = cc.Hint,
                active = cc.Active,
                module = cc.Module,
            }).ToList(),
        };
    }

    private async Task<object> ReadFaultsAsync(JsonObject args, CancellationToken ct)
    {
        var (backend, vehicle, codes) = RequireConnection();
        var ecu = ResolveModule(vehicle, RequireString(args, "moduleId"));
        var identity = await backend.IdentifyAsync(ecu, ct);
        var raw = await backend.ReadFaultsAsync(ecu, ct);
        var faults = new VehicleScanner(backend, codes).Describe(raw, ecu, identity);
        return new
        {
            language = _language,
            module = new { id = ecu.Id, name = ecu.Name, addressHex = ecu.AddressHex, identity = identity?.Summary, variant = identity?.Variant },
            count = faults.Count,
            faults = faults.OrderBy(f => FaultTriage.Assess(f).Priority).Select(f => FormatFault(f, ecu, includeGuideSteps: true)).ToList(),
        };
    }

    private async Task<object> ReadLiveAsync(JsonObject args, CancellationToken ct)
    {
        var (backend, vehicle, _) = RequireConnection();
        var moduleId = GetString(args, "moduleId");
        var ecu = moduleId is not null ? ResolveModule(vehicle, moduleId) : vehicle.Modules.First(m => m.IsEngine);
        var allParams = backend.GetLiveParameters(ecu);

        if (GetBool(args, "listOnly") == true)
        {
            return new
            {
                module = ecu.Id,
                parameters = allParams.Select(p => new { id = p.Id, name = p.Name, unit = p.Unit, min = p.Min, max = p.Max }).ToList(),
            };
        }

        IReadOnlyList<LiveParameter> selected = allParams;
        if (args["pids"] is JsonArray pidArr && pidArr.Count > 0)
        {
            var wanted = pidArr.Select(n => n?.GetValue<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            selected = allParams.Where(p => wanted.Contains(p.Id)).ToList();
            if (selected.Count == 0)
                throw new UsageException($"None of the requested PIDs exist on {ecu.Id}. Available: {string.Join(", ", allParams.Select(p => p.Id))}");
        }

        var sampleCount = Math.Clamp(GetInt(args, "samples") ?? 1, 1, 20);
        var intervalMs = Math.Clamp(GetInt(args, "intervalMs") ?? 500, 100, 5000);
        var samples = new List<object>(sampleCount);
        for (var i = 0; i < sampleCount; i++)
        {
            var values = await backend.ReadLiveAsync(ecu, selected, ct);
            samples.Add(new
            {
                timestamp = DateTimeOffset.Now,
                values = values.Select(v => new
                {
                    id = v.Parameter.Id,
                    name = v.Parameter.Name,
                    value = v.Value,
                    text = v.Text,
                    unit = v.Parameter.Unit,
                }).ToList(),
            });
            if (i + 1 < sampleCount) await Task.Delay(intervalMs, ct);
        }
        return new { module = ecu.Id, sampleCount = samples.Count, samples };
    }

    private async Task<object> ReadModuleReadingsAsync(JsonObject args, CancellationToken ct)
    {
        var (backend, vehicle, _) = RequireConnection();
        var ecu = ResolveModule(vehicle, RequireString(args, "moduleId"));
        var identity = await backend.IdentifyAsync(ecu, ct);
        if (identity is null) throw new DiagnosticException($"{ecu.Name} did not answer.");

        IModuleReadings? readings = _readings;
        if (readings is null && backend is IRawRequests raw && _db.Measurements is { } tables)
        {
            readings = new Klemme15.Protocols.NativeReadings(raw, tables,
                e => OfficialLookup.ResolveVariant(_db.OfficialSources, e, identity, _model?.EngineCode, v => tables.Has(v)));
        }

        if (readings is null || !readings.Supports(ecu))
            throw new DiagnosticException("No readings for this module yet. Engine readings without BMW files require 'klemme15 db download-full'; full module readings require EDIABAS mode (--ediabas).");

        var list = await readings.ListReadingsAsync(ecu, ct);
        var filter = GetString(args, "filter");
        var job = GetString(args, "job");
        var jobs = list.Where(r => job is not null ? r.Job.Equals(job, StringComparison.OrdinalIgnoreCase)
            : filter is null || ReadingLabels.JobTitle(r.Job, r.Comment).Contains(filter, StringComparison.OrdinalIgnoreCase)
              || r.Job.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        if (GetBool(args, "listOnly") == true)
        {
            return new
            {
                module = ecu.Id,
                variant = readings.VariantOf(ecu),
                count = jobs.Count,
                readings = jobs.Select(r => new { job = r.Job, title = ReadingLabels.JobTitle(r.Job, r.Comment), group = ReadingLabels.GroupOf(r.Job, r.Comment) }).ToList(),
            };
        }

        var results = new List<object>();
        foreach (var r in jobs)
        {
            try
            {
                var vals = await readings.ReadAsync(ecu, r.Job, ct);
                results.Add(new
                {
                    job = r.Job,
                    title = ReadingLabels.JobTitle(r.Job, r.Comment),
                    group = ReadingLabels.GroupOf(r.Job, r.Comment),
                    values = vals.Select(v => new
                    {
                        name = ReadingLabels.ResultLabel(v.Name, v.Comment),
                        rawName = v.Name,
                        number = v.Number,
                        text = v.Number is null ? ReadingLabels.ValueText(v.Text) : v.Text,
                        unit = v.Unit,
                    }).ToList(),
                });
            }
            catch (DiagnosticException e)
            {
                results.Add(new { job = r.Job, title = ReadingLabels.JobTitle(r.Job, r.Comment), error = e.Message });
            }
        }
        return new { module = ecu.Id, variant = readings.VariantOf(ecu), count = results.Count, readings = results };
    }

    private async Task<object> CheckMileageAsync(JsonObject args, CancellationToken ct)
    {
        var (backend, vehicle, codes) = RequireConnection();
        var miles = GetBool(args, "miles") ?? false;
        long? odometer = args["odometer"] is JsonValue v && v.TryGetValue<double>(out var o) ? (long)Math.Round(o) : null;
        var scan = await new VehicleScanner(backend, codes).ScanAsync(vehicle.Modules, vehicle.Id, null, ct);
        var answered = scan.Ecus.Where(e => e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults).Select(e => e.Ecu).ToList();
        var stored = await MileageReader.ReadAsync(backend, _isDemo ? null : backend as IModuleReadings, answered, null, ct);
        var report = PurchaseCheck.Assess(scan, _model, odometer, stored, miles);
        return new
        {
            readings = report.Mileage?.Select(r => new { module = r.Module, kind = r.Kind, what = r.What, km = r.Km, miles = Math.Round(r.Km / 1.609344, 0) }).ToList(),
            findings = report.Items.Where(i => i.Title.Contains("ileage", StringComparison.Ordinal) || i.Title.Contains("counted", StringComparison.Ordinal))
                .Select(i => new { level = i.Level.ToString(), title = i.Title, detail = i.Detail }).ToList(),
            notChecked = report.NotChecked.Where(x => x.Contains("ileage", StringComparison.Ordinal)).ToList(),
        };
    }

    private async Task<object> DiscoverModulesAsync(CancellationToken ct)
    {
        var (backend, vehicle, _) = RequireConnection();
        if (backend is not IModuleDiscovery discovery)
            throw new DiagnosticException("Module discovery needs the native backend (not EDIABAS mode).");
        var addresses = VehicleDatabase.UnlistedAddresses(vehicle);
        var found = await discovery.DiscoverAsync(addresses, null, ct);
        return new
        {
            probedAddresses = addresses.Count,
            found = found.Select(m => new { addressHex = m.AddressHex, identity = m.Identity.Summary, variant = m.Identity.Variant, partNumber = m.Identity.PartNumber }).ToList(),
        };
    }

    private async Task<object> ListJobsAsync(JsonObject args, CancellationToken ct)
    {
        var (backend, _, _) = RequireConnection();
        if (backend is not IJobRunner runner)
            throw new DiagnosticException("Listing jobs needs EDIABAS mode (ediabasPath).");
        var sgbd = RequireString(args, "sgbd");
        var jobs = await runner.ListJobsAsync(sgbd, ct);
        return new { sgbd, count = jobs.Count, jobs };
    }

    private async Task<object> RunReadJobAsync(JsonObject args, CancellationToken ct)
    {
        var sgbd = RequireString(args, "sgbd");
        var job = RequireString(args, "job");
        var arguments = GetString(args, "arguments") ?? "";

        if (JobPolicy.Refusal(sgbd, job, arguments) is { } refusal)
            throw new DiagnosticException(refusal);
        if (!JobPolicy.IsRead(job))
            throw new DiagnosticException($"Refused: '{job}' is not a strictly read-only job. MCP only allows read-only EDIABAS jobs.");

        var (backend, _, _) = RequireConnection();
        if (backend is not IJobRunner runner)
            throw new DiagnosticException("Running jobs needs EDIABAS mode (ediabasPath).");

        var sets = await runner.RunJobAsync(sgbd, job, arguments, ct);
        return new { sgbd, job, arguments, sets };
    }

    private object LookupCode(JsonObject args)
    {
        var moduleId = RequireString(args, "moduleId");
        var code = RequireString(args, "code").ToUpperInvariant();
        var ecu = _db.Modules.FirstOrDefault(m => m.Id.Equals(moduleId, StringComparison.OrdinalIgnoreCase))
                  ?? throw new UsageException($"Unknown module '{moduleId}'. See klemme15_list_vehicles.");
        var modelName = GetString(args, "model");
        var model = modelName is not null ? _db.FindModel(modelName) ?? _db.FindVehicle(ecu.Chassis[0])?.FindModel(modelName) : _model;
        var identity = GetString(args, "variant") is { } v ? new EcuIdentity { Variant = v } : null;
        var fault = new Fault { EcuId = ecu.Id, Code = code, Source = code.Length == 5 && char.IsLetter(code[0]) ? FaultSource.Obd2 : FaultSource.Bmw };
        var described = _db.Describe(fault, ecu, identity, model?.EngineCode);
        return FormatFault(described, ecu, includeGuideSteps: true, engineCode: model?.EngineCode);
    }

    private object Guides(JsonObject args)
    {
        var guideId = GetString(args, "guideId");
        if (guideId is null)
        {
            return new
            {
                language = _language,
                guides = _db.Guides.All.Select(g => new { id = g.Id, title = g.Title, summary = g.Summary }).ToList(),
            };
        }
        var guide = _db.Guides.All.FirstOrDefault(g => g.Id.Equals(guideId, StringComparison.OrdinalIgnoreCase))
                    ?? throw new UsageException($"Unknown guide '{guideId}'. Call klemme15_guides without guideId to list them.");
        var engine = GetString(args, "engine") ?? _model?.EngineCode;
        return new
        {
            language = _language,
            id = guide.Id,
            title = guide.Title,
            summary = guide.Summary,
            safety = guide.Safety,
            steps = guide.StepsFor(engine).Select((s, idx) => new { step = idx + 1, text = s.Text }).ToList(),
            sources = guide.SourceList,
        };
    }

    private object OpenSnapshot(JsonObject args)
    {
        var path = RequireString(args, "path");
        var snap = SnapshotFile.Read(File.ReadAllBytes(path));
        var m = snap.Manifest;
        var scan = snap.Scan;
        return new
        {
            manifest = new { app = m.App, created = m.Created, familyId = m.FamilyId, modelId = m.ModelId, modelName = m.ModelName, chassis = m.Chassis, note = m.Note },
            fingerprint = snap.Fingerprint,
            respondingEcus = scan.RespondingEcus,
            totalEcus = scan.Ecus.Count,
            totalFaults = scan.TotalFaults,
            activeCheckControl = scan.ActiveCheckControl,
            batteryVoltage = scan.BatteryVoltage,
            ecus = scan.Ecus.Select(e => new
            {
                id = e.Ecu.Id,
                name = e.Ecu.Name,
                addressHex = e.Ecu.AddressHex,
                status = e.Status.ToString(),
                identity = e.Identity?.Summary,
                faults = e.Faults.Select(f => FormatFault(f, e.Ecu, includeGuideSteps: false)).ToList(),
            }).ToList(),
            checkControl = scan.CheckControl?.Select(cc => new { id = cc.Id, title = cc.Title, description = cc.Description, severity = cc.Severity.ToString(), active = cc.Active, module = cc.Module }).ToList(),
        };
    }

    private static object DiffSnapshots(JsonObject args)
    {
        var before = SnapshotFile.Read(File.ReadAllBytes(RequireString(args, "beforePath")));
        var after = SnapshotFile.Read(File.ReadAllBytes(RequireString(args, "afterPath")));
        var diff = SnapshotDiff.Compare(before, after);
        return new { summary = SnapshotDiff.ToText(diff) };
    }

    private static object InspectRecording(JsonObject args)
    {
        var path = RequireString(args, "path");
        var log = K15Log.Read(File.ReadAllBytes(path));
        var includeTraffic = GetBool(args, "includeTraffic") ?? false;
        return new
        {
            vehicle = log.Info.Vehicle,
            model = log.Info.Model,
            cable = log.Info.Cable,
            started = log.Info.Started,
            app = log.Info.App,
            duration = log.Duration.ToString(@"h\:mm\:ss"),
            requests = log.Exchanges.Count,
            unanswered = log.Exchanges.Count(e => e.Replies.Count == 0),
            complete = log.Complete,
            traffic = includeTraffic ? log.ToText() : null,
        };
    }

    private object ListTests() => new
    {
        language = _language,
        tests = GuidedTests.All.Concat(_db.Chains.Select(c => c.Info)).Select(t => new { id = t.Id, title = t.Title, requirements = t.Requirements }).ToList(),
    };

    private object ListServiceFunctions() => new
    {
        language = _language,
        functions = _db.Service.All.Select(f => new
        {
            id = f.Id,
            title = f.Title,
            category = f.Category,
            summary = f.Summary,
            risk = f.Risk.ToString(),
            verified = f.Verified,
            inputs = f.Inputs.Select(i => new { id = i.Id, label = i.Label }).ToList(),
        }).ToList(),
    };

    private async Task<object> ClearFaultsAsync(JsonObject args, CancellationToken ct)
    {
        var confirm = GetBool(args, "confirm") ?? false;
        if (!confirm)
            throw new DiagnosticException("Safety check: clearing fault memory resets readiness monitors and deletes diagnostic history. Call again with confirm: true only after the user confirms.");

        var (backend, vehicle, codes) = RequireConnection();
        var clearAll = GetBool(args, "all") ?? false;
        var moduleId = GetString(args, "moduleId");
        if (clearAll == (moduleId is not null))
            throw new UsageException("Pass either 'moduleId' or 'all: true', not both or neither.");

        var targets = clearAll
            ? vehicle.Modules
            : [ResolveModule(vehicle, moduleId!)];
        var engine = vehicle.Modules.FirstOrDefault(m => m.IsEngine);
        var results = new List<object>();

        foreach (var ecu in targets)
        {
            var identity = FrmGuard.IsFootwellModule(ecu) ? await backend.IdentifyAsync(ecu, ct) : null;
            var guard = await WriteGuard.CheckAsync(backend, ecu, identity, WriteKind.ClearFaults, engine, null, ct);
            if (!guard.Allowed)
            {
                results.Add(new { module = ecu.Id, name = ecu.Name, cleared = false, reason = guard.Reason });
                continue;
            }
            try
            {
                var res = await Cli.ClearAndReadAgain(backend, codes, ecu, ct);
                results.Add(new
                {
                    module = ecu.Id,
                    name = ecu.Name,
                    cleared = true,
                    summary = res.Text,
                    remainingFaults = res.Left.Select(f => new { code = f.Code, description = f.DisplayDescription, state = f.State.ToString() }).ToList(),
                });
            }
            catch (DiagnosticException e)
            {
                results.Add(new { module = ecu.Id, name = ecu.Name, cleared = false, reason = e.Message });
            }
        }

        return new { advice = ClearAdvice.EngineOff, results };
    }

    // ------------------------------------------------------------------ helpers

    private object FormatFault(Fault f, EcuDefinition ecu, bool includeGuideSteps, string? engineCode = null)
    {
        var triage = FaultTriage.Assess(f);
        var guide = _db.Guides.For(f, ecu);
        return new
        {
            code = f.Code,
            source = f.Source.ToString(),
            state = f.IsShadow || f.IsInfo ? "Shadow/Info" : f.State.ToString(),
            isShadow = f.IsShadow,
            isInfo = f.IsInfo,
            priority = triage.Priority,
            severity = triage.Label,
            advice = triage.Advice,
            description = f.DisplayDescription,
            englishDescription = f.EnglishDescription,
            officialText = f.OfficialText,
            hint = f.Hint,
            moduleVariant = f.ModuleVariant,
            variantConfirmed = f.VariantConfirmed,
            alternatives = f.Alternatives,
            officialSource = f.OfficialSource,
            sources = f.Sources,
            guide = guide is null ? null : new
            {
                id = guide.Id,
                title = guide.Title,
                steps = includeGuideSteps ? guide.StepsFor(engineCode ?? _model?.EngineCode).Select((s, i) => new { step = i + 1, text = s.Text }).ToList() : null,
            },
        };
    }

    private (IDiagnosticBackend Backend, VehicleFamily Vehicle, IFaultCodeDatabase Codes) RequireConnection()
    {
        if (_backend is null || _vehicle is null || _codes is null)
            throw new DiagnosticException("Not connected to a vehicle. Call klemme15_connect first (e.g. demo: true, or with a K+DCAN port).");
        return (_backend, _vehicle, _codes);
    }

    private static EcuDefinition ResolveModule(VehicleFamily vehicle, string moduleId) =>
        vehicle.Modules.FirstOrDefault(m => m.Id.Equals(moduleId, StringComparison.OrdinalIgnoreCase))
        ?? vehicle.Modules.FirstOrDefault(m => m.Id.EndsWith("." + moduleId, StringComparison.OrdinalIgnoreCase))
        ?? throw new UsageException($"{vehicle.Id} has no module '{moduleId}'. See klemme15_list_vehicles.");

    private static string NormalizeLanguage(string? lang) => (lang ?? "en").Trim().ToLowerInvariant() switch
    {
        "bg" => "bg",
        "de" => "de",
        _ => "en",
    };

    private static string? GetString(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;

    private static string RequireString(JsonObject obj, string key) =>
        GetString(obj, key) ?? throw new UsageException($"Missing required argument '{key}'.");

    private static bool? GetBool(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    private static int? GetInt(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<int>(out var i) ? i : null;

    private async Task WriteAsync(JsonObject message)
    {
        await _output.WriteLineAsync(message.ToJsonString(JsonOut));
        await _output.FlushAsync();
    }

    private static JsonObject OkResponse(JsonNode id, JsonObject result) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["result"] = result,
    };

    private static JsonObject ErrorResponse(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    private static JsonObject ToolResult(string text, bool isError) => new()
    {
        ["content"] = new JsonArray
        {
            new JsonObject { ["type"] = "text", ["text"] = text },
        },
        ["isError"] = isError,
    };

    private static JsonArray BuildToolList()
    {
        JsonObject Schema(JsonObject props, params string[] required)
        {
            var s = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = props,
            };
            if (required.Length > 0)
                s["required"] = new JsonArray(required.Select(r => (JsonNode)JsonValue.Create(r)!).ToArray());
            return s;
        }

        JsonObject Prop(string type, string desc) => new() { ["type"] = type, ["description"] = desc };

        JsonObject Tool(string name, string desc, JsonObject schema, bool readOnly = true, bool destructive = false) => new()
        {
            ["name"] = name,
            ["description"] = desc,
            ["inputSchema"] = schema,
            ["annotations"] = new JsonObject { ["readOnlyHint"] = readOnly, ["destructiveHint"] = destructive },
        };

        return new JsonArray
        {
            Tool("klemme15_status", "Return current connection state, backend, ignition status, active vehicle/model, language, and official fault database status.", Schema(new())),
            Tool("klemme15_set_language", "Switch Klemme15 diagnostic database language (en, de, or bg) and reload texts immediately.", Schema(new() { ["language"] = Prop("string", "Language code: en, de, or bg") }, "language"), readOnly: false),
            Tool("klemme15_list_ports", "List serial ports on this computer; likely K+DCAN cables are marked.", Schema(new())),
            Tool("klemme15_list_vehicles", "List supported BMW E-series families, models, and ECU modules.", Schema(new() { ["vehicle"] = Prop("string", "Optional chassis family id (e.g. E9x, E46, E60)") })),
            Tool("klemme15_connect", "Connect to a BMW via K+DCAN cable, ELM327, EDIABAS, a .k15log replay file, or the built-in demo car.", Schema(new()
            {
                ["vehicle"] = Prop("string", "Chassis family id (default E9x)"),
                ["model"] = Prop("string", "Model name, e.g. 325i, 335i, 320d"),
                ["port"] = Prop("string", "Serial port, e.g. COM3"),
                ["demo"] = Prop("boolean", "Use built-in virtual demo car instead of hardware"),
                ["ediabasPath"] = Prop("string", "Optional EDIABAS Ecu folder for SGBD mode"),
                ["elm327"] = Prop("boolean", "Treat port as ELM327 adapter (D-CAN only)"),
                ["trustDsr"] = Prop("boolean", "Refuse to run if cable DSR reports ignition off"),
                ["ecuFolder"] = Prop("string", "Optional BMW Ecu folder for official fault texts"),
                ["replayPath"] = Prop("string", "Optional .k15log session recording to replay offline"),
            }), readOnly: false),
            Tool("klemme15_disconnect", "Disconnect from the current vehicle and release the serial port.", Schema(new()), readOnly: false),
            Tool("klemme15_scan", "Run a full quick test across all modules: identify ECUs, read VIN, faults, triage advice, and Check Control messages.", Schema(new()
            {
                ["saveReportPath"] = Prop("string", "Optional path to save report (.json, .md, or .html)"),
                ["saveSnapshotPath"] = Prop("string", "Optional path to save .k15 snapshot"),
                ["snapshotNote"] = Prop("string", "Optional note attached to the saved snapshot"),
            })),
            Tool("klemme15_read_faults", "Read and explain one module's fault memory (active, history, shadow/info) with triage and troubleshooting steps.", Schema(new()
            {
                ["moduleId"] = Prop("string", "Module id, e.g. E9x.DME or DME"),
            }, "moduleId")),
            Tool("klemme15_read_live", "List or sample live parameters from the engine (or another module).", Schema(new()
            {
                ["moduleId"] = Prop("string", "Optional module id (defaults to engine)"),
                ["pids"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "Optional list of PID ids to read" },
                ["listOnly"] = Prop("boolean", "If true, only list available PIDs"),
                ["samples"] = Prop("integer", "Number of samples to read (1-20, default 1)"),
                ["intervalMs"] = Prop("integer", "Delay between samples in ms (100-5000, default 500)"),
            })),
            Tool("klemme15_read_module_readings", "Read deep module status values via EDIABAS, demo readings, or native measurement tables.", Schema(new()
            {
                ["moduleId"] = Prop("string", "Module id, e.g. E9x.DME"),
                ["filter"] = Prop("string", "Optional text filter for job title/name"),
                ["job"] = Prop("string", "Optional exact job name, e.g. STATUS_X"),
                ["listOnly"] = Prop("boolean", "If true, only list available readings"),
            }, "moduleId")),
            Tool("klemme15_check_mileage", "Read-only mileage cross-check across all answering modules vs odometer.", Schema(new()
            {
                ["odometer"] = Prop("number", "Optional dashboard odometer reading to compare"),
                ["miles"] = Prop("boolean", "True if odometer is in miles"),
            })),
            Tool("klemme15_discover_modules", "Probe unlisted bus addresses (read-only) to find extra modules (native backend only).", Schema(new())),
            Tool("klemme15_list_jobs", "List EDIABAS jobs in an SGBD file (requires EDIABAS mode).", Schema(new() { ["sgbd"] = Prop("string", "SGBD name or file") }, "sgbd")),
            Tool("klemme15_run_read_job", "Run a strictly read-only EDIABAS job (write/actuation/flash jobs are refused).", Schema(new()
            {
                ["sgbd"] = Prop("string", "SGBD name or file"),
                ["job"] = Prop("string", "Read-only job name"),
                ["arguments"] = Prop("string", "Optional semicolon-separated job arguments"),
            }, "sgbd", "job")),
            Tool("klemme15_lookup_code", "Offline fault code lookup with meaning, hints, alternatives, and troubleshooting steps.", Schema(new()
            {
                ["moduleId"] = Prop("string", "Module id, e.g. E9x.DSC"),
                ["code"] = Prop("string", "BMW or OBD-II fault code, e.g. 5E1A or P0171"),
                ["model"] = Prop("string", "Optional model name"),
                ["variant"] = Prop("string", "Optional module variant name"),
            }, "moduleId", "code")),
            Tool("klemme15_guides", "List troubleshooting guides or return the full safety warnings and steps for one guide.", Schema(new()
            {
                ["guideId"] = Prop("string", "Optional guide id"),
                ["engine"] = Prop("string", "Optional engine code"),
            })),
            Tool("klemme15_open_snapshot", "Open a .k15 snapshot file and return its manifest, modules, faults, and Check Control messages.", Schema(new() { ["path"] = Prop("string", "Path to .k15 snapshot file") }, "path")),
            Tool("klemme15_diff_snapshots", "Compare two .k15 snapshot files (cleared, new, and unchanged faults).", Schema(new()
            {
                ["beforePath"] = Prop("string", "Earlier .k15 snapshot path"),
                ["afterPath"] = Prop("string", "Later .k15 snapshot path"),
            }, "beforePath", "afterPath")),
            Tool("klemme15_inspect_recording", "Inspect a .k15log session recording.", Schema(new()
            {
                ["path"] = Prop("string", "Path to .k15log file"),
                ["includeTraffic"] = Prop("boolean", "Include full decoded request/reply transcript"),
            }, "path")),
            Tool("klemme15_list_tests", "List available guided diagnostic tests and test chains.", Schema(new())),
            Tool("klemme15_list_service_functions", "List available service functions and their input parameters.", Schema(new())),
            Tool("klemme15_clear_faults", "Safety-gated fault clear (requires confirm: true) with WriteGuard/FrmGuard checks and immediate read-back.", Schema(new()
            {
                ["moduleId"] = Prop("string", "Module id to clear (omit if all: true)"),
                ["all"] = Prop("boolean", "Clear all answering modules"),
                ["confirm"] = Prop("boolean", "Must be true to actually clear fault memory"),
            }, "confirm"), readOnly: false, destructive: true),
        };
    }

    public async ValueTask DisposeAsync() => await DisconnectInternalAsync();
}
