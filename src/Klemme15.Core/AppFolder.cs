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

namespace Klemme15.Core;

/// <summary>Where Klemme15 keeps its files on this computer: %APPDATA%/Klemme15, or the same place on macOS and Linux.</summary>
public static class AppFolder
{
    private static string? _parent;

    /// <summary>
    /// Puts everything under another folder instead. For tools that drive the app with a demo car: they save settings,
    /// rules and backups like the app does, and must not write over the ones of whoever runs them.
    /// </summary>
    public static void Use(string parent) => _parent = parent;

    /// <summary>The folder that holds Klemme15's own (and OpenHood's, its name before the rename).</summary>
    public static string Parent =>
        _parent ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create);

    /// <summary>A file or folder in Klemme15's own folder.</summary>
    public static string In(params string[] path) => Path.Combine([Parent, "Klemme15", .. path]);
}
