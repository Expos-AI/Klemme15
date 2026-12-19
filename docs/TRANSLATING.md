# Translating Klemme15

Klemme15 is in English and German. This page says where the app's words live, how the app picks a language, what
stays English for now, and how to add a language.

## Where the texts live

Every text the app shows on its own screens is in a string table under `src/Klemme15.App/Strings`, one folder per
language and one JSON file per page:

```
src/Klemme15.App/Strings/
  en/garage.json     {"garage.language": "Language", ...}
  en/faults.json
  ...
  de/garage.json     {"garage.language": "Sprache", ...}
  de/faults.json
  ...
```

Each file is a flat list of keys and texts. A key starts with its file's name (`faults.clearAll` lives in
`faults.json`), so a translator can work through one page at a time. The files are built into the app, so nothing
extra is installed or downloaded.

We chose JSON over .resx because it's one plain file per page that anyone can edit in a text editor or on GitHub,
it diffs cleanly in a pull request, and it needs no Visual Studio designer.

## How the app looks them up

In XAML a text is `{l:T key}`, with `xmlns:l="using:Klemme15.App.Services"` on the view:

```xml
<TextBlock Text="{l:T garage.language}" />
```

In C# it's `Tr.Get("key")`, or `Tr.F("key", a, b)` for a text with `{0}`, `{1}` in it:

```csharp
Status = Tr.F("session.cableOn", settings.Port);   // "Cable on {0}" / "Kabel an {0}"
```

Keys are always written out in full in the source, never put together at run time, because the tests find them by
reading the source. When a sentence changes with a number, there are two keys (`faults.oneSource`,
`faults.sources`) and the code picks one.

English is complete and is the fallback: if a key were missing in German, the English text would show, never the
key. The tests make sure that doesn't happen in a release.

## Choosing the language

Klemme15 follows the computer's language: on a computer set to German it starts in German, on anything it doesn't
have it starts in English. In the Garage, next to Units, "Language" lets you choose English or Deutsch instead, or go
back to "Like the computer". The choice is saved as `Language` in the settings file (see [PRIVACY.md](../PRIVACY.md))
and used from the next start.

Only the words change. Number and date formats already follow the computer's region, and the units (km or miles)
have their own setting next to the language.

## What stays English for now

- The module database: module names and notes, fault code meanings, guides, symptom lists, service-function
  descriptions and other text that comes from `src/Klemme15.Data` and `src/Klemme15.Core`. That's about 1 MB of
  text written and sourced in English, and translating it needs the same care as writing it. Fault texts read from
  your own BMW files are shown as BMW wrote them.
- The safety, legal and privacy notice (`docs/LEGAL.md`). The app frames it in German and says the notice itself is
  in English, the version that counts.
- Reports, exports and recordings Klemme15 writes, so files can be shared and read by anyone.
- The command-line tool and the phone dashboard.
- Messages for developers in the log and in crash reports.

[ROADMAP.md](ROADMAP.md) lists these as later steps.

## Adding a language

1. Copy `src/Klemme15.App/Strings/en` to a folder named after the language's two-letter code, for example `fr`.
2. Translate the texts, keeping the keys and every `{0}`, `{1}` exactly as they are.
3. Add the language to `Tr.Languages` in `src/Klemme15.App/Services/Strings.cs` with its name in that language,
   for example `("fr", "Français")`, and to `Translations` in `tests/Klemme15.Tests/StringTableTests.cs`.
4. Run `dotnet test`. The string table tests fail if a key is missing, left over, or has different placeholders.
5. Start the app, pick the language in the Garage, restart, and go through every page: longer words can crowd a
   button or the sidebar.

Write the way someone who works on these cars would say it in that language, not word for word. Keep the car terms
owners in that country use. The style rules in [RELEASING.md](RELEASING.md#how-klemme15-writes) apply to every
language.

## Adding or changing a text

When you add a text to the app, put the English in `Strings/en/<page>.json` and the German in
`Strings/de/<page>.json` in the same change. If you can't write the German, copy the English into the German file
and say so in the pull request; a German speaker can then fix it, and the tests still pass.
