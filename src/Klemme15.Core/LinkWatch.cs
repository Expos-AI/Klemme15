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

/// <summary>
/// Notices when the car stops answering during live data or a watch, so Klemme15 can say so instead of looking frozen.
/// A failing or loose cable usually shows up one of two ways: a read that hangs (nothing comes back at all), or reads
/// that come back empty after values had been arriving. A value that was never reported isn't a problem; going quiet is.
/// </summary>
public sealed class LinkWatch
{
    /// <summary>No finished update for this long counts as the car having gone quiet.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(4);

    /// <summary>
    /// The first answer may take longer: an engine computer on the K-line is woken up first, which takes about six seconds
    /// (issue #52), and once more when it misses that.
    /// </summary>
    public static readonly TimeSpan FirstAnswer = TimeSpan.FromSeconds(15);

    /// <summary>This many updates in a row without a single value, after values had been arriving.</summary>
    public const int EmptyUpdates = 5;

    private DateTimeOffset _last;
    private int _empty;
    private bool _hadValues;
    private bool _finished;

    private TimeSpan Limit => _finished ? Quiet : FirstAnswer;

    public void Start(DateTimeOffset now)
    {
        _last = now;
        _empty = 0;
        _hadValues = false;
        _finished = false;
    }

    /// <summary>An update finished with these values.</summary>
    public void Completed(IEnumerable<LiveValue> values, DateTimeOffset now)
    {
        _last = now;
        _finished = true;
        if (values.Any(v => v.Value is not null))
        {
            _hadValues = true;
            _empty = 0;
        }
        else if (_hadValues) _empty++;
    }

    /// <summary>
    /// What's wrong right now, or null while the car is answering: Seconds is how long it has been quiet, or null when
    /// it answers but stopped sending values. The app words this in the owner's language; Problem gives the English.
    /// </summary>
    public LinkTrouble? Check(DateTimeOffset now)
    {
        var quiet = now - _last;
        if (quiet >= Limit) return new LinkTrouble((int)quiet.TotalSeconds);
        if (_empty >= EmptyUpdates) return new LinkTrouble(null);
        return null;
    }

    /// <summary>What to tell the owner right now, in English, or null while the car is answering.</summary>
    public string? Problem(DateTimeOffset now)
    {
        var quiet = now - _last;
        if (quiet >= Limit)
            return CoreText.F($"The car hasn't answered for {(int)quiet.TotalSeconds} seconds. Check that the ignition is still on and that the cable is pushed in at both ends. If this keeps happening, the cable may be failing: try another one (the cable guide has more). Klemme15 keeps trying.");
        if (_empty >= EmptyUpdates)
            return CoreText.T("The car stopped sending values. Check that the ignition is still on and that the cable is pushed in at both ends. If this keeps happening, the cable may be failing: try another one (the cable guide has more). Klemme15 keeps trying.");
        return null;
    }
}

/// <summary>The car went quiet for this many seconds, or (Seconds null) answers but stopped sending values.</summary>
public sealed record LinkTrouble(int? Seconds);
