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

using System.Text;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Recording what a service function sends in EDIABAS mode, so it can later work without BMW files.</summary>
public class ServiceCaptureTests
{
    private static readonly ServiceLibrary Library = ServiceLibrary.Load();
    private static readonly EcuDefinition Vgsg = new() { Id = "E9x.VGSG", Name = "Transfer case control (VGSG)", Address = 0x19, Protocol = BusProtocol.BmwFast };

    // Made-up telegrams in BMW-FAST framing (format byte 0x80 + length, target, source, data). The request bytes are
    // placeholders for the tests, not what any BMW job sends.
    private static byte[] ToModule(params byte[] data) => [(byte)(0x80 | data.Length), 0x19, 0xF1, .. data];
    private static byte[] FromModule(params byte[] data) => [(byte)(0x80 | data.Length), 0xF1, 0x19, .. data, 0x00];

    [Fact]
    public void Bmw_fast_telegrams_are_unwrapped()
    {
        Assert.True(Telegram.TryParseBmwFast(ToModule(0x31, 0xAA), out var target, out var source, out var data));
        Assert.Equal(0x19, target);
        Assert.Equal(0xF1, source);
        Assert.Equal(new byte[] { 0x31, 0xAA }, data);

        // Length 0 in the format byte: the length is in the fourth byte. A checksum after the data is ignored.
        byte[] longForm = [0x80, 0xF1, 0x19, 0x02, 0x71, 0xAA, 0x5C];
        Assert.True(Telegram.TryParseBmwFast(longForm, out _, out _, out var reply));
        Assert.Equal(new byte[] { 0x71, 0xAA }, reply);

        Assert.False(Telegram.TryParseBmwFast([0x12, 0x04, 0x00, 0x16], out _, out _, out _));   // a DS2 telegram
        Assert.False(Telegram.TryParseBmwFast([0x85, 0x19, 0xF1, 0x31], out _, out _, out _));   // shorter than it says
    }

    private static byte[] Ds2(byte address, params byte[] data)
    {
        byte[] t = [address, (byte)(data.Length + 3), .. data, 0x00];
        for (var i = 0; i < t.Length - 1; i++) t[^1] ^= t[i];
        return t;
    }

    [Fact]
    public void Ds2_telegrams_are_unwrapped_and_captured_for_k_line_modules()
    {
        Assert.True(Telegram.TryParseDs2([0xA4, 0x05, 0x04, 0x00, 0xA5], out var address, out var data));   // a real E46 airbag request
        Assert.Equal(0xA4, address);
        Assert.Equal(new byte[] { 0x04, 0x00 }, data);
        Assert.False(Telegram.TryParseDs2([0xA4, 0x05, 0x04, 0x00, 0xA6], out _, out _));   // wrong checksum
        Assert.False(Telegram.TryParseDs2([0xA4, 0x09, 0x04, 0x00, 0xA5], out _, out _));   // shorter than it says

        // The cluster sits at 0x80, which also looks like a BMW-FAST format byte: the module's protocol decides.
        var ike = new EcuDefinition { Id = "E46.IKE", Name = "Instrument cluster", Address = 0x80, Protocol = BusProtocol.Ds2 };
        var f = Library.All.First(x => x.Id == "transfer-case-relearn");
        var at = DateTimeOffset.Now;
        var c = ServiceCapture.From(f, "KOMBI46", ike, ["PLACEHOLDER_JOB"], new Dictionary<string, string>(), new ServiceOutcome(true, "Done.", []),
            [new CapturedExchange(at, Ds2(0x80, 0x0C, 0x01), Ds2(0x80, 0xA0)), new CapturedExchange(at, Ds2(0x12, 0x00), Ds2(0x12, 0xA0))], "0.99.59");
        Assert.Equal(ServiceCapture.Ds2, c.Protocol);
        var r = Assert.Single(c.Requests);
        Assert.Equal("0C01", r.Request);
        Assert.Equal("A0", r.Reply);
        Assert.Equal(1, c.Skipped);
        Assert.Equal(ServiceCapture.Ds2, ServiceCapture.Load(c.ToJson()).Protocol);

        var review = CaptureReviewer.Review(c);
        Assert.False(review.Usable);
        Assert.Contains(review.Findings, x => x.Contains("kept as evidence"));
    }

    [Fact]
    public void Anything_shaped_like_a_vin_is_blanked()
    {
        var vin = Encoding.ASCII.GetBytes("WBAPK73559A000000");
        byte[] reply = [0x5A, 0x90, .. vin, 0x01];
        Assert.Equal(1, Telegram.RemoveVins(reply));
        Assert.All(reply[2..19], b => Assert.Equal(0, b));
        Assert.Equal(0x5A, reply[0]);
        Assert.Equal(0x01, reply[^1]);

        byte[] shortVin = [0x1A, .. Encoding.ASCII.GetBytes("PK12345")];
        Assert.Equal(1, Telegram.RemoveVins(shortVin));

        byte[] plain = [0x71, 0x30, 0x01, 0x02];
        Assert.Equal(0, Telegram.RemoveVins(plain));
        Assert.Equal(new byte[] { 0x71, 0x30, 0x01, 0x02 }, plain);
    }

    private static ServiceCapture Capture(bool succeeded, params (byte[] Sent, byte[]? Received)[] exchanges)
    {
        var f = Library.All.First(x => x.Id == "transfer-case-relearn");
        var at = DateTimeOffset.Now;
        var list = exchanges.Select((x, i) => new CapturedExchange(at.AddSeconds(i), x.Sent, x.Received)).ToList();
        return ServiceCapture.From(f, "VGSG90", Vgsg, ["STEUERN_FUNKTIONSPRUEFUNG"], new Dictionary<string, string>(),
            new ServiceOutcome(succeeded, succeeded ? "Done." : "Refused.", []), list, "0.99.49");
    }

    [Fact]
    public void A_capture_keeps_only_the_functions_module_and_survives_a_round_trip()
    {
        var c = Capture(true,
            (ToModule(0x10, 0x86), FromModule(0x50, 0x86)),
            ([0x82, 0x12, 0xF1, 0x21, 0x01], null),                    // another module: left out
            (ToModule(0x31, 0xAA), FromModule(0x71, 0xAA)));
        Assert.Equal(2, c.Requests.Count);
        Assert.Equal(1, c.Skipped);
        Assert.Equal("31AA", c.Requests[1].Request);
        Assert.Equal("71AA", c.Requests[1].Reply);
        Assert.Equal("vgsg90", c.Variant);

        var back = ServiceCapture.Load(c.ToJson());
        Assert.Equal(c.Requests, back.Requests);
        Assert.Equal("transfer-case-relearn", back.Function);
        Assert.Throws<DiagnosticException>(() => ServiceCapture.Load("{\"format\": \"something else\"}"));
    }

    [Fact]
    public void A_routine_the_module_accepted_becomes_a_recipe()
    {
        var review = CaptureReviewer.Review(Capture(true,
            (ToModule(0x10, 0x86), FromModule(0x50, 0x86)),               // session: the connection does this itself
            (ToModule(0x31, 0xAA), FromModule(0x7F, 0x31, 0x78)),         // "busy, wait" is fine
            (ToModule(0x31, 0xAA), FromModule(0x71, 0xAA)),
            (ToModule(0x32, 0xAA), FromModule(0x72, 0xAA))));
        Assert.True(review.Usable, string.Join("\n", review.Findings));
        Assert.Equal("native_steps=[N(\"31AA\", \"71AA\")], native_stop=[\"32AA\"], only=[\"vgsg90\"]", review.Recipe);
    }

    [Theory]
    [InlineData(new byte[] { 0x2E, 0x01 }, new byte[] { 0x6E, 0x01 }, "writing data")]
    [InlineData(new byte[] { 0x11, 0x01 }, new byte[] { 0x51, 0x01 }, "restarting the module")]
    [InlineData(new byte[] { 0x27, 0x01 }, new byte[] { 0x67, 0x01 }, "security access")]
    public void Anything_but_routines_outputs_and_reads_keeps_the_function_ediabas_only(byte[] request, byte[] reply, string said)
    {
        var review = CaptureReviewer.Review(Capture(true, (ToModule(0x31, 0xAA), FromModule(0x71, 0xAA)), (ToModule(request), FromModule(reply))));
        Assert.False(review.Usable);
        Assert.Null(review.Recipe);
        Assert.Contains(review.Findings, f => f.Contains(said) && f.Contains("EDIABAS-only"));
    }

    [Fact]
    public void A_refusal_or_a_failed_run_is_not_a_recipe()
    {
        var refused = CaptureReviewer.Review(Capture(true, (ToModule(0x31, 0xAA), FromModule(0x7F, 0x31, 0x22))));
        Assert.False(refused.Usable);
        Assert.Contains(refused.Findings, f => f.Contains("refused"));

        var failed = CaptureReviewer.Review(Capture(false, (ToModule(0x31, 0xAA), FromModule(0x71, 0xAA))));
        Assert.False(failed.Usable);
        Assert.Contains(failed.Findings, f => f.Contains("didn't finish"));
    }

    [Fact]
    public async Task Running_a_function_in_ediabas_mode_captures_what_the_job_sent()
    {
        var f = Library.All.First(x => x.Id == "transfer-case-relearn");
        var plan = ServiceRunner.Availability(f, Vgsg, "VGSG90", true, canRunJobs: true, canSendRaw: false);
        Assert.True(plan.Available, plan.Reason);
        var car = new FakeEdiabas(ToModule(0x31, 0xAA), FromModule(0x71, 0xAA));
        var outcome = await ServiceRunner.RunAsync(f, plan with { Implementation = plan.Implementation! with { Steps = [new ServiceStep("STEUERN_FUNKTIONSPRUEFUNG", "")] } },
            car, Vgsg);
        Assert.True(outcome.Success, outcome.Message);
        var capture = Assert.IsType<ServiceCapture>(outcome.Capture);
        Assert.Equal("31AA", Assert.Single(capture.Requests).Request);
        Assert.Contains("STEUERN_FUNKTIONSPRUEFUNG", capture.Jobs);
        Assert.Equal(0, car.ActiveCaptures);   // the capture ends with the function
    }

    /// <summary>EDIABAS mode in miniature: each job sends one telegram, which an active capture sees.</summary>
    private sealed class FakeEdiabas(byte[] sends, byte[] answer) : IDiagnosticBackend, IJobRunner, IRequestCapture
    {
        private readonly List<RequestCapture> _captures = [];
        public int ActiveCaptures => _captures.Count;

        public RequestCapture StartCapture()
        {
            var c = new RequestCapture(x => _captures.Remove(x));
            _captures.Add(c);
            return c;
        }

        public Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> RunJobAsync(string sgbd, string job, string arguments, CancellationToken ct = default)
        {
            foreach (var c in _captures.ToList()) c.Add(sends, answer);
            return Task.FromResult<IReadOnlyList<IReadOnlyDictionary<string, string>>>([new Dictionary<string, string> { ["JOB_STATUS"] = "OKAY" }]);
        }

        public Task<IReadOnlyList<string>> ListJobsAsync(string sgbd, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public string Name => "fake EDIABAS";
        public BackendCapabilities Capabilities => BackendCapabilities.None;
        public bool? IgnitionOn => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<string?> ReadVinAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<EcuIdentity?>(new EcuIdentity());
        public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Fault>>([]);
        public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.CompletedTask;
        public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) => [];
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LiveValue>>([]);
    }
}
