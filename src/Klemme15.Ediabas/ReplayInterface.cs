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

using EdiabasLib;
using Klemme15.Protocols.Recording;

namespace Klemme15.Ediabas;

/// <summary>
/// Plays a session recorded in EDIABAS mode back without the car. BMW's jobs run as usual from the user's own files,
/// and every telegram they send is answered with what the car answered when the recording was made: the next matching
/// request in the recording, the way the native playback matches them. A telegram the recording doesn't have gets no
/// answer, like a module that isn't fitted. Nothing is sent anywhere.
/// </summary>
internal sealed class ReplayInterface(K15Log log) : EdInterfaceObd
{
    private int _cursor;
    private bool _connected;

    /// <summary>Telegrams the recording had no answer for.</summary>
    public int Unmatched { get; private set; }

    public override bool Connected => _connected;
    public override bool IsEcuConnected => _connected;

    public override bool InterfaceConnect()
    {
        _connected = true;
        return true;
    }

    public override bool InterfaceDisconnect()
    {
        _connected = false;
        return true;
    }

    // EdiabasLib reports a fixed value while the cable sees power; the recording was made with the ignition on.
    public override long BatteryVoltage => BatteryVoltageValue;
    public override long IgnitionVoltage => IgnitionVoltageValue;

    public override bool TransmitData(byte[] sendData, out byte[] receiveData)
    {
        receiveData = [];
        if (Answer(sendData) is { } reply)
        {
            receiveData = reply;
            return true;
        }
        Unmatched++;
        EdiabasProtected?.SetError(EdiabasNet.ErrorCodes.EDIABAS_IFH_0009);
        return false;
    }

    /// <summary>The recorded answer to the next identical request, or null when there's none (or it went unanswered).</summary>
    internal byte[]? Answer(byte[] request)
    {
        var count = log.Exchanges.Count;
        for (var k = 0; k < count; k++)
        {
            var i = (_cursor + k) % count;
            var exchange = log.Exchanges[i];
            if (!exchange.Request.AsSpan().SequenceEqual(request)) continue;
            _cursor = i + 1;
            return exchange.Replies.Count == 0 ? null : exchange.Replies.SelectMany(r => r.Data).ToArray();
        }
        return null;
    }
}
