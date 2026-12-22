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

using System.Collections.ObjectModel;
using Klemme15.App.Services;
using Klemme15.Core;
using Klemme15.Core.Coding;
using Klemme15.Data;

namespace Klemme15.App.ViewModels;

/// <summary>One coding map in the library: which exact module it's for, its options, where it came from.</summary>
public sealed class CodingMapItem(CodingMapEntry entry, bool fitsYourCar)
{
    private VerifiedCoding Map => entry.Map;
    public string Title => $"{Map.Module}, {Map.Chassis}";
    public string Detail => Tr.F("coding.map.detail", Map.PartNumber, Map.CodingIndex);
    public string Options => string.Join(", ", Map.Toggles.Keys.Select(id =>
        CodingToggles.All.FirstOrDefault(t => t.Id == id) is { } t ? CoreText.T(t.Title).Split(':')[0] : id).Order());
    public string Origin => entry.Origin switch
    {
        CodingMapOrigin.Shipped => Tr.Get("coding.map.shipped"),
        CodingMapOrigin.Downloaded => Tr.Get("coding.map.downloaded"),
        _ => Tr.Get("coding.map.yours"),
    };
    public bool FitsYourCar { get; } = fitsYourCar;
}

public sealed partial class CodingViewModel
{
    public ObservableCollection<CodingMapItem> Maps { get; } = [];
    public bool HasMaps => Maps.Count > 0;
    public bool NoMaps => Maps.Count == 0;

    private string _libraryStatus = "";
    public string LibraryStatus { get => _libraryStatus; private set { if (Set(ref _libraryStatus, value)) Raise(nameof(HasLibraryStatus)); } }
    public bool HasLibraryStatus => _libraryStatus.Length > 0;

    public string LibraryHeadline
    {
        get
        {
            var fits = Maps.Count(m => m.FitsYourCar);
            return Maps.Count == 0 ? Tr.Get("coding.library.none")
                : (Maps.Count == 1 ? Tr.Get("coding.library.countOne") : Tr.F("coding.library.countMany", Maps.Count))
                  + (_session.LastScan is null ? "" : fits == 0 ? Tr.Get("coding.library.fitsNone") : fits == 1 ? Tr.Get("coding.library.fitsOne") : Tr.F("coding.library.fitsMany", fits));
        }
    }

    public AsyncCommand DownloadMapsCommand { get; private set; } = null!;
    public AsyncCommand ImportMapCommand { get; private set; } = null!;

    private void InitLibrary()
    {
        DownloadMapsCommand = new AsyncCommand(DownloadMapsAsync, () => !_busy, e => LibraryStatus = Tr.F("coding.library.downloadFailed", e.Message));
        ImportMapCommand = new AsyncCommand(ImportMapAsync, () => !_busy, e => LibraryStatus = Tr.F("coding.library.importFailed", e.Message));
        RebuildLibrary();
    }

    private void RebuildLibrary()
    {
        Maps.Clear();
        var ecus = _session.LastScan?.Ecus ?? [];
        foreach (var entry in _session.Database.CodingMaps
                     .OrderByDescending(e => ecus.Any(x => e.Map.Matches(x.Ecu, x.Identity)))
                     .ThenBy(e => e.Map.Module).ThenBy(e => e.Map.PartNumber))
            Maps.Add(new CodingMapItem(entry, ecus.Any(x => entry.Map.Matches(x.Ecu, x.Identity))));
        Raise(nameof(HasMaps));
        Raise(nameof(NoMaps));
        Raise(nameof(LibraryHeadline));
    }

    private async Task DownloadMapsAsync()
    {
        LibraryStatus = Tr.Get("coding.library.checking");
        var update = await _session.Database.FetchCommunityMapsAsync();
        if (!update.HasChanges)
        {
            LibraryStatus = update.Describe();
            return;
        }
        if (!await _dialogs.ConfirmAsync(Tr.Get("coding.library.confirmTitle"), update.Describe(), Tr.Get("coding.library.confirmUse")))
        {
            LibraryStatus = Tr.Get("coding.library.kept");
            return;
        }
        _session.Database.ApplyCommunityMaps(update);
        RebuildLibrary();
        if (_selected is { } m) Select(m);
        var count = update.Maps.Count;
        LibraryStatus = count == 0
            ? Tr.Get("coding.library.communityEmpty")
            : count == 1 ? Tr.F("coding.library.usingOne", update.Release) : Tr.F("coding.library.usingMany", count, update.Release);
    }

    private async Task ImportMapAsync()
    {
        var json = await _dialogs.OpenTextAsync(Tr.Get("coding.library.importTitle"), Tr.Get("coding.library.importType"), ["*.json", "*.txt"]);
        if (json is null) return;
        var count = _session.Database.ImportCodingMaps(json);
        RebuildLibrary();
        if (_selected is { } m) Select(m);
        LibraryStatus = count == 0
            ? Tr.Get("coding.library.importNone")
            : count == 1 ? Tr.Get("coding.library.importedOne") : Tr.F("coding.library.importedMany", count);
    }
}
