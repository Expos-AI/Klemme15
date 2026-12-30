# Contributing

Klemme15 is open source: anyone can read the code, use it, and change their own copy under the [license](LICENSE). For now all changes to the project come from me, so it doesn't take pull requests with code or translations. What helps is what you know: how it went on your car, what broke, and what you'd like it to do. Everyone who takes part follows the [code of conduct](CODE_OF_CONDUCT.md).

## Suggest something

1. [Open an idea](https://github.com/Expos-AI/Klemme15/issues/new?template=idea.yml), or talk it over in [Discussions](https://github.com/Expos-AI/Klemme15/discussions) first. Say what you were trying to do and what would have helped.
2. Describe it in words. Please don't paste code or a finished translation: it would still be your work, so I'd have to leave it out.
3. If it fits, I build it from scratch and thank you by your GitHub name in the release notes and in [THANKS.md](THANKS.md). Tell me if you'd rather not be named, or want another name used.

I work on Klemme15 in my own time, so I can't promise that an idea gets built, or when. Some things are left out on purpose ([the list](docs/ROADMAP.md#not-planned-on-purpose)).

## Test it on your car

Field validation on owners' cars is the most valuable contribution right now. The [tester guide](docs/BETA.md) says what to try (E36 owners: the [E36 tester guide](docs/E36-BETA.md) and its [report form](https://github.com/Expos-AI/Klemme15/issues/new?template=e36-beta.yml)). When you're done:

1. On the Faults page, press **Share snapshot**, tick **the traffic log**, and save the `.k15` file. It holds your car's modules, faults and the traffic between Klemme15 and the car, with the VIN removed.
2. Put it in a `.zip` and attach it to a [test report](https://github.com/Expos-AI/Klemme15/issues/new?template=beta-report.yml), with your car, your cable and what looked wrong.

## Share what you know

- Coding maps: after verifying or learning an option on the Coding page, press **Share this map**. It opens a pre-filled issue, so owners of the identical module can use it too.
- Checks and connector notes: how you tested a part or where you found a connector: [share a check](https://github.com/Expos-AI/Klemme15/issues/new?template=pin-note.yml).
- A healthy baseline: car running well? On the Analyse page, **Share as a healthy baseline** prepares a log of a warm drive and opens the form; a workflow checks it and builds your engine's baseline ([how](docs/BASELINES.md#share-yours)).
- Service captures: have BMW files and EDIABAS mode? After a service function works on your car, **Save what it sent** on the Service page and share the file in a Service capture issue. One capture per module version can let that function work without BMW files for everyone with the same module ([how](docs/CAPTURES.md)).
- Engine recordings: press **Record for a new map** on the Readings page before a cold start and share the file ([how](docs/READING-MAPS.md)). You don't have to work anything out yourself.
- Reading maps: worked out on your own car where a module keeps a value? A small JSON map lets Klemme15 show it without BMW files ([how](docs/READING-MAPS.md)). Read requests only, and never copied from BMW software or files.
- Dash messages: if Klemme15 shows a dash message as unknown, tell us the text your dash showed.
- Fault meanings: see [docs/CONTRIBUTING-DATA.md](docs/CONTRIBUTING-DATA.md). Never paste text from BMW software or documents.

## Languages

The app is in English, German, Bulgarian and Russian. Bulgarian and Russian are in beta: no mechanic who speaks them has read them yet. If a text sounds wrong, open an issue with the text, the page it's on and what a mechanic would say instead. More languages may follow. They're made as part of the project, so please don't send a finished translation. If you speak one of them and know cars, you can help by reading it through once it's in the app.

## Build it yourself

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/Expos-AI/Klemme15.git
cd Klemme15
dotnet test tests/Klemme15.Tests              # protocol and simulator tests
dotnet run --project src/Klemme15.App          # the app
dotnet run --project src/Klemme15.Cli -- scan --demo
```

For EDIABAS mode on Windows, run `scripts\get-ediabaslib.ps1` once (it downloads EdiabasLib into `external/ediabaslib`); the next build includes EDIABAS mode. On macOS and Linux, build `Klemme15.CrossPlatform.slnf` rather than `Klemme15.sln`, which includes the Windows-only EDIABAS project.

You're free to keep and share a changed copy under the GPL-3.0. It needs its own name and logo, so nobody mistakes it for this project ([the name and the logo](docs/NAME-AND-LOGO.md)). [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) explains how the code is laid out.

### Where things are

| Folder | What's in it |
|---|---|
| `src/` | The app, the command-line tool, protocols, data and the phone dashboard server ([architecture](docs/ARCHITECTURE.md)) |
| `src/Klemme15.App/Strings/` | The app's texts, one folder per language ([translating](docs/TRANSLATING.md)) |
| `tests/` | Unit and simulator tests |
| `docs/` | Guides, and the website (`index.html`, served by GitHub Pages). `scripts/build-code-pages.py` writes its fault code pages from the data |
| `data/baselines/` | Healthy-engine logs shared by owners |
| `web/dashboard/` | Phone dashboard source; its build is committed to `src/Klemme15.Dashboard/wwwroot/` |
| `tools/` | Developer tools: screenshots, the [video tutorials](tools/Klemme15.Tutorials/README.md), logo, the N52 baseline model, research data |
| `scripts/` | EdiabasLib download, license headers, packaging, baseline intake |
| `bucket/`, `packaging/winget/` | Scoop and winget recipes, updated by CI on each release (winget isn't submitted yet: see docs/PACKAGING.md) |
| `build/` | MSBuild settings for the optional EDIABAS mode |
| `external/` | Not committed: EdiabasLib, downloaded by `scripts/get-ediabaslib.*` |

## Licensing

What you share for the project, such as a coding map, a healthy baseline, a service capture or a check, goes out with Klemme15 under GPL-3.0-or-later, and you keep the copyright in what you wrote. Only share what's yours: nothing copied from BMW software, BMW documents or a paid manual. The project is Copyright (C) 2026 Kindric Castro (see [COPYRIGHT](COPYRIGHT)).
