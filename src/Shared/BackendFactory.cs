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

using Klemme15.Core;
using Klemme15.Data;
using Klemme15.Protocols;
using Klemme15.Protocols.Recording;
using Klemme15.Protocols.Simulation;
using Klemme15.Protocols.Transport;
using Klemme15.Serial;
#if EDIABAS
using Klemme15.Ediabas;
#endif

namespace Klemme15;

/// <summary>Everything needed to open a diagnostic session. Shared by the app and the CLI.</summary>
public sealed record ConnectionSettings
{
    public required string VehicleId { get; init; }

    /// <summary>The specific model (e.g. "E9x-335i"). Picks the demo car; optional for a real car.</summary>
    public string? ModelId { get; init; }
    public string? Port { get; init; }
    public bool Demo { get; init; }

    /// <summary>Folder with the user's SGBD files. Set to use EDIABAS mode.</summary>
    public string? EdiabasPath { get; init; }

    /// <summary>The port is an ELM327 OBD adapter (Bluetooth or USB) instead of a K+DCAN cable. EDIABAS mode, D-CAN cars only.</summary>
    public bool Elm327 { get; init; }

    /// <summary>The cable's DSR line really reports ignition (genuine K+DCAN designs do; some clones don't).</summary>
    public bool TrustDsr { get; init; }

    public IReadOnlyList<LiveParameter> LiveFavorites { get; init; } = [];

    /// <summary>Record this session to this file (.k15log), for playing back later. Not available in EDIABAS mode.</summary>
    public string? RecordTo { get; init; }

    /// <summary>Play this recording back instead of talking to a car. Nothing is sent anywhere.</summary>
    public K15Log? Replay { get; init; }

    /// <summary>Playback speed for <see cref="Replay"/>: 1 is the speed of the original session.</summary>
    public double ReplaySpeed { get; init; } = 1;
}

public static class BackendFactory
{
#if EDIABAS
    public const bool EdiabasAvailable = true;
#else
    public const bool EdiabasAvailable = false;
#endif

    private static string AppVersion => typeof(BackendFactory).Assembly.GetName().Version?.ToString(3) ?? "";

    public static IDiagnosticBackend Create(ConnectionSettings settings, VehicleFamily vehicle, TrafficLog log, VehicleModel? model = null)
    {
        var mode = vehicle.Cable switch { "KLine" => CableMode.KLine, "KLineFast" => CableMode.KLineFast, _ => CableMode.DCan };

        if (settings.Replay is { Info.Cable: EdiabasCable } ediabasRecording)
        {
            if (string.IsNullOrWhiteSpace(settings.EdiabasPath))
                throw new DiagnosticException(CoreText.T("This recording was made in EDIABAS mode. Tick 'Use my own BMW files (EDIABAS mode)' and choose the same BMW files to play it back."));
#if EDIABAS
            return new EdiabasBackend(new EdiabasOptions
            {
                EcuPath = settings.EdiabasPath,
                ComPort = "recording",
                VinSgbds = vehicle.Modules.FirstOrDefault(m => m.IsEngine)?.Sgbd ?? [],
                LiveFavorites = settings.LiveFavorites,
                Log = log,
                Replay = ediabasRecording,
            });
#else
            throw new DiagnosticException(CoreText.T("This build of Klemme15 was made without EDIABAS mode, which this recording needs. Download a release build to play it back."));
#endif
        }

        if (settings.Replay is { } recording)
            return new NativeBackend(new LoggingTransport(new ReplayTransport(recording, settings.ReplaySpeed), log), new NativeBackendOptions
            {
                Mode = mode,
                ProbeTimeout = TimeSpan.FromMilliseconds(300),
            });

        if (settings.Elm327 && !settings.Demo && settings.Replay is null)
        {
            if (mode != CableMode.DCan)
                throw new DiagnosticException(CoreText.T("An ELM327 adapter can't talk to this car: it uses BMW's K-line, which ELM327 adapters don't support. Use a K+DCAN cable with its switch on K-line."));
        }

        if (!string.IsNullOrWhiteSpace(settings.EdiabasPath) && !settings.Demo)
        {
            if (NetworkTransport.IsNetworkAddress(settings.Port))
                throw new DiagnosticException(CoreText.T("EDIABAS mode needs a USB cable for now. Untick 'Use my own BMW files (EDIABAS mode)' to use a Wi-Fi cable."));
#if EDIABAS
            var engine = vehicle.Modules.FirstOrDefault(m => m.IsEngine);
            model ??= vehicle.Models.FirstOrDefault(m => m.Id == settings.ModelId);   // unknown stays unknown: never guess a real car's model
            var recorder = settings.RecordTo is { } ediabasFile
                ? StartRecording(ediabasFile, new K15LogInfo(AppVersion, vehicle.Id, model?.Id, EdiabasCable, DateTimeOffset.Now), log)
                : null;
            return new EdiabasBackend(new EdiabasOptions
            {
                Recorder = recorder,
                EcuPath = settings.EdiabasPath,
                ComPort = settings.Port ?? throw new DiagnosticException(CoreText.T("Choose the cable's port")),
                Elm327 = settings.Elm327,
                VinSgbds = engine?.Sgbd ?? [],
                // Klemme15 asks which modules are fitted first, so EDIABAS doesn't wait several seconds on each module the car doesn't have.
                // Not through an ELM327: Klemme15's own connection needs a K+DCAN cable.
                PresenceProbe = mode == CableMode.DCan && !settings.Elm327 ? async ct =>
                {
                    await using var native = new NativeBackend(new LoggingTransport(new SerialPortTransport(settings.Port!), log),
                        new NativeBackendOptions { Mode = CableMode.DCan, ProbeTimeout = TimeSpan.FromMilliseconds(300) });
                    await native.ConnectAsync(ct);
                    return await native.FindFittedAsync(vehicle.Modules.Select(m => m.Address).ToList(), ct);
                } : null,
                LiveFavorites = settings.LiveFavorites,
                Log = log,
            });
#else
            throw new DiagnosticException(CoreText.T("This build of Klemme15 was made without EDIABAS mode (EdiabasLib was not fetched). Download a release build to use your BMW files."));
#endif
        }

        model ??= vehicle.Models.FirstOrDefault(m => m.Id == settings.ModelId) ?? (settings.Demo ? vehicle.Models.FirstOrDefault() : null);
        ITransport transport = settings.Demo
            ? (model is not null ? VirtualCar.ForModel(model, vehicle.Modules)
               : mode == CableMode.KLine ? VirtualCar.E46_325i() : VirtualCar.E90_325i())
            : settings.Elm327
                ? ElmAdapter(settings.Port ?? throw new DiagnosticException(CoreText.T("Choose the adapter's port")))
            : NetworkTransport.IsNetworkAddress(settings.Port)
                ? new NetworkTransport(settings.Port!)
                : new SerialPortTransport(settings.Port ?? throw new DiagnosticException(CoreText.T("Choose the cable's port")))
                {
                    TrustDsrForIgnition = settings.TrustDsr,
                };

        if (settings.RecordTo is { } file)
        {
            try
            {
                var info = new K15LogInfo(AppVersion, vehicle.Id, model?.Id, mode.ToString(), DateTimeOffset.Now);
                transport = new RecordingTransport(transport, StartRecording(file, info, log));
            }
            catch (DiagnosticException)
            {
                transport.Dispose();
                throw;
            }
        }

        return new NativeBackend(new LoggingTransport(transport, log), new NativeBackendOptions
        {
            Mode = mode,
            RequireIgnition = settings.TrustDsr && !settings.Demo && !settings.Elm327,
            ProbeTimeout = TimeSpan.FromMilliseconds(settings.Demo ? 120 : settings.Elm327 ? 1500 : 300),
        });
    }

    /// <summary>The cable name a recording made in EDIABAS mode carries, so playback knows it needs the BMW files.</summary>
    public const string EdiabasCable = "Ediabas";

    private static K15LogRecorder StartRecording(string file, K15LogInfo info, TrafficLog log)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            var recorder = new K15LogRecorder(File.Create(file), info);
            log.Note($"Recording this session to {Path.GetFileName(file)}");
            return recorder;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new DiagnosticException(CoreText.F($"Klemme15 couldn't start the recording ({e.Message}). Choose another place for it, or connect without recording."));
        }
    }

    /// <summary>Klemme15's own connection through an ELM327 (no BMW files). Built into every release.</summary>
    private static ITransport ElmAdapter(string port) =>
#if EDIABAS
        new ElmTransport(port);
#else
        throw new DiagnosticException(CoreText.T("This build of Klemme15 was made without EdiabasLib, which its ELM327 support uses. Download a release build to use an ELM327 adapter."));
#endif
}
