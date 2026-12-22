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

using System.IO.Ports;
using System.Text;
using Klemme15.Core;

namespace Klemme15.Serial;

/// <summary>
/// Listens to a wideband controller on its own serial or USB port, next to the car's cable, and keeps the latest
/// reading so live data can log it on the same timeline as the car's values. Only listens (and sends the poll text,
/// if one is set); it never talks to the car.
/// </summary>
public sealed class WidebandReader : IAsyncDisposable
{
    /// <summary>A reading older than this counts as no reading (the controller stopped sending).</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromSeconds(2);

    private readonly WidebandSetup _setup;
    private readonly SerialPort _port;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    private WidebandReading? _latest;

    private WidebandReader(WidebandSetup setup, SerialPort port)
    {
        _setup = setup;
        _port = port;
        _loop = Task.Run(() => Listen(_cts.Token));
    }

    /// <summary>Opens the port and starts listening. Throws <see cref="DiagnosticException"/> if the port can't be opened.</summary>
    public static WidebandReader Open(WidebandSetup setup)
    {
        var port = new SerialPort(setup.Port, setup.BaudRate, Parity.None, 8, StopBits.One)
        {
            ReadTimeout = 500, WriteTimeout = 500, NewLine = "\n", Encoding = Encoding.ASCII,
        };
        try { port.Open(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            port.Dispose();
            throw new DiagnosticException(CoreText.F($"Klemme15 couldn't open the wideband's port {setup.Port} ({e.Message}). Check it's the wideband's port, not the car's cable, and that no other program has it open."));
        }
        return new WidebandReader(setup, port);
    }

    /// <summary>The latest reading, or null when none has arrived in the last two seconds.</summary>
    public WidebandReading? Latest => _latest is { } r && DateTimeOffset.Now - r.At < Stale ? r : null;

    /// <summary>Lines received that held no usable reading, for the status line.</summary>
    public int Ignored { get; private set; }

    public string Port => _setup.Port;

    private void Listen(CancellationToken ct)
    {
        var poll = _setup.Poll.Length > 0 ? _setup.Poll + "\r\n" : null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (poll is not null) _port.Write(poll);
                var line = _port.ReadLine().Trim();
                if (WidebandLine.TryParse(line, _setup, DateTimeOffset.Now, out var reading)) _latest = reading;
                else if (line.Length > 0) Ignored++;
                if (poll is not null) Thread.Sleep(50);   // about 20 requests a second at most
            }
            catch (TimeoutException) { /* nothing this time; keep listening */ }
            catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                // Unplugged: Latest goes stale and live data shows no value; try again shortly.
                if (ct.WaitHandle.WaitOne(500)) return;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        try { _port.Close(); }
        catch (IOException) { /* already gone */ }
        try { await _loop.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        _port.Dispose();
        _cts.Dispose();
    }
}
