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
using System.Text.RegularExpressions;
using Klemme15.Core.Coding;

namespace Klemme15.Core;

/// <summary>
/// The jobs Klemme15 refuses to run, whoever asks (the Expert page, the command line, a service function). It keeps
/// the promises in docs/LEGAL.md true even when someone types a job name by hand: no flashing, nothing that reads or
/// changes keys or the immobiliser, no mileage changes, and no writes to the key module (CAS) other than clearing the
/// steering lock's counters.
/// </summary>
public static partial class JobPolicy
{
    /// <summary>
    /// The only jobs that may change anything in the key module: the steering lock counter reset (docs/LEGAL.md) and
    /// clearing its fault and info memory, like every other module's.
    /// </summary>
    public static readonly IReadOnlyList<string> KeyModuleWrites = ["STEUERN_ELVCOUNTER_CAS_LOESCHEN", "STEUERN_ELVCOUNTER_ELV_LOESCHEN", "FS_LOESCHEN", "IS_LOESCHEN"];

    /// <summary>Why Klemme15 won't run this job, or null when it may.</summary>
    /// <param name="arguments">What the job is given: newer files have one general job that takes the name of what to do.</param>
    public static string? Refusal(string sgbd, string job, string? arguments = null)
    {
        var j = Fold(job);
        var s = FileName(sgbd);
        // Jobs that start with an underscore only look something up in the file; nothing is sent to the car.
        if (!j.StartsWith('_') && !string.IsNullOrWhiteSpace(arguments) && ArgumentRefusal(j, arguments) is { } named) return named;
        if (Flash().IsMatch(j))
            return CoreText.F($"Klemme15 never flashes or reprograms a module's software, so it won't run {job}.");
        if (Immobiliser().IsMatch(j) || !IsRead(j) && ImmobiliserWrite().IsMatch(j))
            return CoreText.F($"Klemme15 never reads or changes keys or the immobiliser, so it won't run {job}.");
        if (Mileage().IsMatch(j) && !IsRead(j))
            return CoreText.F($"Klemme15 only ever reads mileage, so it won't run {job}.");
        if ((s.StartsWith("CAS", StringComparison.Ordinal) || s.StartsWith("D_CAS", StringComparison.Ordinal) || s == "D_0040") && !IsRead(j) && !KeyModuleWrites.Contains(j))
            return CoreText.F($"Klemme15 doesn't write to the key module (CAS), apart from clearing the steering lock's counters, so it won't run {job}.");
        // Older cars have the immobiliser as a module of its own. (Its address group, D_0044, is the sunroof on newer
        // cars, so that name alone says nothing: the EDIABAS backend checks again with the file the group turns out to be.)
        if ((s.StartsWith("EWS", StringComparison.Ordinal) || s.StartsWith("D_EWS", StringComparison.Ordinal)) && !IsRead(j) && j is not ("FS_LOESCHEN" or "IS_LOESCHEN"))
            return CoreText.F($"Klemme15 doesn't write to the immobiliser module (EWS), so it won't run {job}.");
        return null;
    }

    /// <summary>A forbidden thing named in a job's arguments. Whole words only: an injector code may contain any letters.</summary>
    private static string? ArgumentRefusal(string job, string arguments)
    {
        foreach (var word in Fold(arguments).Split([';', ',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (FlashWord().IsMatch(word)) return CoreText.F($"Klemme15 never flashes or reprograms a module's software, so it won't run {job} with {word}.");
            if (ImmobiliserWord().IsMatch(word)) return CoreText.F($"Klemme15 never reads or changes keys or the immobiliser, so it won't run {job} with {word}.");
            if (Mileage().IsMatch(word) && !IsRead(job)) return CoreText.F($"Klemme15 only ever reads mileage, so it won't run {job} with {word}.");
        }
        return null;
    }

    /// <summary>
    /// Why Klemme15 won't send this raw request, or null when it may. The service numbers are KWP2000's (ISO 14230-3).
    /// Service functions and coding have their own, narrower rules; this is the last check before the cable.
    /// </summary>
    public static string? RequestRefusal(EcuDefinition ecu, ReadOnlySpan<byte> request)
    {
        if (request.IsEmpty) return CoreText.T("Klemme15 won't send an empty request.");
        var service = request[0];
        var name = CodingProtocol.ShortName(ecu).ToUpperInvariant();
        // Unlocking, a programming session, moving software in or out, and writing raw memory are only for flashing.
        if (service is 0x27 or 0x34 or 0x35 or 0x36 or 0x37 or 0x3D || service == 0x10 && request.Length > 1 && request[1] == 0x85)
            return CoreText.F($"Klemme15 never unlocks, flashes or reprograms a module, so it won't send {service:X2} to {ecu.Name}.");
        if (name is "CAS" or "EWS" or "ELV" && service is not (0x14 or 0x17 or 0x18 or 0x19 or 0x1A or 0x21 or 0x22 or 0x3E))
            return CoreText.F($"Klemme15 only reads the key module and the immobiliser, so it won't send {service:X2} to {ecu.Name}.");
        if (service == 0x3B || service == 0x2E && !(CodingProtocol.IsCodable(ecu) && request.Length > 3 && CodingProtocol.IsCodingBlock((ushort)(request[1] << 8 | request[2]))))
            return CoreText.F($"Klemme15 only writes the coding of comfort and lighting modules, so it won't send {service:X2} to {ecu.Name}.");
        return null;
    }

    /// <summary>
    /// Whether a job may run over and over as a live value: only jobs that read. A job that writes or drives something
    /// gets its checks and its question each time it runs, which a live value would skip.
    /// </summary>
    public static bool CanRepeat(string job) => IsRead(job) || Fold(job).StartsWith("STATUS_", StringComparison.Ordinal);

    /// <summary>Upper case, umlauts written out (also when typed as a letter plus combining dots), no spaces around it.</summary>
    private static string Fold(string text) => text.Normalize(NormalizationForm.FormC).Trim().ToUpperInvariant()
        .Replace("Ä", "AE").Replace("Ö", "OE").Replace("Ü", "UE").Replace("ß", "SS").Replace("ẞ", "SS");

    /// <summary>The file's bare name: EDIABAS also takes a folder in front and ".prg" or ".grp" behind.</summary>
    private static string FileName(string sgbd)
    {
        var s = Fold(sgbd);
        s = s[(s.LastIndexOfAny(['/', '\\', ':']) + 1)..];
        return (s.LastIndexOf('.') is >= 0 and var dot ? s[..dot] : s).Trim();
    }

    /// <summary>Jobs that only read: identification, fault memories, status values, and EDIABAS's own lookups.</summary>
    public static bool IsRead(string job)
    {
        var j = Fold(job);
        if (WriteWord().IsMatch(j)) return false;
        return j.StartsWith("STATUS_", StringComparison.Ordinal) || j.StartsWith("IDENT", StringComparison.Ordinal) || j.StartsWith('_')
               || j is "INFO" or "INITIALISIERUNG" || j.EndsWith("_LESEN", StringComparison.Ordinal) || j.Contains("_LESEN_", StringComparison.Ordinal);
    }

    [GeneratedRegex("FLASH|BOOT|SPEICHER_SCHREIBEN|EEPROM_SCHREIBEN|AUTHENTISIERUNG|AIF_SCHREIBEN")]
    private static partial Regex Flash();

    [GeneratedRegex("ISN|SCHLUESSEL|TRANSPONDER|WEGFAHR|EWS|(^|_)KEY")]
    private static partial Regex Immobiliser();

    [GeneratedRegex("STARTWERT|SECRET")]
    private static partial Regex ImmobiliserWrite();

    [GeneratedRegex("(^|_)(FLASH|BOOT|BOOTLOADER)(_|$)")]
    private static partial Regex FlashWord();

    [GeneratedRegex("(^|_)(ISN|SCHLUESSEL|TRANSPONDER|WEGFAHRSPERRE|EWS[0-9]?|KEY)(_|$)")]
    private static partial Regex ImmobiliserWord();

    [GeneratedRegex("(^|_)KM(_|$)|KM_?STAND|KILOMETER|MEILE|ODOMETER|WEGSTRECKE|LAUFLEISTUNG|GWSZ|TACHO_?STAND")]
    private static partial Regex Mileage();

    [GeneratedRegex("SCHREIBEN|STEUERN|PROGRAMM|LOESCHEN|RESET|SETZEN|WRITE")]
    private static partial Regex WriteWord();
}
