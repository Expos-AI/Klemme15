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
using EdiabasLib;

namespace Klemme15.Ediabas;

/// <summary>
/// Lets EDIABAS mode talk through an ELM327 OBD adapter (Bluetooth, which Windows shows as a COM port, or USB)
/// instead of a K+DCAN cable. EdiabasLib already speaks ELM327 (EdElmInterface: it sets the adapter up for BMW's
/// D-CAN and turns EDIABAS's telegrams into ELM commands), but on desktop systems it only offers it over Wi-Fi. This
/// hands it a serial port instead, through the hooks EdInterfaceObd provides for exactly that. D-CAN cars only: an
/// ELM327 can't do BMW's K-line.
/// </summary>
internal sealed class Elm327Adapter(EdiabasNet ediabas, string portName, int baudRate) : IDisposable
{
    /// <summary>Most ELM327 adapters on USB run at 38400 baud. Bluetooth ones ignore the setting.</summary>
    public const int DefaultBaudRate = 38400;

    private readonly ManualResetEvent _cancel = new(false);
    private SerialPort? _port;
    private PortStream? _stream;
    private EdElmInterface? _elm;

    /// <summary>Points the interface's connect, send and receive at this adapter.</summary>
    public void Hook(EdInterfaceObd iface)
    {
        iface.InterfaceConnectFunc = Connect;
        iface.InterfaceDisconnectFunc = Disconnect;
        iface.InterfaceTransmitCancelFunc = cancel => { if (cancel) _cancel.Set(); else _cancel.Reset(); return true; };
        // EDIABAS asks for BMW-FAST at 115200 8N1; the adapter handles the CAN side itself.
        iface.InterfaceSetConfigFunc = (protocol, baud, dataBits, parity, _) =>
            _elm is null || protocol != EdInterfaceObd.Protocol.Uart || baud != 115200 || dataBits != 8 || parity != EdInterfaceObd.SerialParity.None
                ? EdInterfaceObd.InterfaceErrorResult.ConfigError
                : EdInterfaceObd.InterfaceErrorResult.NoError;
        iface.InterfaceSetDtrFunc = _ => _elm is not null;
        iface.InterfaceSetRtsFunc = _ => _elm is not null;
        iface.InterfaceGetDsrFunc = (out bool dsr) => { dsr = true; return _elm is not null; };
        iface.InterfaceSetBreakFunc = _ => false;
        iface.InterfaceSetInterByteTimeFunc = _ => true;
        iface.InterfaceSetCanIdsFunc = (_, _, _) => true;
        iface.InterfacePurgeInBufferFunc = () => _elm?.InterfacePurgeInBuffer() ?? false;
        iface.InterfaceAdapterEchoFunc = () => false;
        iface.InterfaceHasPreciseTimeoutFunc = () => false;
        iface.InterfaceHasAutoBaudRateFunc = () => false;
        iface.InterfaceHasAutoKwp1281Func = () => false;
        iface.InterfaceHasIgnitionStatusFunc = () => false;
        iface.InterfaceSendDataFunc = (data, length, setDtr, correction) => _elm is { } elm && elm.InterfaceSendData(data, length, setDtr, correction);
        iface.InterfaceReceiveDataFunc = (data, offset, length, timeout, telEnd, log) => _elm is { } elm && elm.InterfaceReceiveData(data, offset, length, timeout, telEnd, log);
        iface.InterfaceSendPulseFunc = (_, _, _, _, _, _) => false;
    }

    private bool Connect(string port, object parameter)
    {
        if (_elm is not null) return true;
        try
        {
            _cancel.Reset();
            _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One) { Handshake = Handshake.None, ReadTimeout = 2000, WriteTimeout = 2000 };
            _port.Open();
            _stream = new PortStream(_port);
            _elm = new EdElmInterface(ediabas, _stream, _stream, _cancel);
            if (_elm.Elm327Init()) return true;
            ediabas.LogString(EdiabasNet.EdLogLevel.Ifh, "ELM327: the adapter didn't answer its setup commands");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException)
        {
            ediabas.LogFormat(EdiabasNet.EdLogLevel.Ifh, "ELM327: couldn't open {0}: {1}", portName, e.Message);
        }
        Disconnect();
        return false;
    }

    private bool Disconnect()
    {
        _elm?.Dispose();
        _elm = null;
        try { _port?.Dispose(); }
        catch (IOException) { /* the adapter is already gone */ }
        _port = null;
        _stream = null;
        return true;
    }

    public void Dispose()
    {
        Disconnect();
        _cancel.Dispose();
    }

    /// <summary>
    /// A serial port as a stream EdElmInterface can use: it asks a stream's Length whether data is waiting, which a
    /// SerialPort's own stream doesn't support, so Length here is the number of bytes waiting.
    /// </summary>
    private sealed class PortStream(SerialPort port) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => port.IsOpen ? port.BytesToRead : 0;
        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            try { return port.Read(buffer, offset, count); }
            catch (TimeoutException) { return 0; }
        }

        public override void Write(byte[] buffer, int offset, int count) => port.Write(buffer, offset, count);
        public override void Flush() => port.BaseStream.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
