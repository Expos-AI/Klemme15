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

using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Fault meanings for the D-CAN cars (E8x, E9x, E60, E70, E84, E89): shown on the engine they were researched on, never as fact on another one.</summary>
public class DcanFaultCodeTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));

    // N46 (Valvetronic, oil level sensor), as read from the 320i in issue 41.
    [Theory]
    [InlineData("E9x.DME", "2A70", "N46", "Valvetronic motor", "N47")]
    [InlineData("E9x.DME", "2F9E", "N46", "oil level sensor", "N54")]
    // N43 and N53: the NOx sensor and converter only these engines have.
    [InlineData("E9x.DME", "30E9", "N43", "NOx storage", "N46")]
    [InlineData("E9x.DME", "2B0A", "N53", "NOx sensor", "N52")]
    [InlineData("E9x.DME", "2AAF", "N43", "low-pressure", "N52")]
    // Diesels: the same job has other numbers on older and newer engine computers.
    [InlineData("E9x.DME", "4212", "M57", "cylinder 1", "N47")]
    [InlineData("E9x.DME", "4A6E", "N47", "cylinder 1", "M47")]
    [InlineData("E9x.DME", "480A", "N47", "particulate filter", "N52")]
    [InlineData("E9x.DME", "4530", "M47", "Boost pressure is lower", "N54")]
    [InlineData("E9x.DME", "4E0F", "N57", "swirl flaps", "N47")]
    [InlineData("E9x.DME", "4D16", "M57", "AdBlue", "N57")]
    // Turbo petrol, M3/M5 and V8.
    [InlineData("E9x.DME", "2C57", "N55", "Boost pressure is lower", "N54")]
    [InlineData("E9x.DME", "2B15", "S65", "throttle actuator on bank 1", "N54")]
    [InlineData("E60.DME", "2B16", "S85", "throttle actuator on bank 2", "N52")]
    [InlineData("E60.DME", "2A8A", "N62", "intake VANOS", "N52")]
    [InlineData("E70.DME", "2A91", "N62", "exhaust camshaft", "N55")]
    public void AnEngineCodeIsPlainOnItsEngineAndComesWithAWarningOnAnother(string module, string code, string engine, string says, string wrong)
    {
        var right = Db.LookupBmw(module, code, engine)!;
        Assert.Contains(says, right.Text);
        Assert.DoesNotContain("may differ", right.Text);
        Assert.Contains($"may differ on your {wrong}", Db.LookupBmw(module, code, wrong)!.Text);
    }

    [Fact]
    public void OtherFamiliesOnlyBorrowAnEngineMeaningForTheSameEngine()
    {
        EcuDefinition M(string id) => Db.Modules.Single(m => m.Id == id);
        Assert.NotNull(Db.LookupShared(M("E8x.DME"), "d70n47a0", "480A", "N47"));
        Assert.Null(Db.LookupShared(M("E8x.DME"), "msv80", "480A", "N52"));
        Assert.NotNull(Db.LookupShared(M("E8x.DME"), "mev9n46", "2A70", "N46"));
        Assert.Null(Db.LookupShared(M("E8x.DME"), "d70n47a0", "2A70", "N47"));
    }

    [Theory]
    [InlineData("E9x.VGSG", "54C6", "oil")]
    [InlineData("E9x.RDC", "6055", "front right")]
    [InlineData("E60.AFS", "614A", "active steering")]
    [InlineData("E70.EMF", "6011", "parking brake")]
    [InlineData("E9x.ACSM", "93B2", "battery terminal")]
    public void ChassisAndBodyModulesHaveMeanings(string module, string code, string says) =>
        Assert.Contains(says, Db.LookupBmw(module, code, null)!.Text);

    [Fact]
    public void CodesForPartsManyCarsDontHaveAreMarkedUsuallyHarmless() =>
        Assert.True(Db.LookupBmw("E9x.JBE", "A6D1", null)!.UsuallyHarmless);

    [Fact]
    public void EveryEngineMeaningNamesItsEnginesAndEveryGermanTextIsFormal()
    {
        var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bmw-codes.json")));
        var german = DbText.FilesFor("de").Single(f => f.File == "bmw-codes.json").Texts;
        var bad = new List<string>();
        foreach (var module in json.RootElement.GetProperty("modules").EnumerateObject())
        {
            var dcanEngine = module.Name is "E9x.DME" or "E60.DME" or "E70.DME";
            foreach (var (code, meaning) in module.Value.EnumerateObject().SelectMany(c =>
                         c.Value.ValueKind == JsonValueKind.Array ? c.Value.EnumerateArray().Select(m => (c, m)) : [(c, c.Value)]))   // one per module version
            {
                if (dcanEngine && !meaning.TryGetProperty("engines", out _)) bad.Add($"{module.Name} {code.Name} has no engines");
                foreach (var part in new[] { "text", "hint" })
                {
                    if (!meaning.TryGetProperty(part, out var english)) continue;
                    if (!german.TryGetValue(english.GetString()!, out var text)) bad.Add($"{module.Name} {code.Name} {part} has no German");
                    else if (Regex.IsMatch(text, @"\b([Dd]u|[Dd]ein\w*|[Dd]ich|[Dd]ir)\b")) bad.Add($"{module.Name} {code.Name} {part} says du");
                }
            }
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
