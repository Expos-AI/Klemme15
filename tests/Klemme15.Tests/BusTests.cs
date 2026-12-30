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
using System.Net;
using System.Net.Sockets;
using Klemme15.Core;
using Klemme15.Protocols;
using Klemme15.Protocols.Channels;
using Klemme15.Protocols.Framing;
using Klemme15.Protocols.Simulation;
using Klemme15.Protocols.Transport;
using Xunit;

namespace Klemme15.Tests;

/// <summary>What happens on the wire when a car is slow, busy, loses a request, or stops answering for a moment.</summary>
public class BusTests
{
    private static readonly Klemme15.Data.VehicleDatabase Db = Klemme15.Data.VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
    private static EcuDefinition Module(string id) => Db.Modules.Single(m => m.Id == id);

    /// <summary>A car whose answers, and when each piece of them arrives, are written out by the test.</summary>
    private sealed class ScriptedCar(Func<byte[], int, IEnumerable<(int Ms, byte[] Bytes)>> answer) : ITransport
    {
        private readonly List<(long Due, byte[] Bytes)> _coming = [];
        public List<byte[]> Sent { get; } = [];
        public bool Break { get; private set; }
        public int Breaks { get; private set; }
        public string Name => "scripted car";
        public bool IsOpen { get; private set; }
        public bool? IgnitionOn => null;
        public void Open() => IsOpen = true;
        public void Close() => IsOpen = false;
        public void Configure(int baudRate, SerialParity parity) { }
        /// <summary>Called each time the line is pulled low or let go, so a test can act at an exact moment.</summary>
        public Action? LineChanged { get; set; }
        public void SetBreak(bool on) { if (on && !Break) Breaks++; Break = on; LineChanged?.Invoke(); }
        public void SetDtr(bool on) { }
        public void SetRts(bool on) { }
        public void Dispose() => Close();

        // Only what has already arrived is thrown away: an answer still on its way comes in afterwards, as on a real cable.
        public void DiscardInput() => _coming.RemoveAll(c => c.Due <= Stopwatch.GetTimestamp());

        public void Write(ReadOnlySpan<byte> data)
        {
            Sent.Add(data.ToArray());
            var now = Stopwatch.GetTimestamp();
            foreach (var (ms, bytes) in answer(data.ToArray(), Sent.Count))
                _coming.Add((now + ms * Stopwatch.Frequency / 1000, bytes));
            _coming.Sort((a, b) => a.Due.CompareTo(b.Due));
        }

        public int Read(Span<byte> buffer, TimeSpan timeout)
        {
            var until = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
            while (_coming.Count == 0 || _coming[0].Due > Stopwatch.GetTimestamp())
            {
                if (Stopwatch.GetTimestamp() >= until) return 0;
                Thread.Sleep(1);
            }
            var piece = _coming[0].Bytes;
            _coming.RemoveAt(0);
            piece.CopyTo(buffer);
            return piece.Length;
        }
    }

    private static byte[] FromEngine(params byte[] data) => KwpFrame.Build(0xF1, 0x12, data);
    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    private static BmwFastChannel Fast(ITransport car)
    {
        var channel = new BmwFastChannel(car);
        channel.Open();
        return channel;
    }

    private static Ds2Channel Slow(ITransport car)
    {
        var channel = new Ds2Channel(car);
        channel.Open();
        return channel;
    }

    // ---------------------------------------------------------------- D-CAN

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void An_answer_that_arrives_together_with_still_working_isnt_lost(int split)
    {
        // The cable hands over what it collected in one piece, so "wait" and the answer (or its first bytes) can come together.
        byte[] wait = FromEngine(0x7F, 0x22, 0x78), done = FromEngine(0x62, 0x20, 0x00, 0x01);
        var car = new ScriptedCar((_, _) => split == 0 ? [(5, [.. wait, .. done])] : [(5, [.. wait, .. done[..split]]), (20, done[split..])]);
        var clock = Stopwatch.StartNew();
        Assert.Equal([0x62, 0x20, 0x00, 0x01], Fast(car).Request(0x12, [0x22, 0x20, 0x00]));
        Assert.True(clock.ElapsedMilliseconds < 4000);   // waiting for another answer takes five seconds
    }

    [Fact]
    public void A_late_answer_to_the_previous_request_isnt_taken_for_this_one()
    {
        var car = new ScriptedCar((sent, _) => sent[4] == 0x0C ? [(600, FromEngine(0x41, 0x0C, 0x0B, 0xB8))] : [(700, FromEngine(0x41, 0x05, 0x7B))]);
        var channel = Fast(car);
        Assert.NotNull(channel.Request(0x12, [0x01, 0x05], Ms(1500)));
        Thread.Sleep(80);
        Assert.Null(channel.Request(0x12, [0x01, 0x0C], Ms(50)));
        Assert.Equal([0x41, 0x05, 0x7B], channel.Request(0x12, [0x01, 0x05], Ms(1500)));
    }

    [Fact]
    public void A_busy_module_is_asked_again()
    {
        var car = new ScriptedCar((_, n) => [(3, n < 3 ? FromEngine(0x7F, 0x18, 0x21) : FromEngine(0x58, 0x00))]);
        Assert.Equal([0x58, 0x00], Fast(car).Request(0x12, [0x18, 0x02, 0xFF, 0xFF]));

        var always = new ScriptedCar((_, _) => [(3, FromEngine(0x7F, 0x18, 0x21))]);
        Assert.Equal([0x7F, 0x18, 0x21], Fast(always).Request(0x12, [0x18, 0x02, 0xFF, 0xFF]));
        Assert.Equal(3, always.Sent.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_first_quick_test_finds_every_module_on_a_car_that_loses_rushed_requests(bool broadcast)
    {
        // The car in issue #41: until the pause is learned, a request right after an answer gets lost, and the first
        // quick test asks every module only once.
        var car = VirtualCar.E90_325i();
        car.LosesRequestsWithin = Ms(25);
        car.AnswersFunctional = broadcast;
        var modules = Db.FindVehicle("E9x")!.Modules.Where(m => car.Ecus.Any(e => e.Address == m.Address)).ToList();
        await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.DCan, ProbeTimeout = Ms(100), ResponseTimeout = Ms(150) });
        await backend.ConnectAsync();
        var scan = await new VehicleScanner(backend, Db).ScanAsync(modules, null);
        Assert.Equal(VirtualCar.Vin, scan.Vin);
        Assert.DoesNotContain(scan.Ecus, e => e.Status is EcuScanStatus.NoResponse or EcuScanStatus.Error || e.FaultsUnread);
    }

    [Fact]
    public void Only_reads_are_asked_again_and_a_silent_one_only_once()
    {
        var car = new ScriptedCar((sent, _) => sent[3] == 0x3E ? [(2, FromEngine(0x7E))] : []);
        var channel = Fast(car);
        channel.RushedWithin = Ms(60_000);   // however slowly this test runs
        int Times(params byte[] request)
        {
            channel.Request(0x12, [0x3E]);
            var before = car.Sent.Count;
            Assert.Null(channel.Request(0x12, request, Ms(30)));
            return car.Sent.Count - before;
        }
        Assert.Equal(1, Times(0x14, 0xFF, 0xFF));         // clearing
        Assert.Equal(1, Times(0x31, 0x06));               // a routine
        Assert.Equal(1, Times(0x2E, 0x30, 0x00, 0x01));   // coding
        Assert.Equal(1, Times(0x30, 0x01, 0x07, 0x01));   // driving a part
        Assert.Equal(2, Times(0x21, 0x55));
        Assert.Equal(1, Times(0x21, 0x55));               // a healthy car isn't slowed down by a value it doesn't have
        Assert.Equal(TimeSpan.Zero, channel.Pause);
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0xFF)]
    public async Task A_blank_vin_in_the_engine_computer_isnt_shown_as_a_vin(byte filler)
    {
        var car = new ScriptedCar((sent, _) => sent[3] == 0x1A ? [(2, FromEngine([0x5A, 0x90, .. Enumerable.Repeat(filler, 17)]))]
            : [(2, FromEngine([0x49, 0x02, 0x01, .. System.Text.Encoding.ASCII.GetBytes(VirtualCar.Vin)]))]);
        await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.DCan });
        await backend.ConnectAsync();
        Assert.Equal(VirtualCar.Vin, await backend.ReadVinAsync());
    }

    [Fact]
    public async Task Values_come_back_straight_after_the_car_was_silent_for_a_moment()
    {
        // Starting the engine: the engine computer misses a few updates while the starter pulls the voltage down.
        var silent = false;
        var inner = VirtualCar.E90_325i();
        var car = new ScriptedCar((sent, _) =>
        {
            if (silent) return [];
            inner.Open();
            inner.Write(sent);
            var buffer = new byte[600];
            var n = inner.Read(buffer, TimeSpan.Zero);
            return n > 0 ? [(1, buffer[..n])] : [];
        });
        await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.DCan });
        await backend.ConnectAsync();
        var dme = Module("E9x.DME");
        var values = backend.GetLiveParameters(dme).Where(p => p.Id is "rpm" or "coolant").ToList();
        Assert.All(await backend.ReadLiveAsync(dme, values), v => Assert.NotNull(v.Value));
        silent = true;
        for (var i = 0; i < 3; i++) Assert.All(await backend.ReadLiveAsync(dme, values), v => Assert.Null(v.Value));
        silent = false;
        Assert.All(await backend.ReadLiveAsync(dme, values), v => Assert.NotNull(v.Value));
    }

    // ---------------------------------------------------------------- DS2

    [Fact]
    public void A_ds2_module_that_misses_a_rushed_request_is_asked_again()
    {
        // Issue #40's logs: three requests sent 0 to 4 ms after another module's answer got none, though the module was there.
        var car = new ScriptedCar((sent, n) => n == 2 ? [(3, sent)] : [(3, sent), (8, Ds2Frame.Build(sent[0], [0xA0, 0x01]))]);
        var channel = Slow(car);
        channel.RushedWithin = Ms(60_000);   // however slowly this test runs
        Assert.NotNull(channel.Request(0x12, [Ds2.Identify], Ms(80)));
        Assert.NotNull(channel.Request(0x32, [Ds2.Identify], Ms(80)));

        // Clearing is never sent twice by itself.
        var deaf = new ScriptedCar((sent, _) => sent[2] == Ds2.ClearFaultMemory ? [(3, sent)] : [(3, sent), (8, Ds2Frame.Build(sent[0], [0xA0, 0x01]))]);
        var other = Slow(deaf);
        other.RushedWithin = Ms(60_000);
        other.Request(0x12, [Ds2.Identify], Ms(80));
        Assert.Null(other.Request(0x12, [Ds2.ClearFaultMemory], Ms(80)));
        Assert.Equal(2, deaf.Sent.Count);
    }

    [Fact]
    public async Task A_busy_ds2_module_is_there_and_says_its_busy()
    {
        var car = new ScriptedCar((sent, _) => [(2, sent), (5, Ds2Frame.Build(sent[0], [Ds2Frame.StatusBusy]))]);
        await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = Ms(80) });
        await backend.ConnectAsync();
        Assert.NotNull(await backend.IdentifyAsync(Module("E46.LCM")));
        Assert.Contains("busy", (await Assert.ThrowsAsync<DiagnosticException>(() => backend.ReadFaultsAsync(Module("E46.LCM")))).Message);
        Assert.Contains("busy", (await Assert.ThrowsAsync<DiagnosticException>(() => backend.ClearFaultsAsync(Module("E46.LCM")))).Message);
    }

    [Fact]
    public void Part_of_a_ds2_answer_isnt_taken_for_the_answer()
    {
        // The body module is address 00, so zeros inside its answer can look like a short answer of their own.
        var reply = Ds2Frame.Build(0x00, [0xA0, 0x00, 0x05, 0x00, 0x00, 0x05, 0x11, 0x22]);
        var car = new ScriptedCar((sent, _) => [(2, sent), (5, reply[..8]), (12, reply[8..])]);
        Assert.Equal(reply[2..^1], Slow(car).Request(0x00, [Ds2.ReadFaultMemory, 0x01], Ms(200))!.Data);

        // A stray byte that looks like the start of an answer doesn't hide the real one.
        var stray = new ScriptedCar((sent, _) => [(2, sent), (5, [0x12, 0x40, .. Ds2Frame.Build(0x12, [0xA0, 0x07])])]);
        Assert.Equal([0xA0, 0x07], Slow(stray).Request(0x12, [Ds2.Identify], Ms(80))!.Data);
    }

    [Fact]
    public void A_cancelled_ds2_request_doesnt_answer_the_next_one()
    {
        using var stop = new CancellationTokenSource();
        var car = new ScriptedCar((sent, _) =>
        {
            if (sent[2] == Ds2.ReadStatus) stop.Cancel();   // right after it's sent: a timer can run late on a busy computer
            return [(2, sent), (300, Ds2Frame.Build(sent[0], sent[2] == Ds2.ReadStatus ? [0xA0, 0x0B] : [0xA0, 0x04]))];
        });
        var channel = Slow(car);
        Assert.ThrowsAny<OperationCanceledException>(() => channel.Request(0x12, [Ds2.ReadStatus, 0x03], ct: stop.Token));
        Assert.Equal([0xA0, 0x04], channel.Request(0x12, [Ds2.ReadFaultMemory, 0x00])!.Data);
    }

    // ---------------------------------------------------------------- OBD-II on the K-line

    private static byte[] Obd(params byte[] data) => KwpFrame.Build(0xF1, 0x10, data);

    /// <summary>An engine computer that answers the fast wake-up, then what the test says (after the echo).</summary>
    private static ScriptedCar KLineEngine(Func<byte[], IEnumerable<(int Ms, byte[] Bytes)>> answer) => new((sent, _) =>
        sent.Length == 5 && sent[3] == 0x81 ? [(2, sent), (20, Obd(0xC1, 0x8F, 0xEF))] : [(2, sent), .. answer(sent[3..^1])]);

    [Fact]
    public void Every_stored_code_is_read_when_the_answers_come_far_apart()
    {
        // More than three codes take several answers, and the standard allows 50 ms between them.
        var car = KLineEngine(_ => [(20, Obd(0x43, 0x01, 0x71, 0x01, 0x74, 0x04, 0x11)), (62, Obd(0x43, 0x03, 0x00, 0x03, 0x01, 0x03, 0x02)), (108, Obd(0x43, 0x03, 0x03, 0, 0, 0, 0))]);
        var codes = new KLineObdChannel(car).Request([0x03]).SelectMany(p => Obd2.DecodeDtcs(p, hasCountByte: false)).ToList();
        Assert.Equal(["P0171", "P0174", "P0411", "P0300", "P0301", "P0302", "P0303"], codes);
    }

    [Fact]
    public void Clearing_waits_while_the_engine_computer_is_still_working()
    {
        var car = KLineEngine(_ => [(20, Obd(0x7F, 0x04, 0x78)), (600, Obd(0x44))]);
        Assert.Equal([0x44], Assert.Single(new KLineObdChannel(car).Request([0x04])));
    }

    [Fact]
    public void A_session_the_engine_computer_dropped_is_started_again()
    {
        // The starter resets the engine computer: it answers again only after a new wake-up.
        var awake = 0;
        var asleep = false;
        var car = new ScriptedCar((sent, _) =>
        {
            if (sent.Length == 5 && sent[3] == 0x81) { awake++; asleep = false; return [(2, sent), (20, Obd(0xC1, 0x8F, 0xEF))]; }
            return asleep ? [(2, sent)] : [(2, sent), (20, Obd(0x41, 0x05, 0x7B))];
        });
        var channel = new KLineObdChannel(car);
        Assert.Single(channel.Request([0x01, 0x05]));
        asleep = true;
        var clock = Stopwatch.StartNew();
        while (channel.Request([0x01, 0x05]).Count == 0) Assert.True(clock.ElapsedMilliseconds < 20000, "it never woke the engine computer again");
        Assert.Equal(2, awake);
    }

    [Fact]
    public void A_slow_wake_up_that_says_kwp2000_is_followed_by_kwp2000_requests()
    {
        var car = new ScriptedCar((sent, _) => sent.Length == 1 ? [(1, sent), (30, [0xCC])]                    // our reply to the key bytes
            : sent[0] == 0xC2 ? [(1, sent), (20, Obd(0x41, 0x05, 0x7B))] : [(1, sent)]);
        using var wake = new WakingCar(car, [0x55, 0xEF, 0x8F]);
        var channel = new KLineObdChannel(wake);
        Assert.Single(channel.Request([0x01, 0x05]));
        Assert.Equal(KLineObdProtocol.Iso14230, channel.Protocol);
    }

    [Fact]
    public void An_engine_computer_that_took_the_slow_wake_up_gets_it_straight_away_next_time()
    {
        // The 2005 E46 330i of issue #52: silent to the fast wake-up, then 55 08 08 and ISO 9141-2.
        var fast = 0;
        var car = new ScriptedCar((sent, _) =>
        {
            if (sent.Length == 5 && sent[3] == 0x81) fast++;
            return sent.Length == 1 ? [(1, sent), (30, [0xCC])] : [(1, sent)];
        });
        using var wake = new WakingCar(car, [0x55, 0x08, 0x08]);
        var channel = new KLineObdChannel(wake);
        Assert.True(channel.Connect());
        Assert.Equal(KLineObdProtocol.Iso9141, channel.Protocol);
        Assert.Equal(1, fast);
        channel.Invalidate();
        Assert.True(channel.Connect());
        Assert.Equal(1, fast);
    }

    [Theory]
    [InlineData(1)]   // the fast wake-up got no answer, and it's waiting for the bus to go quiet
    [InlineData(3)]   // in the middle of the address
    public void Stopping_during_the_slow_wake_up_is_quick_and_frees_the_line(int pulses)
    {
        // Stopped at an exact moment on the line, not after some seconds: a timer runs late on a busy computer.
        using var stop = new CancellationTokenSource();
        var car = new ScriptedCar((_, _) => []);
        car.LineChanged = () => { if (car.Sent.Count > 0 && car.Breaks == pulses) stop.Cancel(); };
        Assert.ThrowsAny<OperationCanceledException>(() => new KLineObdChannel(car).Connect(stop.Token));
        Assert.Equal(pulses, car.Breaks);   // nothing more was sent
        Assert.False(car.Break);
    }

    [Fact]
    public async Task Live_data_on_the_k_line_carries_on_when_the_engine_computer_comes_back()
    {
        var off = false;
        await using var backend = new NativeBackend(new SwitchedCar(VirtualCar.E46_325i(), () => off), new NativeBackendOptions { Mode = CableMode.KLine });
        await backend.ConnectAsync();
        var dme = Module("E46.DME");
        var values = backend.GetLiveParameters(dme).Where(p => p.Id is "rpm" or "coolant").ToList();
        Assert.All(await backend.ReadLiveAsync(dme, values), v => Assert.NotNull(v.Value));
        off = true;
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 4500)
        {
            var none = await backend.ReadLiveAsync(dme, values);
            Assert.Equal(["coolant", "rpm"], none.Select(v => v.Parameter.Id).Order().ToArray());
            Assert.All(none, v => Assert.Null(v.Value));
        }
        off = false;
        clock.Restart();
        while ((await backend.ReadLiveAsync(dme, values)).Any(v => v.Value is null)) Assert.True(clock.ElapsedMilliseconds < 20000, "the values never came back");
    }

    /// <summary>Sends the sync and key bytes once the eight bits of the 5-baud address have gone out.</summary>
    private sealed class WakingCar(ScriptedCar inner, byte[] keyBytes) : ITransport
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastEdge;
        private bool _ready;
        private bool _slow;
        public string Name => inner.Name;
        public bool IsOpen => inner.IsOpen;
        public bool? IgnitionOn => null;
        public void Open() => inner.Open();
        public void Close() => inner.Close();
        public void Configure(int baudRate, SerialParity parity) => inner.Configure(baudRate, parity);
        public void SetDtr(bool on) { }
        public void SetRts(bool on) { }
        public void Dispose() => inner.Dispose();
        public void DiscardInput() => inner.DiscardInput();
        public void Write(ReadOnlySpan<byte> data) => inner.Write(data);
        public void SetBreak(bool on)
        {
            var now = _clock.Elapsed.TotalMilliseconds;
            if (now - _lastEdge is > 150 and < 260) _slow = true;
            _lastEdge = now;
            _ready = _slow && !on;
            inner.SetBreak(on);
        }
        public int Read(Span<byte> buffer, TimeSpan timeout)
        {
            if (!_ready) return inner.Read(buffer, timeout);
            _ready = _slow = false;
            keyBytes.CopyTo(buffer);
            return keyBytes.Length;
        }
    }

    [Fact]
    public async Task Obd_is_tried_again_after_the_ignition_was_off()
    {
        // The first read happens with the ignition off: nothing answers. That says nothing about this engine computer.
        var off = true;
        var inner = VirtualCar.E46_325i();
        await using var backend = new NativeBackend(new SwitchedCar(inner, () => off), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = Ms(80), ResponseTimeout = Ms(80) });
        await backend.ConnectAsync();
        var dme = Module("E46.DME");
        await Assert.ThrowsAsync<DiagnosticException>(() => backend.ReadFaultsAsync(dme));
        off = false;
        Assert.Contains(await backend.ReadFaultsAsync(dme), f => f.Code == "P0171");
    }

    private sealed class SwitchedCar(ITransport inner, Func<bool> off) : ITransport
    {
        public string Name => inner.Name;
        public bool IsOpen => inner.IsOpen;
        public bool? IgnitionOn => null;
        public void Open() => inner.Open();
        public void Close() => inner.Close();
        public void Configure(int baudRate, SerialParity parity) => inner.Configure(baudRate, parity);
        public void SetBreak(bool on) => inner.SetBreak(on);
        public void SetDtr(bool on) { }
        public void SetRts(bool on) { }
        public void Dispose() => inner.Dispose();
        public void DiscardInput() => inner.DiscardInput();
        public void Write(ReadOnlySpan<byte> data) { if (!off()) inner.Write(data); }
        public int Read(Span<byte> buffer, TimeSpan timeout) => inner.Read(buffer, timeout);
    }
}

[Collection("Network")]
public class NetworkBusTests
{
    [Fact]
    public void A_network_cable_gets_even_parity_for_ds2()
    {
        // RFC 2217, SET-PARITY: 1 none, 2 odd, 3 even, 4 mark. DS2 needs even.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var transport = new NetworkTransport($"rfc2217://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        transport.Open();
        using var server = listener.AcceptTcpClient();
        transport.Configure(9600, SerialParity.Even);
        transport.Configure(9600, SerialParity.Odd);
        server.ReceiveTimeout = 10_000;
        var got = new byte[256];
        var sent = "";
        while (!sent.Contains("FFFA2C0302FFF0")) sent += Convert.ToHexString(got, 0, server.GetStream().Read(got, 0, got.Length));
        var even = sent.IndexOf("FFFA2C0303FFF0", StringComparison.Ordinal);
        Assert.True(even >= 0, sent);
        Assert.True(sent.IndexOf("FFFA2C0302FFF0", StringComparison.Ordinal) > even, sent);
        listener.Stop();
    }

    [Fact]
    public void A_network_cable_starts_clean_after_the_connection_dropped()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var transport = new NetworkTransport($"rfc2217://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        transport.Open();
        var buffer = new byte[16];
        using (var first = listener.AcceptTcpClient())
        {
            // Ignition on, one data byte, then cut off in the middle of a command.
            first.GetStream().Write([255, 250, 44, 107, 0x20, 255, 240, 0x01, 255, 250, 44]);
            Assert.Equal(1, transport.Read(buffer, TimeSpan.FromSeconds(2)));
            Assert.True(transport.IgnitionOn);
            Thread.Sleep(50);
        }
        transport.Close();
        transport.Open();
        using var second = listener.AcceptTcpClient();
        Assert.Null(transport.IgnitionOn);
        second.GetStream().Write([0x80, 0x12]);
        Assert.Equal(2, transport.Read(buffer, TimeSpan.FromSeconds(2)));
        listener.Stop();
    }
}
