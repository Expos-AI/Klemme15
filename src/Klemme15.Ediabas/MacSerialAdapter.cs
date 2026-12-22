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
using System.IO.Ports;
using EdiabasLib;
using Klemme15.Serial;

namespace Klemme15.Ediabas;

/// <summary>
/// EDIABAS mode with a K+DCAN cable on a Mac. EdiabasLib drives the cable through .NET's SerialPort and sets the speed
/// with SerialPort.BaudRate, which macOS refuses for 10,400 baud (dotnet/runtime#43719), so every K-line job that
/// needs that speed failed on a Mac. This opens the port itself and hands EdiabasLib the same send, receive and line
/// controls through the hooks EdInterfaceObd provides for other interfaces, setting speeds macOS doesn't list with the
/// IOSSIOSPEED ioctl (<see cref="MacSerialSpeed"/>), which was confirmed on a real Mac for native mode in issue #40.
/// </summary>
/// <remarks>
/// Sending and receiving follow EdiabasLib's own serial code: the same byte timing, the DTR pulse around a telegram,
/// the cable's echo left for EdiabasLib to strip, and break for the wake-up patterns. Pulses are left to EdiabasLib's
/// fallback, which uses break.
/// </remarks>
internal sealed class MacSerialAdapter(EdiabasNet ediabas, string portName) : IDisposable
{
    private SerialPort? _port;
    private int _baud = 9600;
    private int _dataBits = 8;
    private EdInterfaceObd.SerialParity _parity = EdInterfaceObd.SerialParity.None;

    /// <summary>True on a Mac with a cable (not an ELM327): the case EdiabasLib's own serial code can't handle.</summary>
    public static bool Needed(bool elm327) => OperatingSystem.IsMacOS() && !elm327;

    public void Hook(EdInterfaceObd iface)
    {
        iface.InterfaceConnectFunc = Connect;
        iface.InterfaceDisconnectFunc = Disconnect;
        iface.InterfaceSetConfigFunc = SetConfig;
        iface.InterfaceSetDtrFunc = dtr => Try(p => p.DtrEnable = dtr);
        iface.InterfaceSetRtsFunc = rts => Try(p => p.RtsEnable = rts);
        iface.InterfaceGetDsrFunc = GetDsr;
        iface.InterfaceSetBreakFunc = on => Try(p => { if (!UnixBreak.TrySet(p, on)) p.BreakState = on; });
        iface.InterfacePurgeInBufferFunc = () => Try(p => p.DiscardInBuffer());
        iface.InterfaceSendDataFunc = Send;
        iface.InterfaceReceiveDataFunc = Receive;
    }

    private bool Connect(string port, object parameter)
    {
        if (_port is { IsOpen: true }) return true;
        try
        {
            _port = new SerialPort(portName, 9600, Parity.None, 8, StopBits.One)
            {
                Handshake = Handshake.None, DtrEnable = false, RtsEnable = false, ReadTimeout = 1,
            };
            _port.Open();
            (_baud, _dataBits, _parity) = (9600, 8, EdInterfaceObd.SerialParity.None);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            ediabas.LogFormat(EdiabasNet.EdLogLevel.Ifh, "Mac serial: couldn't open {0}: {1}", portName, e.Message);
            Disconnect();
            return false;
        }
    }

    private bool Disconnect()
    {
        try { _port?.Dispose(); }
        catch (IOException) { /* the cable is already gone */ }
        _port = null;
        return true;
    }

    private EdInterfaceObd.InterfaceErrorResult SetConfig(EdInterfaceObd.Protocol protocol, int baud, int dataBits, EdInterfaceObd.SerialParity parity, bool allowBitBang)
    {
        if (_port is not { IsOpen: true } p) return EdInterfaceObd.InterfaceErrorResult.ConfigError;
        try
        {
            // Every termios change resets a speed set by ioctl, so the speed comes last.
            p.DataBits = dataBits;
            p.Parity = parity switch
            {
                EdInterfaceObd.SerialParity.Odd => Parity.Odd,
                EdInterfaceObd.SerialParity.Even => Parity.Even,
                EdInterfaceObd.SerialParity.Mark => Parity.Mark,
                EdInterfaceObd.SerialParity.Space => Parity.Space,
                _ => Parity.None,
            };
            if (MacSerialSpeed.IsStandard(baud)) p.BaudRate = baud;
            else MacSerialSpeed.Apply(p, baud);
            (_baud, _dataBits, _parity) = (baud, dataBits, parity);
            return EdInterfaceObd.InterfaceErrorResult.NoError;
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or PlatformNotSupportedException)
        {
            ediabas.LogFormat(EdiabasNet.EdLogLevel.Ifh, "Mac serial: couldn't set {0} baud: {1}", baud, e.Message);
            return EdInterfaceObd.InterfaceErrorResult.ConfigError;
        }
    }

    private bool GetDsr(out bool dsr)
    {
        dsr = false;
        if (_port is not { IsOpen: true } p) return false;
        try { dsr = p.DsrHolding; return true; }
        catch (Exception e) when (e is IOException or InvalidOperationException) { return false; }
    }

    private bool Try(Action<SerialPort> action)
    {
        if (_port is not { IsOpen: true } p) return false;
        try { action(p); return true; }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException) { return false; }
    }

    /// <summary>Milliseconds one byte takes on the line at the current settings (start, data, parity, stop).</summary>
    private double ByteTime => 1000.0 / _baud * (_parity == EdInterfaceObd.SerialParity.None ? _dataBits + 2 : _dataBits + 3);

    private bool Send(byte[] data, int length, bool setDtr, double dtrTimeCorrection)
    {
        if (_port is not { IsOpen: true } p) return false;
        try
        {
            if (setDtr)
            {
                // The cable sends while DTR is high: hold it for the whole telegram, then drop it.
                var hold = Stopwatch.Frequency / 1000.0 * (dtrTimeCorrection + ByteTime * length);
                p.DtrEnable = true;
                var start = Stopwatch.GetTimestamp();
                p.Write(data, 0, length);
                while (Stopwatch.GetTimestamp() - start < hold) { }
                p.DtrEnable = false;
            }
            else
            {
                p.Write(data, 0, length);
                var wait = (int)(ByteTime * length);
                if (wait > 10) Thread.Sleep(wait);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException) { return false; }
    }

    private bool Receive(byte[] data, int offset, int length, int timeout, int timeoutTelEnd, EdiabasNet? log)
    {
        if (_port is not { IsOpen: true } p) return false;
        try
        {
            // Wait for the first byte, then for the rest until the line has been quiet for timeoutTelEnd.
            var clock = Stopwatch.StartNew();

            while (p.BytesToRead == 0)
            {
                if (clock.ElapsedMilliseconds > timeout) return false;
                Thread.Sleep(1);
            }
            var received = 0;
            clock.Restart();
            while (received < length)
            {
                var now = p.BytesToRead;
                if (now > 0)
                {
                    received += p.Read(data, offset + received, Math.Min(now, length - received));
                    clock.Restart();
                    continue;
                }
                if (clock.ElapsedMilliseconds > timeoutTelEnd) break;
                Thread.Sleep(1);
            }
            log?.LogData(EdiabasNet.EdLogLevel.Ifh, data, offset, received, "Rec ");
            return received >= length;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException) { return false; }
    }

    public void Dispose() => Disconnect();
}
