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

namespace Klemme15.Protocols.Channels;

/// <summary>
/// Copes with cars that lose a request sent right after an answer: the E91 318i in issue #41 (about a third of them),
/// and now and then a DS2 module on the E46 in issue #40. A lost read is asked once more, and the pause such a car needs
/// between requests is learned. On a car that loses nothing there is no pause.
/// </summary>
internal sealed class RequestPacer
{
    private static readonly TimeSpan PauseStep = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(60);

    /// <summary>A module nobody has heard from yet is only asked again when that costs no more than this.</summary>
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(500);

    private readonly Stopwatch _sinceAnswer = new();
    private readonly HashSet<string> _answered = [];
    private readonly HashSet<string> _missed = [];
    private readonly HashSet<byte> _heard = [];
    private bool _broadcastAnswered;
    private bool _first = true;

    /// <summary>The pause kept between an answer and the next request. Zero until this car shows it needs one.</summary>
    public TimeSpan Pause { get; private set; }

    /// <summary>How soon after an answer a request can get lost. Only tests change it, so a slow test computer doesn't matter.</summary>
    internal TimeSpan RushedWithin { get; set; } = LongestPause;

    /// <summary>The line was just opened or set up: the first request after that can get lost too (issue #40's log).</summary>
    public void Opened() => _first = true;

    /// <summary>A module answered something.</summary>
    public void Heard(byte module)
    {
        _heard.Add(module);
        _sinceAnswer.Restart();
    }

    /// <summary>These modules answered a broadcast, so the others are probably not fitted.</summary>
    public void HeardBroadcast(IEnumerable<byte> modules)
    {
        foreach (var m in modules) { _heard.Add(m); _broadcastAnswered = true; }
    }

    /// <summary>Waits out the pause. Returns whether the request goes out soon after an answer, when it can get lost.</summary>
    public bool Wait(CancellationToken ct)
    {
        if (Pause > TimeSpan.Zero && _sinceAnswer.IsRunning)
        {
            var left = Pause - _sinceAnswer.Elapsed;
            if (left > TimeSpan.Zero && ct.WaitHandle.WaitOne(left)) ct.ThrowIfCancellationRequested();
        }
        return _sinceAnswer.IsRunning && _sinceAnswer.Elapsed < RushedWithin;
    }

    /// <summary>
    /// Whether to send an unanswered request once more. Call before <see cref="Learn"/>. Only for reads: a write or a
    /// command may have been carried out with just its answer lost. A request that has never been answered gets this once,
    /// so a module that isn't fitted, or a value the car doesn't have, costs one extra wait and no more.
    /// </summary>
    public bool AskAgain(string request, byte module, bool isRead, bool rushed, TimeSpan wait)
    {
        var first = _first;
        _first = false;
        if (!isRead || !(rushed || first) || _missed.Contains(request)) return false;
        if (_heard.Contains(module)) return true;
        return wait <= ShortWait && (!_broadcastAnswered || Pause > TimeSpan.Zero);
    }

    /// <summary>
    /// Learns the pause. Only a request that is known to get an answer counts as lost, so a module that isn't fitted, or a
    /// value the engine computer never reports, doesn't slow a healthy connection down.
    /// </summary>
    public void Learn(string request, bool answered, bool rushed)
    {
        if (_answered.Count + _missed.Count > 4096) { _answered.Clear(); _missed.Clear(); }
        bool lost;
        if (answered) { _first = false; _answered.Add(request); lost = _missed.Remove(request); }
        else if (!rushed) return;
        else if (!(lost = _answered.Contains(request))) _missed.Add(request);
        if (lost && Pause < LongestPause) Pause += PauseStep;
    }
}
