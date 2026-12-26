# Translating Klemme15

Klemme15 is in English, German, Bulgarian and Russian (the last two in beta: no mechanic who speaks them has read them yet). This page says where the app's words live, how the app picks a language, what
stays English for now, and how a language is added.

More languages may follow. They're made as part of the project, so finished translations
from outside aren't taken ([why](../CONTRIBUTING.md)). If a wording sounds wrong, [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose) with the text and a better one.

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
changes to it are easy to review, and it needs no Visual Studio designer.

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
have it starts in English. In the Garage, next to Units, "Language" lets you choose English, Deutsch, Български or Русский instead, or go
back to "Like the computer". The choice is saved as `Language` in the settings file (see [PRIVACY.md](../PRIVACY.md))
and used straight away: Klemme15 loads its database again and builds a new window in the place of the old one. If a car
is connected, a recording isn't saved or a log is open, it asks first, because those are closed. If you say no, or a job
is using the cable, the new language is used from the next start.

Only the words change. Number and date formats already follow the computer's region, and the units (km or miles)
have their own setting next to the language.

## The module database

The module database is in German, Bulgarian and Russian too: fault code meanings and tips, module names and notes, Check Control
messages, troubleshooting guides and hands-on checks, symptoms, guided test texts, service-function descriptions
and confirmations, retrofit notes, car names and engine descriptions. It's written in English with sources, and each translation sits
next to it:

```
src/Klemme15.Data/db/
  guides.json             the English, with ids, keywords and sources
  de/guides.json          {"English text": "German text", ...}
  translatable.json       which fields of each file are shown to owners
  de/code.json            sentences Klemme15's own code puts together
  de/core.json            sentences in the code outside the app's own screens (CoreText)
```

A translation is keyed by the whole English text. When an English text changes, its old translation no longer
matches and the English shows until someone translates the new one, so a German text never says something the
English stopped saying. Only the fields listed in `translatable.json` are translated; ids, fault codes, job names,
engine codes, sources and the keywords guides match on stay as they are.

The guided tests and the conclusions of the quick test and health history are written in `src/Klemme15.Core`, as
`CoreText.T("Done.")` or `CoreText.F($"Coolant is {temp:0}.")`. The English in the source is the key: a value in the
middle becomes `{0}`, with its format, so the second one is `"Coolant is {0:0}."` in `core.json`. The tests read the
source, list every sentence without German, and list German whose English is gone.

The buying check, the drain finder, the reports, coding results, Ghost Hunter and the connection messages work the same
way. Never compare or save a translated text. When code needs a name as data (a signal's name, a group, a CSV column),
mark the English with `CoreText.Key("Engine speed")` and translate it where it's shown, with `CoreText.T(name)`.
`GermanTextTests` fails when a sentence in these files skips `CoreText`.

In German, a fault's meaning comes from BMW's own German text when your BMW files or the optional fault database
have it, then from Klemme15's researched meaning in German. Klemme15 keeps the English meaning alongside, so guides
and triage find the right advice whichever language you read. Readings from the car show BMW's German names instead
of the English glossary version.

To translate or check the database:

```
python tools/translations/db_texts.py missing de          how many texts each file still needs
python tools/translations/db_texts.py export de out       the untranslated texts, one file per database file
```

Fill in the exported files and merge them into `db/de/`. `dotnet test` then checks that every text has a
translation, that no translation is left over from a text that changed, and that every number and placeholder
(`{0}`, `{idle.stft1_ltft1:+0.0;-0.0}`) is still there. Keep the number formats inside placeholders exactly as they
are; outside them, write decimals the German way (12,45 V).

## The phone dashboard

The page (`web/dashboard/src/main.tsx`) has its words in English inside `t("...")`. The same list is in `src/Klemme15.Dashboard/PageTexts.cs`, its translations are in `db/<language>/core.json`, and the server puts the ones for the language it runs in into the page. A test fails when the page and the list differ.

## The command-line tool

Its messages are in `src/Klemme15.Cli/Program.cs` and go through `CoreText`, so their translations are in `core.json` too.
The help is one text per language, `src/Klemme15.Cli/Help/en.txt`, `de.txt`, `bg.txt` and `ru.txt`. The tests check that
every language's help has the same commands and options. The tool uses `--language`, then `KLEMME15_LANGUAGE`, then the
computer's language; it doesn't use the language chosen in the app's Garage.

## What stays English for now

- The original of the safety, legal and privacy notice, `docs/LEGAL.md`. `docs/de/LEGAL.md`,
  `docs/bg/LEGAL.md` and `docs/ru/LEGAL.md` are its translations, shown in the app in that language, and say that the English version counts.
  Change them together; a test compares their
  sections, bullets and links.
- Names inside files other people or programs read: the column names of a recording (CSV), the labels in the JSON
  report, and the saved Ghost Hunter rules. A file saved in German opens in English and the other way round. HTML and
  text reports and the forum post are in the app's language.
- In the headless mode's JSON: `name`, `unit`, `state`, `priority` and `advice`, so scripts keep working. The page shows `label`, `unitLabel`, `stateLabel` and `priorityLabel` instead.
- In the command-line tool: commands, options, placeholders such as `<file>`, and the word YES you type before faults are cleared.
- Messages for developers in the log and in crash reports.

[ROADMAP.md](ROADMAP.md) lists these as later steps.

## Adding a language

1. Copy `src/Klemme15.App/Strings/en` to a folder named after the language's two-letter code, for example `fr`.
2. Translate the texts, keeping the keys and every `{0}`, `{1}` exactly as they are.
3. Add the language to `Tr.Languages` in `src/Klemme15.App/Services/Strings.cs` with its name in that language,
   for example `("fr", "Français")`, and to `Translations` in `tests/Klemme15.Tests/StringTableTests.cs`.
4. For the module database, put the translations in `src/Klemme15.Data/db/<code>/` the same way (start from
   `db_texts.py export <code> out`) and add the code to `Translations` in `tests/Klemme15.Tests/DbTextTests.cs`.
   The app uses them as soon as the files are there.
   For the command-line tool, add a help text in `src/Klemme15.Cli/Help` and the code to `Cli.Languages`.
5. Run `dotnet test`. The string table tests fail if a key is missing, left over, or has different placeholders.
6. For the website, translate `docs/index.html` and `docs/e46-mac.html` into `docs/<code>/`, add the language to
   `LANGUAGES` and `T` in `scripts/build-code-pages.py` and run it, link the new pages from the other languages, and add
   the code to `SiteLanguages` in `tests/Klemme15.Tests/DocsTests.cs`.
7. Start the app, pick the language in the Garage, and go through every page: longer words can crowd a
   button or the sidebar.

A language can be added before it's complete: put its code in `Unfinished` in `StringTableTests.cs`. Missing texts then
show in English and don't fail the tests, while everything that is translated is still checked. Take it off that list
once every text is there.

The app's typeface, Barlow, has no Cyrillic, so Cyrillic letters come from Sofia Sans in the same weights. Bulgarian and
Russian draw some letters differently (д, л, в). Sofia Sans has both and picks by the culture the app runs in, so `Tr.Use`
sets that culture from the app's language for those two and keeps the computer's own number and date formats. A language in
another script needs a typeface of its own first.

Write the way someone who works on these cars would say it in that language, not word for word. Keep the car terms
owners in that country use. The style rules in [RELEASING.md](RELEASING.md#how-klemme15-writes) apply to every
language.

## Adding or changing a text

When you add or change a text in the module database, add its translations to `db/de/<file>`, `db/bg/<file>` and `db/ru/<file>` in the same change; the tests
fail until every text has one.

When you add a text to the app, put the English in `Strings/en/<page>.json` and the translations in
`Strings/de`, `Strings/bg` and `Strings/ru` in the same change. If you can't write one, copy the English into its file
and note it in the commit; it can be put right later, and the tests still pass.
