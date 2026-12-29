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

namespace Klemme15.App.Services;

/// <summary>Outbound links shown in the app. Edit these to point at your own project and support pages.</summary>
public static class Links
{
    public const string Project = "https://github.com/Expos-AI/Klemme15";
    public const string Support = "https://github.com/Expos-AI/Klemme15/issues";
    public const string Privacy = "https://github.com/Expos-AI/Klemme15/blob/main/PRIVACY.md";
    public const string CableGuide = "https://github.com/Expos-AI/Klemme15/blob/main/docs/CABLE.md";
    /// <summary>One short video per task, on the project's website.</summary>
    public const string Tutorials = "https://expos-ai.github.io/Klemme15/learn/";
    public const string Legal = "https://github.com/Expos-AI/Klemme15/blob/main/docs/LEGAL.md";

    /// <summary>Step-by-step guide to quick codes (NCS Expert route and the "teach from another tool" route).</summary>
    public const string QuickCodesGuide = "https://github.com/Expos-AI/Klemme15/blob/main/docs/QUICK-CODES.md";

    /// <summary>BMW's official service portal: the legal way for independents to get ISTA and BMW's programming/coding software.</summary>
    public const string BmwAftersales = "https://aos.bmwgroup.com/";

    /// <summary>BMW of North America's technical information site for independent shops (US).</summary>
    public const string BmwTechInfoUs = "https://www.bmwtechinfo.com/";

    /// <summary>Opens a new issue with a coding map attached (the issue form "coding-map.yml", field "map").</summary>
    public static string ShareCodingMap(string title, string json) =>
        $"{Project}/issues/new?template=coding-map.yml&title={Uri.EscapeDataString(title)}&map={Uri.EscapeDataString(json)}";

    /// <summary>
    /// Opens a new issue for an engine recording (the form "engine-recording.yml", field "car"). Only what the owner sees
    /// in the form goes in the link: the model, the engine computer's version and part number. Never a VIN.
    /// </summary>
    public static string ShareRecording(string car, string about, string? variant) =>
        $"{Project}/issues/new?template=engine-recording.yml&title={Uri.EscapeDataString($"Engine recording: {car}{(variant is null ? "" : $", {variant}")}")}&car={Uri.EscapeDataString(about)}";

    /// <summary>Tips for the project through PayPal. Empty hides the buttons.</summary>
    public const string Coffee = "https://paypal.me/KindricC";

    /// <summary>GitHub Sponsors, for people who'd rather support through GitHub.</summary>
    public const string Sponsors = "https://github.com/sponsors/Expos-AI";
}
