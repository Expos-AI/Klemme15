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

namespace Klemme15.Data;

/// <summary>
/// The last step for a BMW code that no source describes: a meaning from the code's number range and the module,
/// plus what to do next. On E-series modules, codes from 0xC000 to 0xEFFF are overwhelmingly communication faults
/// (a CAN / K-CAN / PT-CAN message missing or invalid): about 75-85 % of BMW's own texts in that range are, from
/// a statistical check across 232 module versions. Klemme15 states this as "most likely", never as fact.
/// </summary>
public static class FaultFallback
{
    public const string Origin = "klemme15-generic";

    public static (string Text, string Hint) For(Fault fault, EcuDefinition ecu, bool hasOfficialTexts)
    {
        var module = ecu.Name;
        var more = hasOfficialTexts
            ? DbText.T("BMW's texts you have don't list this code for your module version either; it may be from a newer software level.")
            : DbText.T("For BMW's exact meaning, download the free fault database in the Garage (one click) or point Klemme15 at your ISTA/INPA files, then scan again.");

        if (fault.IsInfo || fault.IsShadow)
            return (DbText.F("{0} logged a background event (code {1}). It is not a fault and doesn't light a warning.", module, fault.Code),
                    DbText.T("Only worth looking into if it matches a symptom.") + " " + more);

        if (OfficialLookup.TryParseCode(fault.Code, out var n) && n is >= 0xC000 and <= 0xEFFF)
            return (DbText.F("{0}: most likely a communication fault. A message from another module on the data bus (CAN) was missing or invalid.", module),
                    DbText.T("These are usually left behind by low battery voltage, jump-starting, a module that was unplugged or asleep, or a faulty module elsewhere.") + " " +
                    DbText.T("Charge the battery, clear the fault and scan again; if it returns, check which modules didn't answer the quick test.") + " " + more);

        var area = ecu.IsEngine ? DbText.T("engine management")
            : ecu.Category is { Length: > 0 } c && !c.Equals("Other", StringComparison.OrdinalIgnoreCase) ? DbText.T(c.ToLowerInvariant())
            : DbText.T("this module");
        return (DbText.F("{0} reports a fault (code {1}) in {2}. Its exact meaning isn't in Klemme15's list yet.", module, fault.Code, area),
                DbText.T("Check whether it's active now or stored, and clear it to see if it returns.") + " " + more);
    }
}
