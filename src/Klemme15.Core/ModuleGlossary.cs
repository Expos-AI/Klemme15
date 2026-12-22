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

/// <summary>What each module does, in a sentence, for people who don't know BMW's abbreviations.</summary>
public static class ModuleGlossary
{
    private static readonly Dictionary<string, string> What = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DME"] = CoreText.Key("The engine computer: fuel, ignition, emissions and the check engine light."),
        ["EGS"] = CoreText.Key("Controls the automatic gearbox: shifting and its adaptations."),
        ["DSC"] = CoreText.Key("Anti-lock brakes, traction and stability control."),
        ["ACSM"] = CoreText.Key("Airbags, seat belt tensioners and crash sensors."),
        ["MRS"] = CoreText.Key("Airbags, seat belt tensioners and crash sensors."),
        ["CAS"] = CoreText.Key("Recognises the key and lets the car start; also the steering lock and the start button."),
        ["EWS"] = CoreText.Key("The immobiliser: recognises the key and lets the engine start."),
        ["KOMBI"] = CoreText.Key("The instrument cluster: gauges, warning lights, mileage and service reminders."),
        ["IKE"] = CoreText.Key("The instrument cluster: gauges, warning lights, mileage and service reminders."),
        ["FRM"] = CoreText.Key("Footwell module: exterior and interior lights, front windows and mirrors."),
        ["JBE"] = CoreText.Key("Junction box: power distribution, wipers, rear windows, central locking and many relays."),
        ["KBM"] = CoreText.Key("Body module: central locking, windows, wipers and interior lights."),
        ["GM"] = CoreText.Key("Body module: central locking, windows, wipers and interior lights."),
        ["GM5"] = CoreText.Key("Body module: central locking, windows, wipers and interior lights."),
        ["LM"] = CoreText.Key("Light module: headlights, tail lights, indicators and bulb monitoring."),
        ["LCM"] = CoreText.Key("Light module: headlights, tail lights, indicators and bulb monitoring."),
        ["IHKA"] = CoreText.Key("Heating and air conditioning."),
        ["SZL"] = CoreText.Key("Steering column switches: indicators, wipers, steering angle sensor and the airbag clock spring."),
        ["LWS"] = CoreText.Key("Steering angle sensor, used by stability control."),
        ["EKPS"] = CoreText.Key("Runs the electric fuel pump in the tank."),
        ["PDC"] = CoreText.Key("Parking sensors."),
        ["CIC"] = CoreText.Key("The head unit: radio, navigation and iDrive screen."),
        ["CCCA"] = CoreText.Key("Part of the navigation and iDrive head unit."),
        ["RAD"] = CoreText.Key("The radio and its display."),
        ["NAV"] = CoreText.Key("The navigation computer."),
        ["FZD"] = CoreText.Key("Roof console: sunroof, interior lights, rain and light sensor, alarm sensors."),
        ["SHD"] = CoreText.Key("The sunroof motor."),
        ["RLS"] = CoreText.Key("Rain and light sensor for automatic wipers and headlights."),
        ["VGSG"] = CoreText.Key("Transfer case control for all-wheel drive (xDrive)."),
        ["RDC"] = CoreText.Key("Tyre pressure monitoring."),
        ["CVM"] = CoreText.Key("The convertible top."),
        ["EPS"] = CoreText.Key("Electric power steering."),
        ["AFS"] = CoreText.Key("Active steering."),
        ["LDM"] = CoreText.Key("Cruise control."),
        ["ACC"] = CoreText.Key("Radar cruise control."),
        ["EDC"] = CoreText.Key("Electronic dampers."),
        ["EMF"] = CoreText.Key("The electric parking brake."),
        ["EHC"] = CoreText.Key("Rear air suspension (self-levelling)."),
        ["TEL"] = CoreText.Key("The built-in telephone and Bluetooth."),
        ["AMP"] = CoreText.Key("The audio amplifier."),
        ["DWA"] = CoreText.Key("The alarm system."),
        ["SMFA"] = CoreText.Key("Driver's seat memory and adjustment."),
        ["SMBF"] = CoreText.Key("Passenger seat memory and adjustment."),
        ["ZBE"] = CoreText.Key("The iDrive controller knob."),
        ["CID"] = CoreText.Key("The iDrive display."),
        ["HUD"] = CoreText.Key("The head-up display."),
        ["MFL"] = CoreText.Key("Steering wheel buttons."),
        ["SINE"] = CoreText.Key("The alarm siren and tilt sensor."),
        ["AHM"] = CoreText.Key("Trailer module."),
        ["CDC"] = CoreText.Key("The CD changer."),
        ["VM"] = CoreText.Key("The TV and video module."),
        ["SDARS"] = CoreText.Key("Satellite radio."),
        ["MOSTGW"] = CoreText.Key("Gateway between the entertainment network and the rest of the car."),
        ["PGS"] = CoreText.Key("Comfort access: keyless entry and start."),
        ["HKL"] = CoreText.Key("The power tailgate."),
    };

    /// <summary>A sentence on what the module does, or null when it isn't in the glossary.</summary>
    public static string? For(EcuDefinition ecu)
    {
        var id = ecu.Id.Contains('.') ? ecu.Id[(ecu.Id.LastIndexOf('.') + 1)..] : ecu.Id;
        return What.GetValueOrDefault(id) is { } what ? CoreText.T(what) : null;
    }

    /// <summary>"Engine (DME)" plus what it does, for a tooltip.</summary>
    public static string Describe(EcuDefinition ecu) => For(ecu) is { } what ? $"{ecu.Name}\n{what}" : ecu.Name;
}
