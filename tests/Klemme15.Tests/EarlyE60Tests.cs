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
using Klemme15.Data;
using Klemme15.Protocols;
using Klemme15.Protocols.Channels;
using Klemme15.Protocols.Simulation;
using Klemme15.Protocols.Transport;
using Xunit;

namespace Klemme15.Tests;

/// <summary>
/// E60 family cars built before March 2007 speak BMW-FAST over the K-line (issue #53). The request in the first test was
/// recorded on a February 2007 E61 with BMW's own software, with its settings (uholeschak/ediabaslib issue #244).
/// </summary>
public class EarlyE60Tests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
    private static VehicleFamily Family => Db.FindVehicle("E60E")!;

    /// <summary>One wire for everything: what's sent comes back first, then the answer. Notes the line settings.</summary>
    private sealed class OneWire(Func<byte[], byte[]?> module) : ITransport
    {
        private readonly Queue<byte> _rx = new();
        public List<string> Sent { get; } = [];
        public (int Baud, SerialParity Parity, bool? Dtr, bool? Rts) Line;
        public string Name => "one wire";
        public bool IsOpen { get; private set; }
        public bool? IgnitionOn => null;
        public void Open() => IsOpen = true;
        public void Close() => IsOpen = false;
        public void Configure(int baudRate, SerialParity parity) => (Line.Baud, Line.Parity) = (baudRate, parity);
        public void SetBreak(bool on) { }
        public void SetDtr(bool on) => Line.Dtr = on;
        public void SetRts(bool on) => Line.Rts = on;
        public void DiscardInput() => _rx.Clear();
        public int Read(Span<byte> buffer, TimeSpan timeout)
        {
            var n = 0;
            while (n < buffer.Length && _rx.TryDequeue(out var b)) buffer[n++] = b;
            if (n == 0) Thread.Sleep(1);
            return n;
        }
        public void Write(ReadOnlySpan<byte> data)
        {
            var sent = data.ToArray();
            Sent.Add(Convert.ToHexString(sent));
            foreach (var b in sent) _rx.Enqueue(b);
            foreach (var b in module(sent) ?? []) _rx.Enqueue(b);
        }
        public void Dispose() { }
    }

    private static NativeBackend Connect(ITransport line) =>
        new(line, new NativeBackendOptions { Mode = CableMode.KLineFast, ProbeTimeout = TimeSpan.FromMilliseconds(60) });

    [Fact]
    public async Task The_request_and_the_line_match_a_recorded_early_E61()
    {
        var line = new OneWire(_ => null);
        await using var backend = Connect(line);
        await backend.ConnectAsync();
        Assert.Equal((115200, SerialParity.None, true, false), line.Line);
        Assert.Null(await backend.IdentifyAsync(Family.Modules.First(m => m.Id == "E60.IHKA")));   // its own echo isn't an answer
        Assert.Equal("8278F11A8085", line.Sent[0]);
    }

    [Fact]
    public async Task Nothing_is_broadcast_and_nothing_is_written()
    {
        var line = new OneWire(_ => null);
        await using var backend = Connect(line);
        await backend.ConnectAsync();
        Assert.Null(await backend.ProbePresentAsync());
        var lights = Family.Modules.First(m => m.Id == "E60.LM");
        foreach (byte service in new byte[] { 0x10, 0x11, 0x2E, 0x2F, 0x30, 0x31, 0x3B, 0x3D })
            await Assert.ThrowsAnyAsync<Exception>(() => backend.RequestAsync(lights, [service, 0x01, 0x00]));
        Assert.Empty(line.Sent);
        await backend.RequestAsync(lights, [0x22, 0x10, 0x00]);
        Assert.NotEmpty(line.Sent);
    }

    [Fact]
    public async Task A_quick_test_of_the_520i_reads_every_module_over_the_shared_wire()
    {
        var model = Family.FindModel("520i")!;
        Assert.StartsWith("M54", model.Engine);
        using var car = VirtualCar.ForModel(model, Family.Modules);
        car.Open();
        var line = new OneWire(sent =>
        {
            car.Write(sent);
            var buffer = new byte[512];
            var n = car.Read(buffer, TimeSpan.FromMilliseconds(5));
            return buffer[..n];
        });
        await using var backend = Connect(line);
        await backend.ConnectAsync();
        var scan = await new VehicleScanner(backend, Db).ScanAsync(Family.Modules, model.Id);
        Assert.Equal(model.ModuleIds.Count, scan.RespondingEcus);
        Assert.Contains(scan.Ecus.Single(e => e.Ecu.IsEngine).Faults, f => f.Code == "P0171");
    }

    private sealed class Texts : IOfficialFaultSource
    {
        public string Name => "test";
        public bool HasVariant(string variant) => variant is "ms450ds0" or "me9n62" or "msv70";
        public OfficialEntry? Lookup(string variant, int code) => null;
        public IReadOnlyCollection<string> EnginesOf(string variant) => [];
        public IReadOnlyCollection<string> PartNumbersOf(string variant) => [];
        public IReadOnlyCollection<int> IndexesOf(string variant) => variant == "me9n62" ? [0x11] : [1];
    }

    [Fact]
    public void An_M54_never_gets_another_engine_computers_texts()
    {
        var identity = new EcuIdentity { Raw = new Dictionary<string, string> { ["variantIndex"] = "11" } };
        var dme = Family.Modules.First(m => m.IsEngine);
        Assert.Equal(["ms450ds0"], OfficialLookup.Candidates([new Texts()], dme, identity, "M54").Candidates);
        Assert.Equal(["me9n62"], OfficialLookup.Candidates([new Texts()], dme, identity, "N62").Candidates);
    }
}
