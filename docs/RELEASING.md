# Releasing

Every release, before tagging:

1. Version: bump `<Version>` in `Directory.Build.props`.
2. Release notes: replace the `**New in x.y.z:**` section in `.github/release-notes.md` with this version's changes, written for owners (what they can do now, not how it was built). The release page shows only this file, under download links the workflow adds, so it holds one version. A plain version is published as GitHub's "Latest" release; a label such as `-beta` makes it a pre-release. Add the same text under `## x.y.z` at the top of `CHANGELOG.md`, which keeps every version. When a change came from someone's report or idea, thank them by GitHub name there and in `THANKS.md`, unless they asked not to be named.
3. README: new features in the right "What it does" group; update the Status line when something is validated on a vehicle.
4. Roadmap: move finished items from Next to Done.
5. Privacy: anything new that's saved to disk or goes online must be in `PRIVACY.md`.
6. Engine values: with the engine readings downloaded on this computer, run `KLEMME15_REAL_TABLES=required dotnet test tests/Klemme15.Tests --filter FullyQualifiedName~RealTableTests`. It looks up every value the guided tests use in every engine computer's table and fails on a name that belongs to another part, a contradiction or a scale that can't be right. The tables aren't ours to publish, so GitHub can't run this one. Don't release while it fails.
7. Real cars: when an owner has run a guided test and it matched the car, add it to `GuidedTests.Confirmed`. If they agreed to share the recording, `python3 scripts/add-recording.py <file> <name>` turns it into a permanent test with nothing personal in it; list it in `tests/Klemme15.Tests/Fixtures/real/cars.json`.
   Whatever a report proves also goes in `docs/confirmed/cars.json`, only what it really shows, then run `python scripts/build-confirmed-page.py`.
8. CI: the docs tests fail if the release notes don't match the version, if a number in the README or roadmap no longer matches the data, or if a link between the docs is broken. Check the layout report on the screenshots branch too.
9. Website (`docs/index.html` in English, and `docs/de/`, `docs/bg/` and `docs/ru/index.html` in German, Bulgarian and Russian, served by GitHub Pages; change all four together, and `e46-mac.html` the same way; DocsTests compares their parts and links): update "New lately" under the wiring diagram (its `data-news` and first item name this version; DocsTests checks it), and keep the "Will it work on my car?" table, the E46 section, the ISTA comparison and the page description current. The homepage is kept short on purpose: a feature section has a lede, three to five lines and one clip, and the detail goes in the docs page it links to. Check every language at phone and desktop width (no sideways scrolling). The fault code pages (`docs/fault-codes`, `docs/de/fault-codes`) and `docs/sitemap.xml` are written by `python3 scripts/build-code-pages.py`: run it after changing a fault meaning or its translation, or the docs tests fail. The help pages (`docs/help`, in English) are written by `python3 scripts/build-help-pages.py`: run it after changing one of their fault meanings, or when something they say about a feature or a confirmed car changes, and run `build-code-pages.py` after it if you added a page.
10. Everything else a visitor reads: `SECURITY.md`, `CONTRIBUTING.md`, the docs a new feature touches (`docs/*.md`), the About window, and the winget description (`scripts/update-packaging.sh`).
11. GitHub "About" (repository settings, the gear next to About): keep the description and topics below in sync when the feature set changes.

Release from Actions: run the **build** workflow with the version (e.g. `v0.19.0`). It tests, publishes the downloads, creates the GitHub release with these notes and updates the Scoop and winget recipes.

## How a release runs

Work on a branch, then run the build workflow on it before merging: `gh workflow run build.yml --ref <branch>`. A push to a branch doesn't build on its own.

When it's green, merge to `main` with a fast-forward and push. Pushes that only touch `*.md`, `docs/` or `LICENSE` don't build at all, so a docs fix needs no release.

Wait for the build of that push on `main` to pass, then release: `gh workflow run build.yml --ref main -f version=v0.99.x`. A release has nine files: the Windows, macOS (Apple silicon and Intel) and Linux (Intel/AMD and ARM) zips (each with the command-line tool inside), `SHA256SUMS.txt`, the community maps `coding-verified.json`, the parts list (`.spdx.json`) and the signed build record (`.intoto.jsonl`). Check them on the release page when it finishes.

Things that will catch you out:

- The macOS test and publish jobs sometimes get cancelled waiting for a runner. That isn't a failure of the code: rerun only the failed jobs (`gh run rerun <id> --failed`).
- A release doesn't repeat the macOS test when the same commit already passed it in the build of its push to `main` (the "What to test" job decides, and says so in the run). If it didn't pass, was cancelled or can't be looked up, the test runs as usual and the release waits for it.
- Before anything is published, each platform's zip is unpacked and started (`scripts/check-download.sh`): a quick test on the demo car, and on Windows and macOS the app itself. The Intel Mac build is the exception, because GitHub's Macs are Apple silicon.
- After a release, the packaging job pushes a commit to `main` (Scoop, winget and the website's download links). Pull before your next push.
- The tests and screenshots never open the real window. The "The window opens on Linux" step does, on a virtual screen, and "The window opens on Windows and macOS" does on those runners: each fails if the app closes by itself within 30 seconds.
- Avalonia 11 needs `Tmds.DBus.Protocol` 0.21. Dependabot is told not to move it, and moving it by hand crashes the app on Linux at startup (issue #39).
- The video tutorials (`docs/learn`, `docs/TUTORIALS.md`, `docs/media/learn`) show the real app. When a page or a button changes, redo the lessons that show it ([how](../tools/Klemme15.Tutorials/README.md)).
- The promo reel workflow replaces the whole `reel` branch with whatever scenes it recorded. Record every scene from `main` when you need the full set.

## Signing the Mac app

The release workflow signs and notarises the Mac app as soon as the Apple developer account's details are in the repository's secrets; until then it's signed ad hoc and the first launch needs "Open Anyway". To switch it on:

1. Join the Apple Developer Program, then in Xcode or on developer.apple.com create a "Developer ID Application" certificate.
2. Export it from Keychain Access as a .p12 file with a password, and turn it into text: `base64 -i cert.p12 | pbcopy`.
3. Create an app-specific password for your Apple ID at account.apple.com (Sign-In and Security).
4. In the repository's Settings, Secrets and variables, Actions, add `MAC_CERT_P12` (the text from step 2), `MAC_CERT_PASSWORD`, `APPLE_ID` (your Apple ID email), `APPLE_APP_PASSWORD` (step 3) and `APPLE_TEAM_ID` (on developer.apple.com under Membership).
5. Release as usual. The Mac job imports the certificate, signs with the hardened runtime, sends the app to Apple and staples the result. Then remove the "Open Anyway" steps from the README and the website.

Windows signing through the SignPath Foundation is set up with SignPath once the project is accepted; their onboarding gives the exact workflow step.

## How Klemme15 writes

Everything Klemme15 says, in the app, the docs, the website and the release notes, should read like a person who knows these cars wrote it:

- Plain sentences. No bold lead-in on every bullet ("**Thing.** Explanation"); use a list only when the items really are a list, and a sentence otherwise.
- No middle dots joining phrases ("A · B · C"); use commas or a full stop.
- No all-caps labels over headings, no labels that just repeat the heading, and no "X: Y" sentence pattern when a normal sentence works.
- Say what happens, with the real numbers, and stop. No selling, no "seamless", "powerful", "revolutionary" or "unlock".
- In the app and on the website: square-ish corners (3 px), no pills, no glows, no gradients, no stacked coloured boxes. Notes get a thin rule in their colour on the left. The app is dark blue with a light blue accent; on the website, green is terminal 15 and red is terminal 30, the colours BMW draws those wires in.

## GitHub About

Description:

> Free, open-source BMW diagnostic software for the E46, E90, E60, E70, X1, Z4 and more. Reads every module's fault codes with a K+DCAN cable and explains 1,010 of them in plain English, German, Bulgarian or Russian. Guided tests, live data, service functions, coding backups. Offline, on Windows, Mac and Linux.

Website: `https://expos-ai.github.io/Klemme15/`

Topics: `automotive` `bmw` `bmw-diagnostics` `car-diagnostics` `deutsch` `diagnostics` `dotnet` `e39` `e46` `e60` `e90` `ediabas` `inpa` `ista` `kdcan` `macos` `obd2` `open-source` `right-to-repair` `tool32`
