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
using System.Reflection;
using System.Runtime.InteropServices;
using Klemme15.Core;

namespace Klemme15.Serial;

/// <summary>
/// Sets a serial speed macOS's termios doesn't list, such as the 10,400 baud of K-line OBD-II. .NET's SerialPort only
/// accepts the standard speeds on macOS and throws ArgumentException for the rest (dotnet/runtime#43719), which broke
/// live data and engine faults on K-line cars on a Mac (issue #40). macOS sets any speed with the IOSSIOSPEED ioctl
/// instead, applied after every other line setting because a termios change resets it. This is how other serial tools
/// on macOS set custom speeds; it still needs confirming with a K+DCAN cable on a Mac.
/// </summary>
public static class MacSerialSpeed
{
    // _IOW('T', 2, speed_t). speed_t is 8 bytes on 64-bit macOS; some tools use the 4-byte form, so both are tried.
    private const nuint IossioSpeed8 = 0x80085402;
    private const nuint IossioSpeed4 = 0x80045402;

    private static readonly int[] Standard = [50, 75, 110, 134, 150, 200, 300, 600, 1200, 1800, 2400, 4800, 7200, 9600, 14400, 19200, 28800, 38400, 57600, 76800, 115200, 230400];

    public static bool IsStandard(int baud) => Array.IndexOf(Standard, baud) >= 0;

    /// <summary>Applies <paramref name="baud"/> to an open port. Throws PlatformNotSupportedException when macOS refuses it.</summary>
    public static void Apply(SerialPort port, int baud)
    {
        var fd = FileDescriptor(port);
        if (fd < 0 || !(TrySet(fd, IossioSpeed8, (ulong)baud) || TrySet(fd, IossioSpeed4, (uint)baud)))
            throw new PlatformNotSupportedException(
                CoreText.F($"macOS wouldn't set the cable to {baud} baud. That's the speed generic OBD-II uses on K-line cars (E46 and older), so the engine's faults and live data can't be read this way on this Mac. Windows and Linux aren't affected. Please tell us in an issue, with your Mac model and cable."));
    }

    // .NET keeps the descriptor in SerialStream's private _handle; fall back to its first SafeHandle field.
    internal static int FileDescriptor(SerialPort port)
    {
        var stream = port.BaseStream;
        var fields = stream.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
        var field = fields.FirstOrDefault(f => f.Name == "_handle" && typeof(SafeHandle).IsAssignableFrom(f.FieldType))
                    ?? fields.FirstOrDefault(f => typeof(SafeHandle).IsAssignableFrom(f.FieldType));
        return field?.GetValue(stream) is SafeHandle { IsInvalid: false, IsClosed: false } h ? (int)h.DangerousGetHandle() : -1;
    }

    private static bool TrySet(int fd, nuint request, ulong speed)
    {
        // ioctl is variadic. On Apple silicon variadic arguments go on the stack, so the six unused register
        // arguments push the speed pointer there; on Intel Macs it's an ordinary third argument.
        try
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? IoctlArm64(fd, request, 0, 0, 0, 0, 0, 0, ref speed) == 0
                : IoctlX64(fd, request, ref speed) == 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    private static bool TrySet(int fd, nuint request, uint speed)
    {
        try
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? IoctlArm64(fd, request, 0, 0, 0, 0, 0, 0, ref speed) == 0
                : IoctlX64(fd, request, ref speed) == 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int IoctlX64(int fd, nuint request, ref ulong speed);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int IoctlX64(int fd, nuint request, ref uint speed);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int IoctlArm64(int fd, nuint request, nint a2, nint a3, nint a4, nint a5, nint a6, nint a7, ref ulong speed);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern int IoctlArm64(int fd, nuint request, nint a2, nint a3, nint a4, nint a5, nint a6, nint a7, ref uint speed);
}
