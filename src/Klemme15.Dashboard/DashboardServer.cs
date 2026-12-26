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
using System.Net;
using System.Text;
using System.Text.Json;
using Klemme15.Core;

namespace Klemme15.Dashboard;

public sealed record DashboardOptions(int HttpPort = 8080, string? MqttHost = null, int MqttPort = 1883,
    string MqttTopic = "klemme15", string? MqttUser = null, string? MqttPass = null, double IntervalSeconds = 1, string? CarName = null,
    bool AllowCrossOrigin = false, IReadOnlyList<string>? HostNames = null);

/// <summary>
/// Headless mode: polls the car's live values on a timer and serves them as JSON over HTTP (for Grafana, a web
/// dashboard or a phone) and optionally publishes each value to an MQTT broker. Read-only; it never writes to the car.
/// Meant to run on a Raspberry Pi left plugged into the OBD port: <c>klemme15 serve</c>.
/// </summary>
public sealed class DashboardServer(IDiagnosticBackend backend, EcuDefinition engine, IReadOnlyList<LiveParameter> parameters,
    DashboardOptions options, TrafficLog? log = null, IFaultCodeDatabase? codes = null)
{
    private readonly object _gate = new();
    private IReadOnlyList<LiveValue> _latest = [];
    private DateTimeOffset _at;
    private long _reads, _errors;
    private string? _lastError, _mqttError;

    /// <summary>Where the server tells the person who started it what's going on: its address, a broker that can't be reached.</summary>
    public Action<string>? Status { get; init; }

    /// <summary>In the reader's language on the screen, in English in the log, which goes into bug reports.</summary>
    private void Tell(Func<string> text) { log?.Note("Dashboard: " + CoreText.InEnglish(text)); Status?.Invoke(text()); }

    public async Task RunAsync(CancellationToken ct)
    {
        using var http = Listen(out var thisComputerOnly);
        Tell(() => CoreText.F($"serving http://localhost:{options.HttpPort}/ (dashboard; endpoints: /live.json /faults /health /info /classic)"));
        var local = thisComputerOnly;
        Tell(() => local
            ? CoreText.F($"only this computer can open it. For your phone, start Klemme15 once as administrator, or allow it for good with: netsh http add urlacl url=http://+:{options.HttpPort}/ user=%USERNAME%")
            : CoreText.F($"on your phone (same Wi-Fi), open http://<this computer's address>:{options.HttpPort}/"));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var serving = ServeHttpAsync(http, stop.Token);
        var publishing = PublishAsync(stop.Token);
        try
        {
            var interval = TimeSpan.FromSeconds(Math.Max(0.2, options.IntervalSeconds));
            while (!ct.IsCancellationRequested)
            {
                var start = DateTimeOffset.UtcNow;
                try
                {
                    var values = await backend.ReadLiveAsync(engine, parameters, ct);
                    lock (_gate) { _latest = values; _at = DateTimeOffset.UtcNow; _reads++; _lastError = null; }
                    _fresh.Release();
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                // Whatever goes wrong with one reading (a pulled cable gives several kinds of error), the next one is tried.
                catch (Exception e)
                {
                    lock (_gate) { _errors++; _lastError = e.Message; }
                }
                var wait = interval - (DateTimeOffset.UtcNow - start);
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            }
        }
        catch (OperationCanceledException) { }
        stop.Cancel();
        http.Close();
        await Task.WhenAll(serving, publishing);
    }

    private HttpListener Listen(out bool thisComputerOnly)
    {
        thisComputerOnly = false;
        var http = new HttpListener();
        http.Prefixes.Add($"http://+:{options.HttpPort}/");
        try { http.Start(); return http; }
        catch (HttpListenerException e) when (OperatingSystem.IsWindows() && e.ErrorCode == 5) { }   // Windows lets only an administrator serve other devices
        catch (Exception e) when (e is HttpListenerException or System.Net.Sockets.SocketException) { throw CantListen(e); }
        ((IDisposable)http).Dispose();
        thisComputerOnly = true;
        http = new HttpListener();
        http.Prefixes.Add($"http://localhost:{options.HttpPort}/");
        try { http.Start(); return http; }
        catch (Exception e) when (e is HttpListenerException or System.Net.Sockets.SocketException) { throw CantListen(e); }
    }

    private DiagnosticException CantListen(Exception e) =>
        new(CoreText.F($"The dashboard can't use port {options.HttpPort} ({e.Message.TrimEnd('.')}). Another program may be using it: choose another one with --http."), e);

    private readonly SemaphoreSlim _fresh = new(0);

    /// <summary>How long to wait before trying a broker that couldn't be reached again.</summary>
    public TimeSpan BrokerRetry { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Publishes each reading to the broker, and connects again whenever that fails (the broker restarted, the network was
    /// away). It never holds up the readings or the web page.
    /// </summary>
    private async Task PublishAsync(CancellationToken ct)
    {
        if (options.MqttHost is not { Length: > 0 } host) return;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var mqtt = new MqttPublisher(host, options.MqttPort, "klemme15", options.MqttUser, options.MqttPass);
                await mqtt.ConnectAsync(ct);
                lock (_gate) _mqttError = null;
                Tell(() => CoreText.F($"connected to MQTT broker {host}:{options.MqttPort}"));
                while (true)
                {
                    // Nothing new for 30 seconds (the car is asleep): a ping keeps the connection open.
                    if (!await _fresh.WaitAsync(TimeSpan.FromSeconds(30), ct)) { await mqtt.PingAsync(ct); continue; }
                    while (_fresh.Wait(0)) { }   // only the newest reading is worth sending
                    IReadOnlyList<LiveValue> values;
                    lock (_gate) values = _latest;
                    foreach (var v in values)
                        if (v.Value is { } value && double.IsFinite(value))
                            await mqtt.PublishAsync($"{options.MqttTopic}/{v.Parameter.Id}", value.ToString(CultureInfo.InvariantCulture), ct: ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                bool news;
                lock (_gate) { news = _mqttError != e.Message; _mqttError = e.Message; }
                if (news) Tell(() => CoreText.F($"MQTT broker {host}:{options.MqttPort}: {e.Message.TrimEnd('.')}. Trying again every {BrokerRetry.TotalSeconds:0} seconds."));
            }
            try { await Task.Delay(BrokerRetry, ct); } catch (OperationCanceledException) { return; }
        }
    }

    // Endings home routers and mDNS use, which nobody can register on the internet.
    private static readonly string[] HomeEndings = [".local", ".localhost", ".lan", ".home", ".internal", ".intranet", ".localdomain", ".home.arpa", ".fritz.box"];

    /// <summary>
    /// Whether the name a browser opened the page by belongs to the home network. A web page elsewhere can point its own
    /// domain name at this computer's address (DNS rebinding) and then read everything here as if it were the same site;
    /// the name it asked for gives it away. Addresses, names without a dot, home network names and <c>--host</c> names pass.
    /// </summary>
    public static bool IsHomeName(string? hostHeader, IReadOnlyList<string>? alsoAllowed = null)
    {
        if (string.IsNullOrWhiteSpace(hostHeader)) return false;
        var host = hostHeader.Trim();
        if (host.StartsWith('[')) return host.IndexOf(']') is > 0 and var end && IPAddress.TryParse(host[1..end], out _);
        if (host.LastIndexOf(':') is >= 0 and var colon) host = host[..colon];
        host = host.TrimEnd('.');
        if (host.Length == 0) return false;
        return IPAddress.TryParse(host, out _) || !host.Contains('.')
            || HomeEndings.Any(e => host.EndsWith(e, StringComparison.OrdinalIgnoreCase))
            || alsoAllowed?.Any(n => n.Equals(host, StringComparison.OrdinalIgnoreCase)) == true;
    }

    private async Task ServeHttpAsync(HttpListener http, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await http.GetContextAsync(); }
            catch (Exception) { break; }   // listener closed
            _ = Task.Run(() => Respond(context), ct);
        }
    }

    private void Respond(HttpListenerContext context)
    {
        try
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            if (!options.AllowCrossOrigin && !IsHomeName(context.Request.UserHostName, options.HostNames))
            {
                Send(context, 403, "text/plain; charset=utf-8", "Klemme15 doesn't know this name for the computer it runs on. Open it by its address, or start it with --host and this name.");
                return;
            }
            if (context.Request.HttpMethod is not ("GET" or "HEAD")) { Send(context, 405, "text/plain; charset=utf-8", "This server only reads."); return; }
            var (body, type) = context.Request.Url?.AbsolutePath switch
            {
                "/" or "/index.html" => (Asset("index.html") is { } page ? PageTexts.Fill(page) : ClassicHtml(), "text/html; charset=utf-8"),
                "/dashboard.js" => (Asset("dashboard.js") ?? "", "text/javascript; charset=utf-8"),
                "/classic" => (ClassicHtml(), "text/html; charset=utf-8"),
                "/health" => (Health(), "application/json"),
                "/faults" => (FaultsJson(), "application/json"),
                "/info" => (InfoJson(), "application/json"),
                _ => (LiveJson(), "application/json"),
            };
            // No cross-origin access: otherwise any web page open on a phone or laptop on the same network could read
            // the car's values and faults from this server. The dashboard page itself is served from here, so it
            // doesn't need it; Grafana and Home Assistant fetch from their own server, where it doesn't apply.
            if (options.AllowCrossOrigin) context.Response.Headers["Access-Control-Allow-Origin"] = "*";   // only when asked: serve --cors
            context.Response.Headers["Cache-Control"] = "no-store";
            // The pages load only what this server sends and can't pass anything on to another one.
            context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            Send(context, 200, type, body);
        }
        catch (Exception) { /* client went away */ }
        finally { try { context.Response.Close(); } catch { /* ignore */ } }
    }

    private static void Send(HttpListenerContext context, int status, string type, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Response.StatusCode = status;
        context.Response.ContentType = type;
        context.Response.ContentLength64 = bytes.Length;
        if (context.Request.HttpMethod != "HEAD") context.Response.OutputStream.Write(bytes);
    }

    /// <summary>
    /// name, unit, state, priority and advice are the same in every language, for scripts; label, unitLabel, stateLabel
    /// and priorityLabel are what the page shows.
    /// </summary>
    private string LiveJson()
    {
        IReadOnlyList<LiveValue> values; DateTimeOffset at;
        lock (_gate) { values = _latest; at = _at; }
        var sb = new StringBuilder("{\"time\":\"").Append(at.ToString("o")).Append("\",\"values\":{");
        for (var i = 0; i < values.Count; i++)
        {
            var v = values[i];
            sb.Append(i > 0 ? "," : "").Append(JsonSerializer.Serialize(v.Parameter.Id)).Append(":{\"value\":")
              .Append(v.Value is { } number && double.IsFinite(number) ? number.ToString(CultureInfo.InvariantCulture) : "null")
              .Append(",\"unit\":").Append(JsonSerializer.Serialize(v.Parameter.Unit))
              .Append(",\"name\":").Append(JsonSerializer.Serialize(v.Parameter.Name))
              .Append(",\"label\":").Append(JsonSerializer.Serialize(CoreText.T(v.Parameter.Name)))
              .Append(",\"unitLabel\":").Append(JsonSerializer.Serialize(DisplayUnits.Name(v.Parameter.Unit))).Append('}');
        }
        return sb.Append("}}").ToString();
    }

    private string Health()
    {
        lock (_gate)
            return JsonSerializer.Serialize(new { ok = _lastError is null, reads = _reads, errors = _errors, lastError = _lastError, mqttError = _mqttError, lastUpdate = _at.ToString("o") });
    }

    private readonly object _faultsGate = new();
    private string? _faultsJson;
    private DateTimeOffset _faultsAt;

    /// <summary>The engine's faults, read at most every 10 seconds however often the page asks, so requests can't flood the bus.</summary>
    private string FaultsJson()
    {
        // One at a time: several pages asking at once wait for the same reading instead of each starting their own.
        lock (_faultsGate)
        {
            if (_faultsJson is { } cached && DateTimeOffset.UtcNow - _faultsAt < TimeSpan.FromSeconds(10)) return cached;
            _faultsJson = ReadFaultsJson();
            _faultsAt = DateTimeOffset.UtcNow;
            return _faultsJson;
        }
    }

    private string ReadFaultsJson()
    {
        try
        {
            var faults = backend.ReadFaultsAsync(engine).GetAwaiter().GetResult();
            if (codes is not null) faults = new VehicleScanner(backend, codes).Describe(faults, engine, null);
            return JsonSerializer.Serialize(faults.Select(f =>
            {
                var verdict = FaultTriage.Assess(f);
                return new { code = f.Code, state = f.State.ToString(), description = f.Description is null ? null : f.ShownDescription, priority = verdict.Priority.ToString(), advice = verdict.Advice, stateLabel = f.MemoryLabel, priorityLabel = CoreText.T(verdict.Label) };
            }));
        }
        catch (Exception e) { return JsonSerializer.Serialize(new { error = e.Message }); }
    }

    private static readonly Dictionary<string, string?> Assets = new();

    /// <summary>A file of the phone dashboard, embedded in this assembly.</summary>
    public static string? Asset(string name)
    {
        lock (Assets)
        {
            if (Assets.TryGetValue(name, out var cached)) return cached;
            using var stream = typeof(DashboardServer).Assembly.GetManifestResourceStream($"Klemme15.Dashboard.{name}");
            string? text = null;
            if (stream is not null) { using var reader = new StreamReader(stream); text = reader.ReadToEnd(); }
            Assets[name] = text;
            return text;
        }
    }

    private string InfoJson() => JsonSerializer.Serialize(new
    {
        car = options.CarName,
        interval = options.IntervalSeconds,
        version = $"Klemme15 {typeof(DashboardServer).Assembly.GetName().Version?.ToString(3)}",
        parameters = parameters.Select(p => new { id = p.Id, name = p.Name, unit = p.Unit }),
    });

    /// <summary>The original single-table page, kept for very old browsers.</summary>
    private string ClassicHtml()
    {
        static string H(string s) => System.Net.WebUtility.HtmlEncode(s);
        var rows = string.Join("", parameters.Select(p => $"<tr><td>{H(CoreText.T(p.Name))}</td><td id=\"{H(p.Id)}\">-</td><td>{H(DisplayUnits.Name(p.Unit))}</td></tr>"));
        const string css = "body{font-family:system-ui,sans-serif;margin:2rem;background:#121a23;color:#dce3ea}"
            + "h1{font-size:1.2rem}table{border-collapse:collapse;width:100%;max-width:480px}"
            + "td{padding:.4rem .6rem;border-bottom:1px solid #2a3746}td:nth-child(2){text-align:right;font-variant-numeric:tabular-nums;font-weight:600}"
            + "td:nth-child(3){color:#8796a5;width:4rem}";
        const string js = "async function tick(){try{const r=await fetch('/live.json');const d=await r.json();"
            + "for(const k in d.values){const e=document.getElementById(k);if(e)e.textContent=(d.values[k].value==null?'-':d.values[k].value);}}catch(e){}}"
            + "setInterval(tick,1000);tick();";
        return $"<!doctype html><html lang=\"{CoreText.Language}\"><head><meta charset=\"utf-8\"><title>Klemme15</title>"
            + "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><style>" + css + "</style></head>"
            + "<body><h1>" + H(CoreText.T("Klemme15 live data")) + "</h1><table>" + rows + "</table><script>" + js + "</script></body></html>";
    }
}
