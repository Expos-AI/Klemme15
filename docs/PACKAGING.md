# Packaging (maintainer notes)

Klemme15 is distributed three ways. The portable `.zip` per platform is the source of truth; the two Windows package managers point at it.

## How it stays current

`scripts/update-packaging.sh <tag> <win-x64.zip>` regenerates, from the released zip:

- `bucket/klemme15.json`: the Scoop manifest (this repo doubles as a Scoop bucket).
- `packaging/winget/Expos-AI.Klemme15.*.yaml`: the winget manifests.
- `docs/latest.json`: the newest version, which the website's download buttons read to link straight to each file (no GitHub API call, so visitors who aren't logged in aren't rate-limited).

The release workflow runs it automatically after every release (the `packaging` job): it downloads the new `win-x64` zip, fills in the version and SHA-256, and commits the refreshed manifests to `main`. No manual editing.

## Scoop

Works immediately once the manifest is on `main`:

```powershell
scoop bucket add klemme15 https://github.com/Expos-AI/Klemme15
scoop install klemme15
```

`scoop update klemme15` picks up new releases via the manifest's `checkver`/`autoupdate`.

## winget

**Status: not submitted yet**, so `winget install Expos-AI.Klemme15` doesn't work and the README and website don't offer it. The generated manifests are correct, but the **first** submission to the community `microsoft/winget-pkgs` repo is a one-time manual step (it needs your own GitHub account to open the PR):

```powershell
winget install wingetcreate
wingetcreate submit packaging/winget
```

After that, set a `WINGET_TOKEN` repository secret (a classic PAT with `public_repo`, on a fork of `winget-pkgs`) and the `packaging` job will open the update PR automatically on every release.

## Removing the SmartScreen prompt on direct downloads

On a Mac the zip holds `Klemme15.app`, built by `scripts/mac-bundle.sh` on the release runner: the executable goes into `Contents/MacOS`, `EdiabasLib.config` into `Contents/Resources` (next to the executable its signature would be lost in the zip), the brand icon becomes `Klemme15.icns`, and the bundle is signed ad hoc (Apple Silicon won't run unsigned code). It isn't notarised, so the first launch needs **Open Anyway** in System Settings → Privacy & Security, which the README explains. Notarisation needs a paid Apple developer account.

Direct `.zip` downloads are unsigned, so Windows SmartScreen warns on first run. **Scoop avoids it entirely** (winget will too, once submitted), and they cost nothing. SmartScreen reputation for the direct download also builds on its own, for free, as more people run it.

If you ever want the direct download signed too, the free route for open-source projects is **[SignPath Foundation](https://signpath.org/)**, which grants free code-signing certificates to OSS. (Paid options like Azure Trusted Signing exist but aren't necessary.) Add the signing step to the `publish` job only if you set one of these up: it's optional.
