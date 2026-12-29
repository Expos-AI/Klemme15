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

using Avalonia.Media;
using Klemme15.App.Services;

namespace Klemme15.App.ViewModels;

/// <summary>The About dialog: what Klemme15 is, its version, and links out. Read-only.</summary>
public sealed class AboutViewModel : ViewModelBase
{
    private readonly IDialogService _dialogs;

    public AboutViewModel(string version, IDialogService dialogs)
    {
        _dialogs = dialogs;
        Version = version;
        ProjectCommand = new RelayCommand(() => _ = _dialogs.OpenUrlAsync(Links.Project));
        TutorialsCommand = new RelayCommand(() => _ = _dialogs.OpenUrlAsync(Links.Tutorials));
        SupportCommand = new RelayCommand(() => _ = _dialogs.OpenUrlAsync(Links.Support));
        PrivacyCommand = new RelayCommand(() => _ = _dialogs.OpenUrlAsync(Links.Privacy));
        CoffeeCommand = new RelayCommand(() => _ = _dialogs.OpenUrlAsync(Links.Coffee));
    }

    public string Version { get; }
    public Geometry Logo => Icons.Scan; // placeholder; the real logo mark is drawn by the control

    public string Tagline => Tr.Get("about.tagline");
    public string Blurb => Tr.Get("about.blurb");
    public string Confirmed => Tr.Get("about.confirmed");
    public string Independent => Tr.Get("about.independent");
    public string Author => Tr.Get("about.author");
    public string Copyright => "Copyright (C) 2026 Kindric Castro";
    public string License => Tr.Get("about.license");

    public bool HasCoffee => !string.IsNullOrWhiteSpace(Links.Coffee);

    public RelayCommand ProjectCommand { get; }
    public RelayCommand TutorialsCommand { get; }
    public RelayCommand SupportCommand { get; }
    public RelayCommand PrivacyCommand { get; }
    public RelayCommand CoffeeCommand { get; }
}
