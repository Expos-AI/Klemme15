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

using Avalonia.Media;

namespace Klemme15.App.Services;

/// <summary>
/// The app's typefaces. Barlow has no Cyrillic, so Sofia Sans stands in for the letters it lacks. The two widths are in
/// folders of their own because Avalonia looks for a missing letter in the whole folder and would mix them up.
/// </summary>
public static class AppFonts
{
    public const string Default = "avares://Klemme15/Assets/Fonts#Barlow";
    public const string Cyrillic = "avares://Klemme15/Assets/Cyrillic/Text#Sofia Sans";

    /// <summary>UiFont for text drawn in code. A text with no font named gets Barlow alone, and Cyrillic from the system.</summary>
    public static FontFamily Ui { get; } = new($"{Default},{Cyrillic}");

    // No FontFallbacks here: Avalonia tries those before a font's own second choice, so headings would lose the narrow one.
    public static FontManagerOptions Options => new() { DefaultFamilyName = Default };
}
