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

#if EDIABAS
using System.IO.Ports;
using EdiabasLib;
using Klemme15.Core;
using Klemme15.Ediabas;
using Klemme15.Protocols.Transport;

namespace Klemme15;

/// <summary>
/// Klemme15's own D-CAN connection through an ELM327 adapter instead of a K+DCAN cable, so no BMW files are needed.
/// Klemme15 speaks BMW-FAST telegrams as it does to a cable; EdiabasLib's ELM327 code (EdElmInterface) sets the
/// adapter up for BMW's D-CAN and turns each telegram into CAN frames and the answers back into telegrams. No BMW
/// file is involved. D-CAN cars only, and slower than a cable: an ELM327 waits about a second for a module that isn't
/// there, and it can't send to every module at once, so the quick test asks them one by one.
/// </summary>
public sealed class ElmTransport(string portName, int baudRate = 38400) : ITransport
{
    private SerialPort? _port;
    private PortStream? _stream;
    private EdElmInterface? _elm;
    private readonly Queue<byte> _pending = new();

    public string Name => $"ELM327 on {portName}";
    public bool IsOpen => _elm is not null;
    public bool? IgnitionOn => null;

    public void Open()
    {
        if (_elm is not null) return;
        try
        {
            _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One) { Handshake = Handshake.None, ReadTimeout = 2000, WriteTimeout = 2000 };
            _port.Open();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            Close();
            throw new DiagnosticException(CoreText.F($"Klemme15 couldn't open {portName} ({e.Message}). Check it's the adapter's port (for Bluetooth, the outgoing one) and that no other program has it open."));
        }
        _stream = new PortStream(_port);
        _elm = new EdElmInterface(null, _stream, _stream);
        if (!_elm.Elm327Init())
        {
            Close();
            throw new DiagnosticException(CoreText.F($"The adapter on {portName} didn't answer like an ELM327. Check it's switched on and paired, and try again; some cheap clones can't do BMW's D-CAN, and another adapter often works."));
        }
    }

    public void Close()
    {
        try { _elm?.Dispose(); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        _elm = null;
        try { _port?.Dispose(); } catch (IOException) { }
        _port = null;
        _stream = null;
        _pending.Clear();
    }

    public void Dispose() => Close();

    // A cable's serial settings and lines mean nothing to an ELM327: it sets its own CAN speed.
    public void Configure(int baudRate, SerialParity parity) { }
    public void SetBreak(bool on) { }
    public void SetDtr(bool on) { }
    public void SetRts(bool on) { }

    public void Write(ReadOnlySpan<byte> data)
    {
        if (_elm is not { } elm) throw new DiagnosticException(CoreText.T("The ELM327 adapter isn't connected."));
        var telegram = data.ToArray();
        // The adapter takes one request at a time; wait briefly if it's still busy with the last.
        for (var i = 0; i < 50 && !elm.InterfaceSendData(telegram, telegram.Length, false, 0); i++) Thread.Sleep(20);
    }

    /// <summary>Hands back one answer telegram at a time, as the adapter turns it back into BMW-FAST.</summary>
    public int Read(Span<byte> buffer, TimeSpan timeout)
    {
        if (_pending.Count == 0 && !ReceiveTelegram(timeout)) return 0;
        var n = 0;
        while (n < buffer.Length && _pending.Count > 0) buffer[n++] = _pending.Dequeue();
        return n;
    }

    private bool ReceiveTelegram(TimeSpan timeout)
    {
        if (_elm is not { } elm) return false;
        // EdElmInterface adds a second of its own on top of the wait it's given; take it off again.
        var wait = (int)Math.Max(1, timeout.TotalMilliseconds) - 1000;
        var header = new byte[4];
        if (!elm.InterfaceReceiveData(header, 0, 3, wait, wait, null!)) return false;
        var length = header[0] & 0x3F;
        var headerLength = 3;
        if (length == 0)
        {
            if (!elm.InterfaceReceiveData(header, 3, 1, 500 - 1000, 500 - 1000, null!)) return false;
            length = header[3];
            headerLength = 4;
        }
        var rest = new byte[length + 1];   // the data and the checksum
        if (!elm.InterfaceReceiveData(rest, 0, rest.Length, 500 - 1000, 500 - 1000, null!)) return false;
        for (var i = 0; i < headerLength; i++) _pending.Enqueue(header[i]);
        foreach (var b in rest) _pending.Enqueue(b);
        return true;
    }

    public void DiscardInput()
    {
        _pending.Clear();
        _elm?.InterfacePurgeInBuffer();
    }
}
#endif
