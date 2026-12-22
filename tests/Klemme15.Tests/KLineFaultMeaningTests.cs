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
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>
/// Researched fault meanings for K-line cars. The same number means different things on different module versions, so a
/// meaning is only shown for a module whose part number (or own answer) proves its version.
/// </summary>
public class KLineFaultMeaningTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));

    private static EcuDefinition M(string id) => Db.Modules.Single(m => m.Id == id);

    /// <summary>A fault as the K-line reading gives it: the version comes from the part number, when that is known.</summary>
    private static Fault Read(string ecu, string code, string? part)
    {
        var variant = M(ecu).VariantOfPart(part);
        var fault = new Fault
        {
            EcuId = ecu, Code = code, Source = FaultSource.Bmw,
            Details = variant is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["variant"] = variant.ToUpperInvariant() },
        };
        return Db.Describe(fault, M(ecu), new EcuIdentity { PartNumber = part });
    }

    [Theory]
    [InlineData("E46.DME", "7519308", "24", "Main relay of the engine computer: fault.")]                          // MS43
    [InlineData("E46.DME", "7545150", "8E", "Tank leak test module (DMTL): fault.")]
    [InlineData("E46.DME", "7500255", "8E", "Tank leak test pump: its contact no longer closes.")]                 // MS42: same number, other meaning
    [InlineData("E46.DME", "7835584", "19", "Ignition coil circuit of cylinder 1 has a fault.")]                   // MSS54
    [InlineData("E46.DME", "7519308", "19", "Oxygen sensor heater before the catalytic converter, bank 1: electrical fault.")]
    [InlineData("E39.EGS", "7353036", "30", "Torque converter lock-up clutch: it slips too much.")]
    [InlineData("E46.MRS", "6905491", "14", "Airbag module reports a fault with the driver's seat belt buckle switch.")]
    [InlineData("E46.EWS", "6905670", "1E", "The immobiliser and the engine computer had a communication fault and lost their changing code.")]
    // The same module version in another car.
    [InlineData("E39.DME", "7519308", "24", "Main relay of the engine computer: fault.")]
    [InlineData("E53.DME", "7519308", "24", "Main relay of the engine computer: fault.")]
    [InlineData("E85.DME", "7519308", "24", "Main relay of the engine computer: fault.")]
    [InlineData("E39.DME", "7500255", "8E", "Tank leak test pump: its contact no longer closes.")]
    [InlineData("E38.EGS", "7353036", "30", "Torque converter lock-up clutch: it slips too much.")]
    [InlineData("E39.MRS", "6905491", "14", "Airbag module reports a fault with the driver's seat belt buckle switch.")]
    public void A_proven_version_gets_its_own_meaning(string ecu, string part, string code, string text)
    {
        var fault = Read(ecu, code, part);
        Assert.Equal(text, fault.Description);
        Assert.Equal("community", fault.DescriptionOrigin);
        Assert.NotEmpty(fault.Sources);
    }

    [Theory]
    [InlineData("E46.DME", "24")]
    [InlineData("E46.DME", "8E")]
    [InlineData("E39.DME", "24")]
    [InlineData("E39.EGS", "30")]
    [InlineData("E46.EGS", "30")]
    [InlineData("E46.MRS", "14")]
    [InlineData("E39.MRS", "14")]
    [InlineData("E46.EWS", "1E")]
    public void An_unproven_version_gets_no_meaning(string ecu, string code)
    {
        foreach (var part in new[] { null, "1234567" })
        {
            var fault = Read(ecu, code, part);
            Assert.NotEqual("community", fault.DescriptionOrigin);
            Assert.Empty(fault.Sources);
            Assert.False(Db.Locate(fault, M(ecu))!.IsComponent);
        }
        Assert.Null(Db.LookupBmw(ecu, code));
    }

    [Fact]
    public void Another_proven_version_never_borrows_a_meaning()
    {
        // An MRS4 numbers 11 and up differently, and the sources conflict on the MS43's A8, so neither gets one.
        Assert.NotEqual("community", Read("E46.MRS", "14", "6912755").DescriptionOrigin);
        Assert.NotEqual("community", Read("E46.DME", "A8", "7519308").DescriptionOrigin);
    }

    [Fact]
    public void Ediabas_mode_codes_find_the_meaning_too()
    {
        // EDIABAS mode writes the one-byte code with four digits and names the version itself.
        var engine = new Fault { EcuId = "E46.DME", Code = "0024", Source = FaultSource.Bmw, Confidence = "official", Description = "BMW text" };
        var described = Db.Describe(engine, M("E46.DME"), new EcuIdentity { Variant = "MS430DS0" });
        Assert.Equal("Main relay of the engine computer: fault.", described.Description);
        Assert.Equal("BMW text", described.OfficialText);
        Assert.NotNull(Db.LookupBmw("E46.GM5", "003D"));
        Assert.Equal(Db.LookupBmw("E46.GM5", "3D")!.Text, Db.LookupBmw("E46.GM5", "003D")!.Text);
    }

    [Fact]
    public void The_drawing_points_at_the_part_of_the_proven_version()
    {
        Assert.Equal(Db.Locate(Read("E46.DME", "17", "7835584"), M("E46.DME"))!.Position,      // MSS54: coil of cylinder 2
                     Db.Locate(Read("E46.DME", "01", "7519308"), M("E46.DME"))!.Position);     // MS43: coil of cylinder 2
        Assert.True(Db.Locate(Read("E39.DME", "01", "7519308"), M("E39.DME"))!.IsComponent);
    }

    [Fact]
    public void A_part_number_belongs_to_one_version_and_every_version_with_meanings_has_parts()
    {
        foreach (var ecu in Db.Modules)
            Assert.All(ecu.VariantParts.SelectMany(kv => kv.Value).GroupBy(p => p), g => Assert.Single(g));

        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bmw-codes.json")));
        foreach (var module in doc.RootElement.GetProperty("modules").EnumerateObject().Where(m => M(m.Name).Protocol == BusProtocol.Ds2))
            foreach (var code in module.Value.EnumerateObject())
            {
                var meanings = code.Value.ValueKind == JsonValueKind.Array ? code.Value.EnumerateArray().ToArray() : [code.Value];
                var versions = meanings.SelectMany(x => x.TryGetProperty("variants", out var v) ? v.EnumerateArray().Select(y => y.GetString()!) : [""]).ToList();
                Assert.Equal(versions.Count, versions.Distinct().Count());   // two meanings for one version would be a guess
                Assert.All(versions.Where(v => v.Length > 0), v => Assert.True(M(module.Name).VariantParts.ContainsKey(v), $"{module.Name} {code.Name}: no part number proves {v}"));
            }
    }
}
