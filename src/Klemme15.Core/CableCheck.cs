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

public enum HostOs { Windows, Linux, MacOs, Other }

/// <summary>What the computer knows about the USB serial adapter behind a port, before anything is sent on it.</summary>
public sealed record CableFacts
{
    public required string Port { get; init; }
    public HostOs Os { get; init; }

    /// <summary>USB vendor and product id ("0403", "6001"), when the system says.</summary>
    public string? VendorId { get; init; }
    public string? ProductId { get; init; }
    public string? Serial { get; init; }

    /// <summary>The FTDI latency timer in milliseconds, when it can be read (Windows and Linux).</summary>
    public int? LatencyMs { get; init; }

    /// <summary>The chip was guessed from the port's name (macOS), not reported by the system.</summary>
    public bool VendorGuessed { get; init; }

    /// <summary>False when the port couldn't be opened (another program has it); null when not tried.</summary>
    public bool? PortFree { get; init; }
    public string? PortError { get; init; }
}

public sealed record CableFinding(CheckLevel Level, string Title, string Detail)
{
    /// <summary>Another program holds the port: connecting can't work.</summary>
    public bool PortInUse { get; init; }
}

/// <summary>
/// The cable check run before connecting: is it an FTDI chip (what K+DCAN cables use), does it show the known signs
/// of a cloned chip, is its latency timer set for speed, is the port free. A clone can only be suspected from these
/// signs, never proven, and the check says so.
/// </summary>
public static class CableCheck
{
    public const string Ftdi = "0403";

    /// <summary>The serial number burnt into a huge number of cloned FT232R chips.</summary>
    public const string ClonedSerial = "A50285BI";

    private static readonly Dictionary<string, string> OtherChips = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1A86"] = "WCH CH340/CH341", ["067B"] = "Prolific PL2303", ["10C4"] = "Silicon Labs CP210x",
    };

    public static IReadOnlyList<CableFinding> Assess(CableFacts f)
    {
        var list = new List<CableFinding>();
        if (f.PortFree == false)
            list.Add(new(CheckLevel.Warn, CoreText.F($"{f.Port} is in use by another program"),
                CoreText.F($"Close INPA, Tool32, NCS Expert, a terminal or any other diagnostic app that has the cable open, then try again.{(f.PortError is { Length: > 0 } e ? $" ({e})" : "")}")) { PortInUse = true });

        var isFtdi = string.Equals(f.VendorId, Ftdi, StringComparison.OrdinalIgnoreCase);
        if (isFtdi && f.ProductId == "0000")
            list.Add(new(CheckLevel.Warn, CoreText.T("This chip looks like a counterfeit FTDI that FTDI's driver disabled"),
                CoreText.T("Its USB product ID reads 0000, which is what an FTDI driver released in 2014 did to counterfeit chips. This cable will very likely not connect reliably: a cable with a genuine FTDI chip is the fix.")));
        // Windows adds the interface letter to the serial ("A50285BIA"), hence StartsWith.
        else if (isFtdi && f.Serial?.StartsWith(ClonedSerial, StringComparison.OrdinalIgnoreCase) == true)
            list.Add(new(CheckLevel.Ask, CoreText.T("This is probably a cloned FTDI chip"),
                CoreText.F($"Its serial number, {ClonedSerial}, is shared by a huge number of cloned FT232R chips. Many clones work fine, but they're the most common cause of dropped connections and timeouts. If you see those, try a cable with a genuine FTDI chip before blaming the car.")));
        else if (f.VendorId is { } v && OtherChips.TryGetValue(v, out var chip))
            list.Add(new(CheckLevel.Ask, CoreText.F($"This adapter uses a {chip} chip, not FTDI"),
                CoreText.T("BMW K+DCAN cables are built around an FTDI chip, and that's what Klemme15 is tested with. Other chips can work on K-line cars but their timing is less dependable. If connections drop, an FTDI cable is the fix.")));
        else if (isFtdi && f.VendorGuessed)
            list.Add(new(CheckLevel.Info, CoreText.T("Probably an FTDI chip"),
                CoreText.T("macOS only gives the port's name, which looks like an FTDI cable's. Apple's own driver names some other chips the same way, so this can't be confirmed here.")));
        else if (isFtdi)
            list.Add(new(CheckLevel.Good, CoreText.T("FTDI chip"), f.Serial is { Length: > 0 } s ? CoreText.F($"An FTDI USB serial chip (serial {s}), as K+DCAN cables use.") : CoreText.T("An FTDI USB serial chip, as K+DCAN cables use.")));
        else if (f.VendorId is null && f.Os != HostOs.MacOs)
            list.Add(new(CheckLevel.Info, CoreText.T("Couldn't identify the adapter"),
                CoreText.T("The system didn't say which chip is behind this port. If it's a Bluetooth or built-in serial port, pick the USB cable's port instead.")));

        if (isFtdi && f.ProductId != "0000")
        {
            if (f.LatencyMs is { } ms and > 1)
                list.Add(new(CheckLevel.Ask, CoreText.F($"Your cable latency is set to {ms} ms: set it to 1 ms"),
                    f.Os switch
                    {
                        HostOs.Windows => CoreText.F($"The cable holds incoming data for up to {ms} ms before passing it on, which slows every exchange with the car and can cause timeouts on slower modules. Device Manager → Ports (COM & LPT) → USB Serial Port ({f.Port}) → Properties → Port Settings → Advanced → Latency Timer (msec): choose 1, then OK, unplug the cable and plug it back in."),
                        HostOs.Linux => CoreText.F($"The cable holds incoming data for up to {ms} ms before passing it on. Set it to 1 ms with: echo 1 | sudo tee /sys/bus/usb-serial/devices/{Path.GetFileName(f.Port)}/latency_timer (it resets when the cable is unplugged; a udev rule makes it permanent)."),
                        _ => CoreText.F($"The cable holds incoming data for up to {ms} ms before passing it on. Set its latency timer to 1 ms in the driver settings."),
                    }));
            else if (f.LatencyMs is 1)
                list.Add(new(CheckLevel.Good, CoreText.T("Latency set to 1 ms"), CoreText.T("The cable passes data on immediately: the fastest, most reliable setting.")));
            else if (f.Os == HostOs.MacOs)
                list.Add(new(CheckLevel.Info, CoreText.T("Latency can't be checked on macOS"),
                    CoreText.T("macOS doesn't let apps read the cable's latency timer. Klemme15 works with the default; if connections drop, try the cable on Windows or Linux to rule it out.")));
        }
        return list.OrderByDescending(x => x.Level).ToList();
    }

    /// <summary>The line under Check cable after a press: when it ran, and whether anything needs attention.</summary>
    public static string CheckedNote(IReadOnlyList<CableFinding> findings, DateTime at)
    {
        var when = CoreText.F($"Checked at {at:HH:mm}.");
        return findings.Any(f => f.Level is CheckLevel.Warn or CheckLevel.Ask)
            ? when + CoreText.T(" Have a look at the points above.")
            : when + CoreText.T(" Nothing wrong that this computer can see. This checks the cable and the port, not the car: the quick test shows which modules answer.");
    }

    /// <summary>How EDIABAS mode's error starts for a module whose BMW file isn't in the user's folder.</summary>
    public static string EdiabasNoFile => CoreText.T("Your BMW files folder has no file for this module");

    /// <summary>Whether a module's error is that one, in the language this session's messages are in.</summary>
    public static bool IsNoFile(string? error) =>
        error?.StartsWith(EdiabasNoFile, StringComparison.Ordinal) == true;

    /// <summary>
    /// After a quick test in EDIABAS mode that reached the car only partly (the engine didn't answer). Null when the
    /// result looks normal. <paramref name="missingFiles"/> counts modules whose BMW file isn't in the user's folder.
    /// </summary>
    public static string? EdiabasPartialHelp(int answered, bool engineAnswered, int missingFiles)
    {
        if (engineAnswered) return missingFiles > 0
            ? CoreText.F($"Your BMW files folder has no file for {missingFiles} of this car's modules, so EDIABAS mode can't ask them. Copy the complete Ecu folder from your BMW software, or switch EDIABAS mode off for the quick test.")
            : null;
        var reached = answered == 0 ? CoreText.T("no module") : answered == 1 ? CoreText.T("only one module") : CoreText.F($"only {answered} modules");
        var files = missingFiles > 0 ? CoreText.F($" Your BMW files folder has no file for {missingFiles} of them, so the folder may be incomplete or from other BMW software.") : "";
        return CoreText.F($"EDIABAS mode reached {reached}, and not the engine.{files} Klemme15's own connection doesn't need BMW files: untick 'Use my own BMW files (EDIABAS mode)' in the Garage and run the quick test again. Switch EDIABAS mode on only for a function that needs it, and send us the traffic log (Log page) so we can see why.");
    }

    /// <summary>
    /// After a quick test on a K-line car where only powertrain modules (engine, gearbox) answered and nothing else did.
    /// On these cars the engine and gearbox use OBD pin 7 and the rest of the car pin 8, so this is what a cable that
    /// doesn't connect pins 7 and 8 looks like (issue #40: an E46 whose DME and EGS answered and no other module did).
    /// Null when the result doesn't look like that.
    /// </summary>
    public static string? KLinePartialHelp(VehicleScanResult scan)
    {
        static bool Answered(EcuScanResult r) => r.Status is EcuScanStatus.Ok or EcuScanStatus.Faults;
        var answered = scan.Ecus.Where(Answered).ToList();
        if (answered.Count == 0 || answered.Any(r => r.Ecu.Category != "Powertrain")) return null;
        if (scan.Ecus.Count(r => r.Ecu.Category != "Powertrain" && r.Status == EcuScanStatus.NoResponse) < 3) return null;
        return CoreText.T("Only the engine and gearbox answered. On K-line cars like the E46 those two use OBD pin 7 and the rest of the car uses pin 8, so the cable has to connect pins 7 and 8. Put the cable's switch in the K-line position (on some cables it's labelled for the E46 era, or pins 7 and 8), unplug the cable and plug it back in, then run the quick test again. If that changes nothing and your car has a round 20-pin plug under the bonnet, try that plug with a 20-pin adapter: on some early cars it's the only way to reach every module. If one switch position reaches the engine and another reaches everything else, the cable connects only one of the two pins at a time: run the quick test once in each position.");
    }

    /// <summary>
    /// After a quick test on a K-line car where the modules on pin 8 answered and the engine computer on pin 7 stayed
    /// silent in every way it can be asked (issue #52). Null when the result doesn't look like that.
    /// </summary>
    public static string? KLineNoEngineHelp(VehicleScanResult scan)
    {
        if (!scan.Ecus.Any(r => r.Ecu.IsEngine && r.Status == EcuScanStatus.NoResponse)) return null;
        static bool Answered(EcuScanResult r) => r.Status is EcuScanStatus.Ok or EcuScanStatus.Faults;
        if (scan.Ecus.Any(r => Answered(r) && r.Ecu.Category == "Powertrain") || scan.Ecus.Count(Answered) < 3) return null;
        return CoreText.T("The rest of the car answered, but not the engine. On K-line cars like the E46 the engine computer uses OBD pin 7 and most other modules use pin 8, so the cable may reach only pin 8 with its switch where it is now. Unplug the cable, move the switch to the other position, plug it back in and run the quick test again. If the engine answers there, use that position for the engine and this one for the rest of the car.");
    }

    public static string NoAnswerHelp(bool dcan) => dcan
        ? CoreText.T("No module answered. Check that the cable switch is on D-CAN, the ignition is on (key position 2), and the cable passes its check in the Garage. Some cheap cables have pins 7 and 8 permanently bridged: they work on K-line cars (E46 era) but not on D-CAN cars like the E90 family. If moving the switch changes nothing, the cable is the likely cause.")
        : CoreText.T("No module answered. Check that the cable switch is on K-line, the ignition is on (key position 2), and the cable passes its check in the Garage. On E46-era cars the cable needs pins 7 and 8 connected, which is what the K-line position of the switch does.");
}
