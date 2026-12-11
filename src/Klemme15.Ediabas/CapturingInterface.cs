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

namespace Klemme15.Ediabas;

/// <summary>
/// The cable interface EDIABAS mode uses, unchanged, except that it hands each telegram and its answer to
/// <paramref name="seen"/> as it goes over the cable. Nothing is altered or delayed; the copy only feeds a capture the
/// owner asked for (a service function's "save what it sent").
/// </summary>
internal sealed class CapturingInterface(Action<byte[], byte[]?> seen) : EdInterfaceObd
{
    public override bool TransmitData(byte[] sendData, out byte[] receiveData)
    {
        var ok = base.TransmitData(sendData, out receiveData);
        try { seen(sendData, ok ? receiveData : null); }
        catch (Exception) { /* a capture must never break the job itself */ }
        return ok;
    }
}
