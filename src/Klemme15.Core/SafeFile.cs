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


using System.Text;

namespace Klemme15.Core;

/// <summary>Writes files that must survive the computer stopping a moment later: coding backups, the operation journal and settings.</summary>
public static class SafeFile
{
    /// <summary>
    /// Writes to a file next to it, waits until the disk has it, then puts it in place, so there is never a half-written file.
    /// Throws an <see cref="IOException"/> when it can't, or when the file exists and <paramref name="overwrite"/> is false.
    /// </summary>
    public static void Write(string path, string text, bool overwrite)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.UTF8.GetBytes(text));
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Where <see cref="WriteKeepingPrevious"/> leaves the version before.</summary>
    public static string Backup(string path) => path + ".bak";

    /// <summary>The same, creating the folder when needed and keeping the version before as a .bak.</summary>
    public static void WriteKeepingPrevious(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) File.Copy(path, Backup(path), overwrite: true);
        Write(path, text, overwrite: true);
    }
}
