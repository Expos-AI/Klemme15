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
using System.Runtime.InteropServices;

namespace Klemme15.Serial;

/// <summary>
/// Holds the line low and lets it go again on macOS and Linux. .NET's SerialPort.BreakState can't: there, setting it sends
/// one break of the system's own length and waits for it, and clearing it does nothing. The engine computer's wake-up on
/// K-line cars needs exactly 25 ms, or 200 ms per bit. In the traffic log of issue #40 (a Mac) the request after the
/// wake-up went out 805 ms after the line was set up instead of 400, so the 25 ms pulse had lasted about 0.4 s.
/// The TIOCSBRK and TIOCCBRK calls do what BreakState does on Windows. Confirmed on a Mac with a 2005 E46 330i, whose
/// engine computer answered the 5-baud wake-up (issue #52).
/// </summary>
public static class UnixBreak
{
    /// <summary>The ioctl number: _IO('t', 123) and _IO('t', 122) on macOS, 0x5427 and 0x5428 on Linux (x64 and Arm).</summary>
    internal static nuint Request(bool macOs, bool on) => (macOs, on) switch
    {
        (true, true) => 0x2000747B,
        (true, false) => 0x2000747A,
        (false, true) => 0x5427,
        (false, false) => 0x5428,
    };

    /// <summary>False when the system or the driver doesn't take the call.</summary>
    public static bool TrySet(SerialPort port, bool on)
    {
        var fd = MacSerialSpeed.FileDescriptor(port);
        try { return fd >= 0 && Ioctl(fd, Request(OperatingSystem.IsMacOS(), on), 0) == 0; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    // Neither call reads its argument, so it doesn't matter that Apple silicon passes variadic arguments another way.
    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int Ioctl(int fd, nuint request, nint unused);
}
