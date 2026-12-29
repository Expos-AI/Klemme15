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
using Klemme15.Core.Coding;
using Klemme15.Data;

namespace Klemme15.App.ViewModels;

public sealed class CodingModuleItem(EcuDefinition ecu, EcuIdentity? identity, Action<CodingModuleItem> select) : ViewModelBase
{
    private bool _isSelected;
    public EcuDefinition Ecu { get; } = ecu;
    public EcuIdentity? Identity { get; } = identity;
    public string Name => Ecu.Name;
    public string Detail => Identity is null ? "" : string.Join("  ", new[] { Identity.PartNumber is { } p ? Tr.F("coding.module.part", p) : null, Identity.CodingIndex is { } c ? Tr.F("coding.module.ci", c) : null }.Where(x => x is not null));
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public RelayCommand SelectCommand => new(() => select(this));
}

public sealed class CodingBackupItem : ViewModelBase
{
    public CodingBackupItem(string path, CodingBackup backup, Func<CodingBackupItem, Task> restore, Func<CodingBackupItem, Task> compare,
        Func<bool>? canTalk = null, Action<Exception>? onError = null)
    {
        Path = path;
        Backup = backup;
        // Created once; greyed out when the car can't be talked to (a snapshot, another job), errors shown on the page.
        RestoreCommand = new AsyncCommand(() => restore(this), canTalk, onError);
        CompareCommand = new AsyncCommand(() => compare(this), canTalk, onError);
    }

    public string Path { get; }
    public CodingBackup Backup { get; }
    public string Title => $"{Backup.Taken.LocalDateTime:yyyy-MM-dd HH:mm}" + (Backup.Note is { } n ? $", {n}" : "");
    public string Detail => Tr.F("coding.backup.blocks", Backup.Blocks.Count) + (Backup.PartNumber is { } p ? Tr.F("coding.backup.part", p) : "");
    public AsyncCommand RestoreCommand { get; }
    public AsyncCommand CompareCommand { get; }
}

/// <summary>One comfort option, or a preset (several options switched together in one write).</summary>
public sealed class CodingToggleItem(string title, string description, string? caveat, IReadOnlyList<CodingToggle> toggles,
    ToggleState state, int count, bool canWrite, Action<CodingToggleItem, bool> request, bool isPreset = false) : ViewModelBase
{
    public CodingToggleItem(CodingToggle toggle, ToggleState state, int count, bool canWrite, Action<CodingToggleItem, bool> request)
        : this(CoreText.T(toggle.Title), CoreText.T(toggle.Description), toggle.Caveat is { } c ? CoreText.T(c) : null, [toggle], state, count, canWrite, request) { }

    /// <summary>The options this item switches (one for a single option).</summary>
    public IReadOnlyList<CodingToggle> Toggles { get; } = toggles;
    public bool IsPreset { get; } = isPreset;
    public ToggleState State { get; } = state;
    public string Title { get; } = title;
    public string Description { get; } = description;
    public string Caveat => caveat ?? "";
    public bool HasCaveat => caveat is not null;
    public string StateText => State switch
    {
        ToggleState.On => IsPreset ? Tr.Get("coding.state.allOn") : count == 1 ? Tr.Get("coding.state.onOne") : Tr.F("coding.state.onMany", count),
        ToggleState.Off => IsPreset ? Tr.Get("coding.state.allOff") : Tr.Get("coding.state.off"),
        ToggleState.Mixed => Tr.Get("coding.state.mixed"),
        ToggleState.Unknown => Tr.Get("coding.state.unknown"),
        _ => Tr.Get("coding.state.unavailable"),
    };
    public string IncludesText => IsPreset ? Tr.F("coding.preset.includes", string.Join(", ", Toggles.Select(t => CoreText.T(t.Title).Split(':')[0]))) : "";
    public bool Available => State is not ToggleState.Unavailable;
    public bool CanTurnOn => canWrite && State is ToggleState.Off or ToggleState.Mixed;
    public bool CanTurnOff => canWrite && State is ToggleState.On or ToggleState.Mixed;
    public string OnLabel => IsPreset ? Tr.Get("coding.preset.applyAll") : Tr.Get("coding.turnOn");
    public string OffLabel => IsPreset ? Tr.Get("coding.preset.undoAll") : Tr.Get("coding.turnOff");
    public RelayCommand TurnOnCommand => new(() => request(this, true));
    public RelayCommand TurnOffCommand => new(() => request(this, false));
}

public sealed record CodingSettingItem(string Name, string Value, string Group);

/// <summary>
/// Coding: back up and restore a module's coding (no BMW data needed), read its settings by name from the user's own
/// NCS Expert data, and switch a short list of popular comfort options with every safety check Klemme15 has.
/// </summary>
public sealed partial class CodingViewModel : PageViewModel
{
    private readonly SessionState _session;
    private readonly AppSettings _settings;
    private readonly IDialogService _dialogs;
    private CodingModuleItem? _selected;
    private IReadOnlyList<CodingBlock>? _blocks;
    private NcsLibrary? _library;
    private NcsModule? _module;
    private NcsLayout? _layout;
    private NcsEvidence? _evidence;
    private VerifiedCoding? _shared;
    private string _status = "";
    private string _ncsStatus = "";
    private string _verification = "";
    private string _diff = "";
    private string _filter = "";
    private bool _busy;
    private (CodingToggleItem Item, bool On)? _pending;

    public CodingViewModel(SessionState session, AppSettings settings, IDialogService dialogs)
    {
        _session = session;
        _settings = settings;
        _dialogs = dialogs;
        ReadCommand = new AsyncCommand(ReadAsync, () => CanTalk, e => Status = e.Message);
        BackupCommand = new AsyncCommand(BackupAsync, () => CanTalk, e => Status = e.Message);
        RestoreFileCommand = new AsyncCommand(RestoreFromFileAsync, () => CanTalk, e => Status = e.Message);
        ChooseNcsCommand = new AsyncCommand(ChooseNcsAsync, () => !_busy, e => NcsStatus = e.Message);
        VerifyCommand = new AsyncCommand(VerifyAsync, () => CanTalk && _module is not null, e => Verification = e.Message);
        ConfirmCommand = new AsyncCommand(ApplyPendingAsync, () => _pending is not null && !_busy, e => Status = e.Message);
        ExportCommand = new AsyncCommand(ExportAsync, () => IsVerified && !_busy, e => Status = e.Message);
        CancelCommand = new RelayCommand(() => Pending = null);
        InitQuickCodes();
        InitLibrary();
        InitRetrofits();
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SessionState.LastScan) or nameof(SessionState.Backend)) Refresh();
        };
        UpdateNcsStatus();
    }

    public override string Title => Tr.Get("main.page.coding");
    public override Geometry Icon => Icons.Coding;

    public ObservableCollection<CodingModuleItem> Modules { get; } = [];
    public ObservableCollection<CodingBackupItem> Backups { get; } = [];
    public ObservableCollection<CodingToggleItem> Toggles { get; } = [];

    /// <summary>One-click presets (e.g. every LED bulb warning off), shown above the single options.</summary>
    public ObservableCollection<CodingToggleItem> Presets { get; } = [];
    public bool HasPresets => Presets.Count > 0;

    /// <summary>
    /// When this module has presets but Klemme15 doesn't yet know where their settings live on it, explains what unlocks
    /// them. Byte positions are never guessed: a wrong bit in a footwell module can switch off lights or worse.
    /// </summary>
    public string PresetLockedText
    {
        get
        {
            if (_selected is not { } m || HasPresets) return "";
            var names = CodingPresets.All.Where(p => p.Module.Equals(CodingProtocol.ShortName(m.Ecu), StringComparison.OrdinalIgnoreCase)).Select(p => CoreText.T(p.Title)).ToList();
            if (names.Count == 0) return "";
            return Tr.F("coding.presets.locked", string.Join("; ", names), m.Identity?.PartNumber ?? Tr.Get("coding.unknown"));
        }
    }
    public bool HasPresetLocked => PresetLockedText.Length > 0;
    public ObservableCollection<CodingSettingItem> Settings { get; } = [];

    public AsyncCommand ReadCommand { get; }
    public AsyncCommand BackupCommand { get; }
    public AsyncCommand RestoreFileCommand { get; }
    public AsyncCommand ChooseNcsCommand { get; }
    public AsyncCommand VerifyCommand { get; }
    public AsyncCommand ConfirmCommand { get; }
    public AsyncCommand ExportCommand { get; }
    public RelayCommand CancelCommand { get; }

    public bool HasModule => _selected is not null;
    public bool NoModules => Modules.Count == 0;
    public string ModuleTitle => _selected?.Name ?? "";
    public string FrmText => _selected is { } m && FrmGuard.IsFootwellModule(m.Ecu) ? $"{FrmGuard.Assess(m.Identity).Label}: {FrmGuard.Assess(m.Identity).Advice}" : "";
    public bool HasFrmText => FrmText.Length > 0;
    public bool HasToggles => Toggles.Count > 0;
    public bool HasSettings => Settings.Count > 0;
    public bool HasBackups => Backups.Count > 0;
    public bool Experimental => _settings.ExperimentalService;
    public bool NotExperimental => !Experimental;
    /// <summary>Writing is unlocked only while the loaded module file is the one NCS Expert's trace verified.</summary>
    public bool IsVerified => _evidence is not null && _module is not null && _evidence.Module.FileName == _module.FileName;

    private bool CanTalk => !_busy && _selected is not null && !_session.IsSnapshot && _session.Backend is IRawRequests;

    public string Status { get => _status; private set => Set(ref _status, value); }
    public string NcsStatus { get => _ncsStatus; private set => Set(ref _ncsStatus, value); }
    public string Verification { get => _verification; private set => Set(ref _verification, value); }
    public string Diff { get => _diff; private set { if (Set(ref _diff, value)) Raise(nameof(HasDiff)); } }
    public bool HasDiff => _diff.Length > 0;

    public string Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value)) FillSettings(); }
    }

    public string PendingText => _pending is { } p
        ? Tr.F("coding.pending.text", p.On ? (p.Item.IsPreset ? Tr.Get("coding.pending.apply") : Tr.Get("coding.pending.turnOn")) : (p.Item.IsPreset ? Tr.Get("coding.pending.undo") : Tr.Get("coding.pending.turnOff")), p.Item.Title, ModuleTitle)
        : "";
    public bool HasPending => _pending is not null;
    public bool PendingIsPreset => _pending is { Item.IsPreset: true };
    public bool PendingIsToggle => _pending is { Item.IsPreset: false };

    private (CodingToggleItem Item, bool On)? Pending
    {
        get => _pending;
        set
        {
            _pending = value;
            Raise(nameof(PendingText));
            Raise(nameof(HasPending));
            Raise(nameof(PendingIsPreset));
            Raise(nameof(PendingIsToggle));
            ConfirmCommand.RaiseCanExecuteChanged();
        }
    }

    public override void OnShown()
    {
        Refresh();
        Raise(nameof(Experimental));
        Raise(nameof(NotExperimental));
    }

    private static string BackupFolder =>
        AppFolder.In("coding-backups");

    /// <summary>The comfort modules that answered the last quick test.</summary>
    private void Refresh()
    {
        var scan = _session.LastScan;
        var answered = scan?.Ecus.Where(e => e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults && CodingProtocol.IsCodable(e.Ecu)).ToList() ?? [];
        var keep = _selected?.Ecu.Id;
        Modules.Clear();
        foreach (var e in answered) Modules.Add(new CodingModuleItem(e.Ecu, e.Identity, m => { if (!_busy) Select(m); }));   // not while reading or writing one
        Raise(nameof(NoModules));
        var again = Modules.FirstOrDefault(m => m.Ecu.Id == keep);
        if (again is not null) Select(again);
        else if (_selected is not null) Select(null);
        Status = _session.Snapshot is { } snap
            ? Tr.Get("coding.status.snapshot") + " " + (snap.Coding.Count == 0 ? Tr.Get("coding.status.snapshotNoCoding")
                : Tr.F("coding.status.snapshotCoding", string.Join(", ", snap.Coding.Select(c => Tr.F("coding.status.snapshotModule", c.Module, c.PartNumber, c.CodingIndex, c.Blocks.Count)))))
            : _session.Backend is null ? Tr.Get("coding.status.noCar")
            : _session.Backend is not IRawRequests ? Tr.Get("coding.status.ediabas")
            : scan is null ? Tr.Get("coding.status.noScan") : "";
        Refresh(ReadCommand, BackupCommand, RestoreFileCommand, VerifyCommand, ExportCommand);
        RebuildLibrary();
        RebuildRetrofits();
    }

    private void Refresh(params AsyncCommand[] commands)
    {
        foreach (var c in commands) c.RaiseCanExecuteChanged();
        foreach (var b in Backups) { b.RestoreCommand.RaiseCanExecuteChanged(); b.CompareCommand.RaiseCanExecuteChanged(); }
    }

    private void Select(CodingModuleItem? item)
    {
        foreach (var m in Modules) m.IsSelected = m == item;
        _selected = item;
        _blocks = null;
        _module = null;
        _layout = null;
        _evidence = null;
        _shared = item is not null ? _session.Database.VerifiedCoding.For(item.Ecu, item.Identity) : null;
        Pending = null;
        Toggles.Clear();
        Settings.Clear();
        Diff = "";
        Verification = "";
        LoadBackups();
        foreach (var p in new[] { nameof(HasModule), nameof(ModuleTitle), nameof(FrmText), nameof(HasFrmText), nameof(HasToggles), nameof(HasSettings), nameof(IsVerified), nameof(HasPresets), nameof(PresetLockedText), nameof(HasPresetLocked) })
            Raise(p);
        Refresh(ReadCommand, BackupCommand, RestoreFileCommand, VerifyCommand, ExportCommand);
        ResetLearning();
        UpdateSetup();
        ResumeLearning();
    }

    private void LoadBackups()
    {
        Backups.Clear();
        if (_selected is { } m && Directory.Exists(BackupFolder))
            foreach (var file in Directory.EnumerateFiles(BackupFolder, "*.k15coding.json").OrderByDescending(f => f))
            {
                try
                {
                    var b = CodingBackup.FromJson(File.ReadAllText(file));
                    if (b.ModuleId.Equals(m.Ecu.Id, StringComparison.OrdinalIgnoreCase)) Backups.Add(new CodingBackupItem(file, b, RestoreAsync, CompareAsync, () => CanTalk, e => Status = Problems.Describe(e)));
                }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException or FormatException or InvalidDataException) { }
            }
        Raise(nameof(HasBackups));
    }

    private IRawRequests Raw => _session.Backend as IRawRequests ?? throw new DiagnosticException(Tr.Get("coding.error.noRaw"));

    private async Task<T> Busy<T>(Func<Task<T>> work)
    {
        if (_session.IsWatching) { Status = Tr.Get("coding.busy.ghostHunter"); return default!; }
        if (_session.BusyWith is { } other && other != "coding") { Status = Tr.F("coding.busy.other", _session.BusyName ?? other); return default!; }
        using var bus = _session.ClaimBus("coding");
        _busy = true;
        Refresh(ReadCommand, BackupCommand, RestoreFileCommand, VerifyCommand, ConfirmCommand, ChooseNcsCommand, ExportCommand);
        try { return await work(); }
        finally
        {
            _busy = false;
            Refresh(ReadCommand, BackupCommand, RestoreFileCommand, VerifyCommand, ConfirmCommand, ChooseNcsCommand, ExportCommand);
            RefreshLearn();
            UpdateSetup();
        }
    }

    /// <summary>Reads the module's coding: the blocks the NCS map names, or every block the module has.</summary>
    private async Task<IReadOnlyList<CodingBlock>> ReadBlocksAsync(CodingModuleItem m)
    {
        var progress = new UiProgress<string>(s => Status = s);
        if (_module is { } module && _layout is { } layout)
        {
            var ids = module.Supported.Select(s => layout.Locate(s).Block).Where(CodingProtocol.IsCodingBlock).Distinct().ToList();
            var known = await CodingProtocol.ReadBlocksAsync(Raw, m.Ecu, ids, progress);
            if (known.Count > 0) return known;
        }
        return await CodingProtocol.DiscoverAsync(Raw, m.Ecu, progress);
    }

    private async Task ReadAsync()
    {
        if (_selected is not { } m) return;
        await Busy(async () =>
        {
            Status = Tr.Get("coding.reading");
            _blocks = await CodingProtocol.DiscoverAsync(Raw, m.Ecu, new UiProgress<string>(s => Status = s));
            _session.Log.Note($"Coding read from {m.Ecu.Name}: {_blocks.Count} blocks");
            RememberForSnapshot(m, _blocks);
            if (_blocks.Count == 0) { Status = Tr.F("coding.noBlocks", m.Name); return 0; }
            Status = Tr.F("coding.readDone", _blocks.Count);
            PickModuleFile(null);
            return 0;
        });
    }

    /// <summary>Chooses the NCS module file that fits best, decodes the settings and fills the toggles.</summary>
    private void PickModuleFile(IReadOnlyDictionary<string, string>? trace)
    {
        if (_selected is not { } m || _blocks is null) return;
        _library ??= _settings.NcsFolder is { } f && _session.Vehicle is { } v ? NcsLibrary.Open(f, v.Id) : null;
        if (_library is null)
        {
            NcsStatus = _settings.NcsFolder is null
                ? Tr.Get("coding.ncs.noFolder")
                : Tr.F("coding.ncs.noFamilyData", _settings.NcsFolder);
            FillToggles();
            return;
        }
        var candidates = _library.Candidates(CodingProtocol.ShortName(m.Ecu), m.Identity?.CodingIndex, _blocks, trace);
        if (candidates.Count == 0) { NcsStatus = Tr.F("coding.ncs.noFit", _library.Folder, m.Name); FillToggles(); return; }
        _module = _library.Load(candidates[0].FileName);
        if (_evidence is not null && _evidence.Module.FileName != _module.FileName) _evidence = null; // a different file isn't verified
        _layout = trace is null
            ? NcsLayout.Candidates.MaxBy(l => NcsDecoder.Plausibility(_module, l, _blocks))
            : NcsDecoder.Verify(_module, _blocks, trace).Layout;
        NcsStatus = Tr.F("coding.ncs.moduleFile", _module.FileName, candidates[0].Why, _module.Supported.Count());
        FillSettings();
        FillToggles();
        VerifyCommand.RaiseCanExecuteChanged();
    }

    private void FillSettings()
    {
        Settings.Clear();
        if (_module is not null && _layout is not null && _blocks is not null)
            foreach (var (s, value) in NcsDecoder.Decode(_module, _layout, _blocks))
                if (_filter.Length == 0 || s.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase))
                    Settings.Add(new CodingSettingItem(s.Key, value ?? "?", s.Group));
        Raise(nameof(HasSettings));
    }

    private void FillToggles()
    {
        Toggles.Clear();
        Presets.Clear();
        if (_selected is { } m && _blocks is not null)
        {
            var shortName = CodingProtocol.ShortName(m.Ecu);
            var mine = CodingToggles.All.Where(t => t.Module.Equals(shortName, StringComparison.OrdinalIgnoreCase)).ToList();
            var states = new Dictionary<string, (ToggleState State, int Count)>();
            bool canWrite = false;
            if (_module is not null && _layout is not null)
            {
                canWrite = IsVerified && Experimental;
                foreach (var t in mine) states[t.Id] = (CodingToggles.StateOf(t, _module, _layout, _blocks), t.Match(_module).Count);
            }
            else if (_shared is { } shared)
            {
                // No NCS data, but a community-verified map for this exact module: use it.
                canWrite = Experimental;
                foreach (var t in mine.Where(t => shared.Toggles.ContainsKey(t.Id)))
                {
                    var state = VerifiedWriter.StateOf(shared, t.Id, _blocks) switch
                    {
                        VerifiedState.On => ToggleState.On, VerifiedState.Off => ToggleState.Off,
                        VerifiedState.Mixed => ToggleState.Mixed, VerifiedState.Unavailable => ToggleState.Unavailable, _ => ToggleState.Unknown,
                    };
                    states[t.Id] = (state, shared.Toggles[t.Id].Count);
                }
            }
            foreach (var t in mine.Where(t => states.ContainsKey(t.Id)))
                Toggles.Add(new CodingToggleItem(t, states[t.Id].State, states[t.Id].Count, canWrite, (item, on) => Pending = (item, on)));
            foreach (var preset in CodingPresets.All.Where(p => p.Module.Equals(shortName, StringComparison.OrdinalIgnoreCase)))
            {
                var members = preset.Toggles.Where(t => states.TryGetValue(t.Id, out var st) && st.State != ToggleState.Unavailable).ToList();
                if (members.Count < 2) continue;   // a preset of one is just the option itself
                var combined = CodingPresets.Combine(members.Select(t => states[t.Id].State));
                Presets.Add(new CodingToggleItem(CoreText.T(preset.Title), CoreText.T(preset.Description), preset.Caveat is { } caveat ? CoreText.T(caveat) : null, members, combined,
                    members.Sum(t => states[t.Id].Count), canWrite, (item, on) => Pending = (item, on), isPreset: true));
            }
        }
        Raise(nameof(HasToggles));
        UpdateSetup();
        Raise(nameof(HasPresets));
        Raise(nameof(PresetLockedText));
        Raise(nameof(HasPresetLocked));
        Raise(nameof(HasShared));
        Raise(nameof(SharedText));
        Raise(nameof(IsVerified));
        ExportCommand.RaiseCanExecuteChanged();
    }

    public bool HasShared => _shared is not null && _module is null;
    public string SharedText => _shared is { } s ? Tr.F("coding.sharedMap", s.PartNumber) : "";

    private async Task<CodingBackup> TakeBackupAsync(CodingModuleItem m, string? note)
    {
        var blocks = _blocks ?? await CodingProtocol.DiscoverAsync(Raw, m.Ecu, new UiProgress<string>(s => Status = s));
        if (blocks.Count == 0) throw new DiagnosticException(Tr.F("coding.noBlocks", m.Name));
        var backup = new CodingBackup
        {
            ModuleId = m.Ecu.Id, ModuleName = m.Name, PartNumber = m.Identity?.PartNumber, CodingIndex = m.Identity?.CodingIndex,
            Variant = m.Identity?.Variant, Taken = DateTimeOffset.Now, Note = note, Blocks = blocks,
        };
        var file = await Task.Run(() => backup.Save(BackupFolder));   // on the disk and read back before anything is written
        _session.Log.Note($"Coding backup of {m.Name}: {blocks.Count} blocks saved as {Path.GetFileName(file)}");
        LoadBackups();
        return backup;
    }

    /// <summary>Keeps the latest reading for a snapshot the owner may share (view-only; never written back from a snapshot).</summary>
    private void RememberForSnapshot(CodingModuleItem m, IReadOnlyList<CodingBlock> blocks) =>
        _session.CodingReads[CodingProtocol.ShortName(m.Ecu)] = new SnapshotCoding(CodingProtocol.ShortName(m.Ecu), m.Identity?.PartNumber, m.Identity?.CodingIndex,
            blocks.Select(b => new SnapshotCodingBlock(b.Id, Convert.ToHexString(b.Data))).ToList());

    private async Task BackupAsync()
    {
        if (_selected is not { } m) return;
        await Busy(async () =>
        {
            _blocks = null; // always a fresh read
            var b = await TakeBackupAsync(m, null);
            _blocks = b.Blocks;
            RememberForSnapshot(m, b.Blocks);
            Status = Tr.F("coding.backupSaved", b.Blocks.Count);
            return 0;
        });
    }

    private async Task<bool> GuardAsync(CodingModuleItem m)
    {
        if (_session.IsDemo) return true;
        // The quick test may be an hour old and the cable on another car by now: ask the module itself.
        if (CodingProtocol.Changed(m.Ecu, m.Identity, await _session.Backend!.IdentifyAsync(m.Ecu)) is { } changed)
        {
            Status = Tr.F("coding.notWritten", changed);
            return false;
        }
        var guard = await WriteGuard.CheckAsync(_session.Backend!, m.Ecu, m.Identity, WriteKind.Coding,
            _session.Vehicle?.Modules.FirstOrDefault(x => x.IsEngine), _session.Measurements);
        if (!guard.Allowed) Status = Tr.F("coding.notWritten", guard.Reason);
        return guard.Allowed;
    }

    private async Task RestoreAsync(CodingBackupItem item)
    {
        if (_selected is not { } m) return;
        if (!Experimental) { Status = Tr.Get("coding.restore.needsExperimental"); return; }
        if (CodingProtocol.Mismatch(item.Backup, m.Ecu, m.Identity) is { } why) { Status = why; return; }
        // Restoring rewrites the module's coding: ask first, naming the module and which backup.
        if (!await _dialogs.ConfirmAsync(Tr.Get("coding.restore.confirmTitle"),
                Tr.F("coding.restore.confirmText", m.Name, item.Backup.Taken.LocalDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)),
                Tr.Get("coding.restore.confirmButton")))
            return;
        await Busy(async () =>
        {
            if (!await GuardAsync(m)) return 0;
            _blocks = null;
            var before = await TakeBackupAsync(m, Tr.Get("coding.backup.noteBeforeRestore")); // so a wrong restore can be undone too
            if (!await GuardAsync(m)) return 0;   // again, right before writing: reading the backup takes a while
            var cutOff = false;
            int written;
            using (_session.BeginOperation(new RunningOperation
            {
                Kind = OperationKind.CodingWrite, Title = Tr.F("coding.restore.operation", item.Title), ModuleId = m.Ecu.Id, ModuleName = m.Name,
                Car = $"{_session.Vehicle?.Id} {_session.Model?.Name}".Trim(), Started = DateTimeOffset.Now, BackupTaken = before.Taken,
            }))
            {
                try { written = await CodingProtocol.RestoreAsync(Raw, m.Ecu, item.Backup, m.Identity, new UiProgress<string>(s => Status = s)); }
                // Any failure mid-restore can leave the module partly written: keep the note so the advice survives a restart.
                catch (Exception ex) when (ex is DiagnosticException or TimeoutException) { cutOff = true; throw; }
                finally { if (cutOff) _session.OperationCutOff(); else _session.EndOperation(); }
            }
            _session.Log.Note($"Coding of {m.Name} restored from {item.Title}: {written} blocks written");
            _blocks = null;
            Status = written == 0 ? Tr.Get("coding.restore.nothing")
                : written == 1 ? Tr.Get("coding.restore.doneOne") : Tr.F("coding.restore.doneMany", written);
            return 0;
        });
    }

    private async Task RestoreFromFileAsync()
    {
        var text = await _dialogs.OpenTextAsync(Tr.Get("coding.restore.dialogTitle"), Tr.Get("coding.restore.fileType"), ["*.k15coding.json", "*.json"]);
        if (text is null || _selected is null) return;
        CodingBackup backup;
        try { backup = CodingBackup.FromJson(text); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or FormatException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            Status = Tr.Get("coding.restore.notBackup");
            return;
        }
        await RestoreAsync(new CodingBackupItem("", backup, RestoreAsync, CompareAsync));
    }

    private async Task CompareAsync(CodingBackupItem item)
    {
        if (_selected is not { } m) return;
        await Busy(async () =>
        {
            var now = await CodingProtocol.ReadBlocksAsync(Raw, m.Ecu, item.Backup.Blocks.Select(b => b.Id), new UiProgress<string>(s => Status = s));
            var diffs = CodingProtocol.Compare(item.Backup.Blocks, now);
            var named = new List<string>();
            if (_module is not null && _layout is not null)
            {
                var before = NcsDecoder.Decode(_module, _layout, item.Backup.Blocks).ToDictionary(x => x.Setting.Key, x => x.Value);
                foreach (var (s, v) in NcsDecoder.Decode(_module, _layout, now))
                    if (before.TryGetValue(s.Key, out var old) && old != v) named.Add($"{s.Key}: {old ?? "?"} → {v ?? "?"}");
            }
            Diff = diffs.Count == 0 ? Tr.F("coding.compare.same", item.Title)
                : (diffs.Count == 1 ? Tr.F("coding.compare.diffOne", item.Title) : Tr.F("coding.compare.diffMany", diffs.Count, item.Title)) + "\n"
                  + string.Join("\n", named.Count > 0 ? named : diffs.Select(d => d.ToString()));
            Status = "";
            return 0;
        });
    }

    private async Task ChooseNcsAsync()
    {
        var folder = await _dialogs.PickFolderAsync(Tr.Get("coding.ncs.pickTitle"));
        if (folder is null) return;
        _settings.NcsFolder = folder;
        _settings.Save();
        _library = null;
        UpdateNcsStatus();
        if (_blocks is not null) PickModuleFile(null);
    }

    private void UpdateNcsStatus()
    {
        if (_settings.NcsFolder is null && NcsLocator.Find() is { } found)
        {
            // NCS Expert is installed: use it without asking.
            _settings.NcsFolder = found.Daten;
            try { _settings.Save(); } catch (Exception) { /* not fatal */ }
        }
        if (_settings.NcsFolder is null)
        {
            NcsStatus = Tr.Get("coding.ncs.optional");
            return;
        }
        var family = _session.Vehicle?.Id ?? _settings.VehicleId;
        _library = NcsLibrary.Open(_settings.NcsFolder, family);
        NcsStatus = _library is null ? Tr.F("coding.ncs.notFound", family, _settings.NcsFolder) : Tr.F("coding.ncs.found", _library.Folder, _library.ModuleFiles.Count);
        UpdateSetup();
    }

    /// <summary>
    /// Unlocks writing for this module: NCS Expert's own reading of the module (FSW_PSW.TRC) must match what Klemme15
    /// decodes, setting for setting.
    /// </summary>
    private async Task VerifyAsync()
    {
        var text = await _dialogs.OpenTextAsync(Tr.Get("coding.verify.dialogTitle"), Tr.Get("coding.verify.fileType"), ["*.TRC", "*.trc"]);
        if (text is null) return;
        await VerifyWithTraceAsync(text);
    }

    private async Task VerifyWithTraceAsync(string text)
    {
        if (_selected is null) return;
        var trace = NcsFiles.ParseTrace(text);
        await Busy(async () =>
        {
            _blocks = await CodingProtocol.DiscoverAsync(Raw, _selected!.Ecu, new UiProgress<string>(s => Status = s));
            PickModuleFile(trace);
            if (_module is null) { Verification = Tr.Get("coding.verify.noModule"); return 0; }
            var result = NcsDecoder.Verify(_module, _blocks, trace);
            var evidence = new NcsEvidence(_module, trace, _blocks);
            _evidence = evidence.Layouts.Count > 0 ? evidence : null;
            Verification = _evidence is not null
                ? Tr.F("coding.verify.ok", result.Summary)
                : Tr.F("coding.verify.failed", result.Summary, string.Join("; ", result.Mismatches), _selected!.Name);
            _session.Log.Note($"Coding map check for {_selected!.Name} with {_module.FileName}: {result.Summary}");
            FillSettings();
            FillToggles();
            Status = "";
            return 0;
        });
    }

    private async Task ApplyPendingAsync()
    {
        // Everything the write depends on is captured now, so nothing can swap it while the checks below await.
        if (_pending is not { } p || _selected is not { } m) return;
        var evidence = _evidence is { } e && _module?.FileName == e.Module.FileName ? e : null;
        var shared = evidence is null ? _shared : null;
        if (evidence is null && shared is null) return;
        Pending = null;
        if (!Experimental) { Status = Tr.Get("coding.needsExperimental"); return; }
        await Busy(async () =>
        {
            if (!await GuardAsync(m)) return 0;
            _blocks = null; // the safety backup is always a fresh read
            var backup = await TakeBackupAsync(m, p.On ? Tr.F("coding.backup.noteBeforeOn", p.Item.Title) : Tr.F("coding.backup.noteBeforeOff", p.Item.Title));
            if (!await GuardAsync(m)) return 0;   // again, right before writing: reading the backup takes a while
            CodingResult result;
            // Journaled while it writes: if the cable or computer stops mid-write, Klemme15 says to restore this backup.
            var cutOff = false;
            using var job = _session.BeginOperation(new RunningOperation
            {
                Kind = OperationKind.CodingWrite, Title = p.Item.Title, ModuleId = m.Ecu.Id, ModuleName = m.Name,
                Car = $"{_session.Vehicle?.Id} {_session.Model?.Name}".Trim(), Started = DateTimeOffset.Now, BackupTaken = backup.Taken,
            });
            try
            {
            if (evidence is not null)
            {
                var changes = p.Item.Toggles.SelectMany(t => CodingToggles.ChangesFor(t, evidence.Module, p.On)).DistinctBy(c => c.Setting.Key).ToList();
                _session.Log.Note($"Coding {m.Name}: {p.Item.Title} {(p.On ? "on" : "off")} ({string.Join(", ", changes.Select(c => $"{c.Setting.Key}={c.Value}"))})");
                result = await CodingWriter.ApplyAsync(Raw, m.Ecu, evidence, changes, backup, new UiProgress<string>(s => Status = s));
            }
            else
            {
                _session.Log.Note($"Coding {m.Name} (community-verified map): {p.Item.Title} {(p.On ? "on" : "off")}");
                result = await VerifiedWriter.ApplyAsync(Raw, m.Ecu, m.Identity, shared!,
                    p.Item.Toggles.Select(t => t.Id).Where(shared!.Toggles.ContainsKey).ToList(), p.On, backup, new UiProgress<string>(s => Status = s));
            }
            // The writers catch a lost connection themselves and try to put the original back. If something was written
            // and the original couldn't be restored, the module may be half-coded: treat it as cut off.
            if (!result.Success && result.Written.Count > 0 && !result.Restored) cutOff = true;
            }
            catch (Exception ex) when (ex is DiagnosticException or TimeoutException && Klemme15.Data.ServiceOutcome.IsCutOff(ex))
            {
                cutOff = true;
                throw;
            }
            finally
            {
                // Cut off: keep the note and say what to do. Any other ending (done, refused, stopped): clear it.
                if (cutOff) _session.OperationCutOff(); else _session.EndOperation();
            }
            _session.Log.Note($"  -> {result.Message}");
            Status = result.Message;
            // The write's result matters more than the read-back after it: if reading again fails, keep the result visible.
            try { _blocks = await ReadBlocksAsync(m); }
            catch (Exception ex) when (ex is DiagnosticException or TimeoutException)
            {
                _blocks = null;
                Status = Tr.F("coding.readBackFailed", result.Message, Problems.Describe(ex));
                FillSettings();
                FillToggles();
                return 0;
            }
            Status = result.Message; // the read-back's progress texts replaced it
            FillSettings();
            FillToggles();
            return 0;
        });
    }

    private async Task ExportAsync()
    {
        if (_selected is not { } m || _evidence is not { } evidence || _module?.FileName != evidence.Module.FileName) return;
        var entry = VerifiedCodingExport.FromEvidence(m.Ecu, m.Identity, _session.Vehicle?.Id ?? "", evidence);
        if (entry is null) { Status = Tr.Get("coding.export.nothing"); return; }
        var saved = await _dialogs.SaveTextAsync(Tr.Get("coding.export.dialogTitle"),
            $"{m.Ecu.Id}-{entry.PartNumber}.coding-verified.json", "json", VerifiedCodingExport.ToJson(entry));
        Status = saved ? Tr.Get("coding.export.saved") : "";
    }
}
