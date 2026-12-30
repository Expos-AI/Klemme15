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

using Klemme15.Core;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Saying when the car goes quiet (a loose or failing cable) instead of looking frozen.</summary>
public class LinkWatchTests
{
    private static readonly LiveParameter Rpm = new() { Id = "rpm", Name = "Engine speed", Source = "obd:0C" };
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static LiveValue[] Answer(double? rpm) => [new LiveValue(Rpm, rpm, rpm is null ? "no answer" : null, T0)];

    [Fact]
    public void A_car_that_keeps_answering_is_fine()
    {
        var watch = new LinkWatch();
        watch.Start(T0);
        for (var i = 1; i <= 100; i++) watch.Completed(Answer(800), T0.AddMilliseconds(i * 100));
        Assert.Null(watch.Problem(T0.AddSeconds(10.5)));
    }

    [Fact]
    public void A_read_that_hangs_is_reported_after_a_few_seconds()
    {
        var watch = new LinkWatch();
        watch.Start(T0);
        watch.Completed(Answer(800), T0.AddSeconds(1));
        Assert.Null(watch.Problem(T0.AddSeconds(4)));
        var problem = watch.Problem(T0.AddSeconds(6));
        Assert.NotNull(problem);
        Assert.Contains("5 seconds", problem);
        Assert.Contains("cable", problem);

        // It clears as soon as the car answers again.
        watch.Completed(Answer(810), T0.AddSeconds(7));
        Assert.Null(watch.Problem(T0.AddSeconds(7)));
    }

    [Fact]
    public void Waking_the_engine_computer_first_is_not_reported_as_a_silent_car()
    {
        // The slow wake-up on the K-line takes about six seconds, and nothing is wrong meanwhile (issue #52).
        var watch = new LinkWatch();
        watch.Start(T0);
        Assert.Null(watch.Check(T0.AddSeconds(14)));
        Assert.NotNull(watch.Check(T0.AddSeconds(16)));
    }

    [Fact]
    public void Values_that_stop_arriving_are_reported()
    {
        var watch = new LinkWatch();
        watch.Start(T0);
        watch.Completed(Answer(800), T0.AddMilliseconds(100));
        for (var i = 2; i < 2 + LinkWatch.EmptyUpdates; i++) watch.Completed(Answer(null), T0.AddMilliseconds(i * 100));
        Assert.Contains("stopped sending values", watch.Problem(T0.AddSeconds(1)));
    }

    [Fact]
    public void Check_gives_the_app_what_to_word_in_the_owners_language()
    {
        var watch = new LinkWatch();
        watch.Start(T0);
        watch.Completed(Answer(800), T0.AddSeconds(1));
        Assert.Null(watch.Check(T0.AddSeconds(4)));
        Assert.Equal(new LinkTrouble(5), watch.Check(T0.AddSeconds(6)));

        watch.Completed(Answer(810), T0.AddSeconds(7));
        for (var i = 1; i <= LinkWatch.EmptyUpdates; i++) watch.Completed(Answer(null), T0.AddSeconds(7).AddMilliseconds(i * 100));
        Assert.Equal(new LinkTrouble(null), watch.Check(T0.AddSeconds(8)));
    }

    [Fact]
    public void A_value_the_car_never_reported_is_not_a_cable_problem()
    {
        var watch = new LinkWatch();
        watch.Start(T0);
        for (var i = 1; i <= 50; i++) watch.Completed(Answer(null), T0.AddMilliseconds(i * 100));
        Assert.Null(watch.Problem(T0.AddSeconds(5.2)));
    }
}
