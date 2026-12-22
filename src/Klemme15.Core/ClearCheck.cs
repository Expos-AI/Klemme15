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
/// After clearing, the fault memory is read again straight away. A fault that's back at once has a cause that's still
/// there, so it's active now, on any module, including the older ones whose fault memory doesn't say so itself.
/// One that doesn't come back may still return while driving: some faults are only checked with the engine running
/// or the car moving.
/// </summary>
public static class ClearCheck
{
    /// <summary>Detail key on a fault that came straight back after clearing.</summary>
    public const string CameBack = "cameBack";

    /// <summary>The faults read after clearing, with those that were there before marked active now.</summary>
    public static IReadOnlyList<Fault> Mark(IReadOnlyList<Fault> after, IEnumerable<string> codesBefore)
    {
        var before = codesBefore.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return after.Select(f => f.IsInfo || f.IsShadow || !before.Contains(f.Code) ? f : f with
        {
            State = FaultState.Present,
            Details = new Dictionary<string, string>(f.Details) { [CameBack] = "1" },
        }).ToList();
    }

    /// <summary>
    /// The modules that were cleared but gave no fault memory in the quick test afterwards. Nothing can be said about
    /// their faults: an empty list from a module that didn't answer isn't a clean one.
    /// </summary>
    public static IReadOnlyList<EcuDefinition> NotReadAgain(IEnumerable<EcuDefinition> cleared, VehicleScanResult after)
    {
        var read = after.Ecus.Where(e => e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults).Select(e => e.Ecu.Id).ToHashSet();
        return cleared.Where(e => !read.Contains(e.Id)).ToList();
    }

    /// <summary>The same for a whole quick test: faults that were in <paramref name="before"/> on the same module.</summary>
    public static VehicleScanResult Mark(VehicleScanResult after, IReadOnlySet<(string Ecu, string Code)> before) => after with
    {
        Ecus = after.Ecus.Select(e => e.Faults.Count == 0 ? e : e with
        {
            Faults = Mark(e.Faults, before.Where(b => b.Ecu == e.Ecu.Id).Select(b => b.Code)),
        }).ToList(),
    };
}
