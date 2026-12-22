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
using Avalonia.Media;
using Klemme15.App.Services;
using Klemme15.Core;

namespace Klemme15.App.ViewModels;

/// <summary>Every byte on the wire, live. Invaluable for bug reports and for decoding new modules.</summary>
public sealed class LogViewModel : PageViewModel
{
    private const int MaxLines = 3000;
    private readonly SessionState _session;
    private readonly IDialogService _dialogs;
    private readonly List<string> _pending = [];
    private bool _flushQueued;
    private bool _paused;

    public LogViewModel(SessionState session, IDialogService dialogs)
    {
        _session = session;
        _dialogs = dialogs;
        session.Log.EntryAdded += OnEntry;
        SaveCommand = new AsyncCommand(SaveAsync);
        ClearCommand = new RelayCommand(Lines.Clear);
    }

    public override string Title => Tr.Get("main.page.log");
    public override Geometry Icon => Icons.Log;

    public ObservableCollection<string> Lines { get; } = [];
    public bool Paused { get => _paused; set => Set(ref _paused, value); }
    public AsyncCommand SaveCommand { get; }
    public RelayCommand ClearCommand { get; }

    private void OnEntry(TrafficEntry entry)
    {
        // Entries arrive on the bus thread, possibly hundreds per second: batch them onto the UI thread.
        lock (_pending)
        {
            _pending.Add(entry.ToString());
            if (_flushQueued) return;
            _flushQueued = true;
        }
        OnUi(Flush);
    }

    private void Flush()
    {
        string[] batch;
        lock (_pending)
        {
            batch = _pending.ToArray();
            _pending.Clear();
            _flushQueued = false;
        }
        if (_paused) return;
        foreach (var line in batch) Lines.Add(line);
        while (Lines.Count > MaxLines) Lines.RemoveAt(0);
    }

    private Task SaveAsync() =>
        _dialogs.SaveTextAsync(Tr.Get("log.saveTitle"), $"klemme15-traffic-{DateTime.Now:yyyyMMdd-HHmm}.txt", "txt",
            SnapshotFile.Scrub(_session.Log.Export(), _session.LastScan?.Vin));   // people attach it to public bug reports
}
