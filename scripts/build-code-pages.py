#!/usr/bin/env python3
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
"""Writes the website's fault code pages (docs/fault-codes and the same folder under de, bg and ru) and docs/sitemap.xml.

The pages hold the same meanings as the app, from src/Klemme15.Data/db/bmw-codes.json and its translations. Run it after
changing any of those files; DocsTests fails when the pages and the data differ.

    python scripts/build-code-pages.py
"""
import html
import json
import pathlib

ROOT = pathlib.Path(__file__).resolve().parent.parent
DB = ROOT / "src" / "Klemme15.Data" / "db"
DOCS = ROOT / "docs"
SITE = "https://expos-ai.github.io/Klemme15/"
REPO = "https://github.com/Expos-AI/Klemme15"


def load(*path):
    return json.loads(DB.joinpath(*path).read_text(encoding="utf-8"))


CODES = load("bmw-codes.json")["modules"]
NAMES = {m["id"]: m["name"] for m in load("modules.json")["modules"]}
LANGUAGES = {"en": "English", "de": "Deutsch", "bg": "Български", "ru": "Русский"}
SAY = {lang: load(lang, "bmw-codes.json") for lang in LANGUAGES if lang != "en"}
SAY_NAME = {lang: load(lang, "modules.json") for lang in LANGUAGES if lang != "en"}

# Archivo has no Cyrillic letters. Sofia Sans, the app's own font for these languages, has both Russian and Bulgarian shapes.
FONTS = {lang: ("Sofia Sans", "Sofia+Sans:wght@400..800") if lang in ("bg", "ru") else ("Archivo", "Archivo:wdth,wght@75..125,400..800") for lang in LANGUAGES}

# The older modules reuse every number, so each version gets its own section, under the name owners know it by.
VERSIONS = {
    "ms420ds0": ("MS42 (M52TU)", "E46, E39, E36"),
    "ms430ds0": ("MS43 (M54)", "E46, E39, E53, E85"),
    "mss54ds0": ("MSS54 (S54)", "E46 M3"),
    "gs8602": ("GS 8.60.2 (ZF 5HP24)", "E39, E38, E53"),
    "mrs3": ("MRS3", "E46, E39, E53"),
    "ews3": ("EWS 3.3", "E46, E83, E85"),
}

T = {
    "en": {
        "title": {"new": "BMW E90, E60 and E70 fault codes in plain words", "old": "BMW E46 and E39 fault codes in plain words"},
        "desc": {
            "new": "{n} BMW fault codes for the E90 family, E60 and E70 explained in plain words, with what to check first: engine, DSC, FRM, airbag, gearbox and more.",
            "old": "{n} BMW fault codes for the E46, E39 and E53 explained in plain words: MS42, MS43 and MSS54 engine computers, airbag, body module, immobiliser and gearbox.",
        },
        "lede": {
            "new": "The four-digit codes a BMW from about 2006 on keeps in its own modules, like 2A82 or 5E1A. Ordinary OBD readers usually don't show them.",
            "old": "The two-digit codes in the modules of an E46, E39 or E53. The same number means something different in each module, and even in each version of a module, so find your module first.",
        },
        "tabs": {"new": "E90, E60 and E70 (four digits)", "old": "E46 and E39 (two digits)"},
        "family": {"E9x": "E90 family", "E60": "E60 family", "E70": "E70 family", "E46": "E46", "E39": "E39"},
        "label": "Code or word", "hint": "2A82, or VANOS", "hint_old": "3D, or window", "jump": "Modules",
        "none": "Nothing here matches that. The app also knows the 2,066 standard OBD-II codes (the ones that start with P, B, C or U) and gives any other BMW code a meaning from its number range.",
        "count": "{n} meanings", "one": "one source so far", "engines": "Engines: ", "cars": "Cars: ",
        "read": "Read the codes on your own car",
        "read_text": "Klemme15 is a free, open-source app that reads every module's faults with a K+DCAN cable and shows these meanings next to them, with fix guides and tests. No account, no ads.",
        "get": "Get Klemme15", "home": "", "cars_link": "Will it work on my car?",
        "about": "Good to know",
        "about_text": 'These meanings are written in our own words from public sources, and most haven\'t been confirmed on a real car. A code says what a module noticed, not which part to buy, so test before you replace anything. <a href="{repo}/blob/main/docs/FAULT-DATA.md">Where the meanings come from</a>, and the <a href="{repo}/blob/main/src/Klemme15.Data/db/bmw-codes.json">data with the sources of every code</a>.',
        "wrong": 'Is one wrong or missing? <a href="{repo}/issues/new/choose">Tell us</a>, with your car and engine.',
        "legal": "Copyright © 2026 Kindric Castro. GPL-3.0. Klemme15 is an independent open-source project, not affiliated with or endorsed by BMW AG. BMW is a trademark of BMW AG.",
        "nav": "Main", "download": "Download", "src": "Source code", "support": "Help keep it going",
    },
    "de": {
        "title": {"new": "BMW-Fehlercodes für E90, E60 und E70 in klaren Worten", "old": "BMW-Fehlercodes für E46 und E39 in klaren Worten"},
        "desc": {
            "new": "{n} BMW-Fehlercodes für E90-Familie, E60 und E70 in klaren Worten erklärt, mit dem, was Sie zuerst prüfen: Motor, DSC, FRM, Airbag, Getriebe und mehr.",
            "old": "{n} BMW-Fehlercodes für E46, E39 und E53 in klaren Worten erklärt: Motorsteuergeräte MS42, MS43 und MSS54, Airbag, Grundmodul, Wegfahrsperre und Getriebe.",
        },
        "lede": {
            "new": "Die vierstelligen Codes, die ein BMW ab etwa 2006 in seinen eigenen Steuergeräten speichert, zum Beispiel 2A82 oder 5E1A. Gewöhnliche OBD-Lesegeräte zeigen sie meistens nicht an.",
            "old": "Die zweistelligen Codes aus den Steuergeräten von E46, E39 und E53. Dieselbe Nummer bedeutet in jedem Steuergerät etwas anderes, sogar in jeder Version davon. Suchen Sie deshalb zuerst Ihr Steuergerät.",
        },
        "tabs": {"new": "E90, E60 und E70 (vierstellig)", "old": "E46 und E39 (zweistellig)"},
        "family": {"E9x": "E90-Familie", "E60": "E60-Familie", "E70": "E70-Familie", "E46": "E46", "E39": "E39"},
        "label": "Code oder Wort", "hint": "2A82 oder VANOS", "hint_old": "3D oder Fenster", "jump": "Steuergeräte",
        "none": "Dazu steht hier nichts. Die App kennt auch die 2.066 genormten OBD-II-Codes (die mit P, B, C oder U beginnen) und gibt jedem anderen BMW-Code eine Bedeutung aus seinem Nummernbereich.",
        "count": "{n} Bedeutungen", "one": "bisher eine Quelle", "engines": "Motoren: ", "cars": "Autos: ",
        "read": "Die Codes am eigenen Auto auslesen",
        "read_text": "Klemme15 ist eine kostenlose Open-Source-App. Sie liest mit einem K+DCAN-Kabel die Fehler aller Steuergeräte und zeigt diese Bedeutungen gleich dazu, mit Anleitungen und Tests. Kein Konto, keine Werbung.",
        "get": "Klemme15 holen", "home": "de/", "cars_link": "Passt es zu meinem Auto?",
        "about": "Gut zu wissen",
        "about_text": 'Diese Bedeutungen sind in eigenen Worten nach öffentlichen Quellen geschrieben, und die meisten sind noch nicht an einem echten Auto bestätigt. Ein Code sagt, was ein Steuergerät bemerkt hat, nicht, welches Teil Sie kaufen müssen. Testen Sie also, bevor Sie etwas tauschen. <a href="{repo}/blob/main/docs/FAULT-DATA.md">Woher die Bedeutungen kommen</a> und die <a href="{repo}/blob/main/src/Klemme15.Data/db/bmw-codes.json">Daten mit den Quellen zu jedem Code</a> (beides auf Englisch).',
        "wrong": 'Etwas ist falsch oder fehlt? <a href="{repo}/issues/new/choose">Sagen Sie es uns</a>, mit Auto und Motor.',
        "legal": "Copyright © 2026 Kindric Castro. GPL-3.0. Klemme15 ist ein unabhängiges Open-Source-Projekt, nicht mit der BMW AG verbunden oder von ihr unterstützt. BMW ist eine Marke der BMW AG.",
        "nav": "Hauptmenü", "download": "Download", "src": "Quellcode", "support": "Unterstützen",
    },
    "bg": {
        "title": {"new": "Кодове за грешки на BMW E90, E60 и E70 с ясни думи", "old": "Кодове за грешки на BMW E46 и E39 с ясни думи"},
        "desc": {
            "new": "{n} кода за грешки на BMW за фамилията E90, E60 и E70, обяснени с ясни думи, с това какво да проверите първо: двигател, DSC, FRM, въздушни възглавници, скоростна кутия и още.",
            "old": "{n} кода за грешки на BMW за E46, E39 и E53, обяснени с ясни думи: компютрите на двигателя MS42, MS43 и MSS54, въздушни възглавници, основен модул, имобилайзер и скоростна кутия.",
        },
        "lede": {
            "new": "Четиризначните кодове, които BMW от около 2006 г. нататък пази в собствените си модули, например 2A82 или 5E1A. Обикновените OBD четци най-често не ги показват.",
            "old": "Двузначните кодове в модулите на E46, E39 и E53. Един и същ номер означава различно нещо във всеки модул, дори във всяка версия на модула, затова първо намерете своя модул.",
        },
        "tabs": {"new": "E90, E60 и E70 (четиризначни)", "old": "E46 и E39 (двузначни)"},
        "family": {"E9x": "фамилия E90", "E60": "фамилия E60", "E70": "фамилия E70", "E46": "E46", "E39": "E39"},
        "label": "Код или дума", "hint": "2A82 или VANOS", "hint_old": "3D или волан", "jump": "Модули",
        "none": "Тук няма такова нещо. Приложението знае и 2066 стандартни кода OBD-II (тези, които започват с P, B, C или U) и дава на всеки друг код на BMW значение според обхвата на номера му.",
        "count": "{n} значения", "one": "засега един източник", "engines": "Двигатели: ", "cars": "Коли: ",
        "read": "Прочетете кодовете на своята кола",
        "read_text": "Klemme15 е безплатно приложение с отворен код, което чете грешките на всички модули с кабел K+DCAN и показва тези значения до тях, с упътвания и тестове. Без профил, без реклами.",
        "get": "Вземете Klemme15", "home": "bg/", "cars_link": "Ще работи ли с моята кола?",
        "about": "Добре е да знаете",
        "about_text": 'Тези значения са написани с наши думи по публични източници и повечето още не са потвърдени на истинска кола. Кодът казва какво е забелязал един модул, а не коя част да купите, затова тествайте, преди да смените нещо. <a href="{repo}/blob/main/docs/FAULT-DATA.md">Откъде идват значенията</a> и <a href="{repo}/blob/main/src/Klemme15.Data/db/bmw-codes.json">данните с източниците за всеки код</a> (и двете на английски).',
        "wrong": 'Нещо е грешно или липсва? <a href="{repo}/issues/new/choose">Кажете ни</a>, с колата и двигателя си.',
        "legal": "Copyright © 2026 Kindric Castro. GPL-3.0. Klemme15 е независим проект с отворен код, който не е свързан с BMW AG и не е одобрен от нея. BMW е търговска марка на BMW AG.",
        "nav": "Главно меню", "download": "Изтегляне", "src": "Изходен код", "support": "Помогнете и вие",
    },
    "ru": {
        "title": {"new": "Коды ошибок BMW E90, E60 и E70 простыми словами", "old": "Коды ошибок BMW E46 и E39 простыми словами"},
        "desc": {
            "new": "Коды ошибок BMW ({n}) для семейства E90, E60 и E70 простыми словами и что проверить сначала: двигатель, DSC, FRM, подушки безопасности, коробка передач и другое.",
            "old": "Коды ошибок BMW ({n}) для E46, E39 и E53 простыми словами: блоки управления двигателем MS42, MS43 и MSS54, подушки безопасности, основной блок кузова, иммобилайзер и коробка передач.",
        },
        "lede": {
            "new": "Четырехзначные коды, которые BMW примерно с 2006 года хранит в собственных блоках, например 2A82 или 5E1A. Обычные сканеры OBD чаще всего их не показывают.",
            "old": "Двузначные коды в блоках E46, E39 и E53. Один и тот же номер означает разное в каждом блоке и даже в каждой версии блока, поэтому сначала найдите свой блок.",
        },
        "tabs": {"new": "E90, E60 и E70 (четырехзначные)", "old": "E46 и E39 (двузначные)"},
        "family": {"E9x": "семейство E90", "E60": "семейство E60", "E70": "семейство E70", "E46": "E46", "E39": "E39"},
        "label": "Код или слово", "hint": "2A82 или VANOS", "hint_old": "3D или подушка", "jump": "Блоки",
        "none": "Здесь такого нет. Приложение знает и 2066 стандартных кодов OBD-II (те, что начинаются с P, B, C или U) и дает любому другому коду BMW значение по диапазону его номера.",
        "count": "Значений: {n}", "one": "пока один источник", "engines": "Двигатели: ", "cars": "Машины: ",
        "read": "Прочитайте коды своей машины",
        "read_text": "Klemme15 - бесплатное приложение с открытым кодом, которое читает ошибки всех блоков через кабель K+DCAN и показывает рядом эти значения, с инструкциями и тестами. Без учетной записи, без рекламы.",
        "get": "Скачать Klemme15", "home": "ru/", "cars_link": "Подойдет ли она к моей машине?",
        "about": "Полезно знать",
        "about_text": 'Эти значения написаны своими словами по открытым источникам, и большинство еще не подтверждено на настоящей машине. Код говорит, что заметил блок, а не какую деталь покупать, поэтому проверяйте, прежде чем что-то менять. <a href="{repo}/blob/main/docs/FAULT-DATA.md">Откуда взяты значения</a> и <a href="{repo}/blob/main/src/Klemme15.Data/db/bmw-codes.json">данные с источниками каждого кода</a> (все на английском).',
        "wrong": 'Что-то неверно или отсутствует? <a href="{repo}/issues/new/choose">Напишите нам</a>, указав машину и двигатель.',
        "legal": "Copyright © 2026 Kindric Castro. GPL-3.0. Klemme15 - независимый проект с открытым кодом, не связанный с BMW AG и не одобренный ею. BMW - товарный знак BMW AG.",
        "nav": "Главное меню", "download": "Скачать", "src": "Исходный код", "support": "Помочь проекту",
    },
}

CSS = """
    :root { --paper: #EDEFEA; --paper-deep: #E1E5DD; --ink: #14233A; --ink-soft: #4B576A; --rule: #B9C0BC; --wire15: #1D7546;
      --wide: "Archivo", system-ui, sans-serif; --mono: "IBM Plex Mono", ui-monospace, Consolas, monospace; }
    * { box-sizing: border-box; }
    html { -webkit-text-size-adjust: 100%; scroll-padding-top: 150px; }
    body { margin: 0; background: var(--paper); color: var(--ink); font-family: var(--wide); font-size: 18px; line-height: 1.55; }
    a { color: var(--wire15); text-decoration-thickness: 1px; text-underline-offset: 3px; }
    a:hover { text-decoration-thickness: 2px; }
    :focus-visible { outline: 3px solid var(--wire15); outline-offset: 3px; }
    .wrap { max-width: 1180px; margin: 0 auto; padding: 0 24px; }
    h1, h2 { font-stretch: 125%; font-weight: 800; letter-spacing: -0.01em; line-height: 1.08; margin: 0; }
    h1 { font-size: clamp(34px, 5vw, 60px); max-width: 18ch; }
    h2 { font-size: clamp(23px, 2.6vw, 30px); }
    h1, h2, p, .jump a { overflow-wrap: anywhere; }
    @media (max-width: 560px) { h1, h2, p, .jump a { hyphens: auto; } }
    p { margin: 0 0 1em; max-width: 70ch; }
    .lede { font-size: 20px; color: var(--ink-soft); margin-top: 18px; }
    .small { font-size: 15px; color: var(--ink-soft); }
    header { border-bottom: 2px solid var(--ink); }
    header .wrap { display: flex; align-items: center; gap: 10px 24px; min-height: 58px; flex-wrap: wrap; }
    .brand { display: flex; align-items: center; gap: 10px; color: var(--ink); text-decoration: none; font-stretch: 125%; font-weight: 800; font-size: 20px; }
    header nav { margin-left: auto; display: flex; flex-wrap: wrap; gap: 4px 20px; font-size: 16px; }
    header nav a { color: var(--ink); text-decoration: none; padding: 6px 0; }
    header nav a.get { color: var(--wire15); font-weight: 700; }
    .top { padding-top: 48px; padding-bottom: 26px; }
    .tabs { display: flex; flex-wrap: wrap; gap: 6px 26px; margin-top: 8px; }
    .tabs [aria-current] { font-weight: 700; color: var(--ink); }
    .find { position: sticky; top: 0; z-index: 5; background: var(--paper); border-top: 2px solid var(--ink); border-bottom: 2px solid var(--ink); padding: 14px 0; }
    .find .wrap { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 14px; }
    .find label { font-weight: 700; }
    .find input { font: inherit; color: var(--ink); background: #fff; border: 2px solid var(--ink); border-radius: 3px; padding: 9px 12px; width: 300px; max-width: 100%; }
    .jump { columns: 3 260px; column-gap: 36px; list-style: none; margin: 14px 0 0; padding: 0; font-size: 16px; }
    .jump li { margin-bottom: 5px; break-inside: avoid; }
    .module { padding: 40px 0 0; }
    .module > p { margin: 6px 0 12px; }
    .code { display: grid; grid-template-columns: 92px minmax(0, 1fr); border-top: 1px solid var(--rule); padding: 11px 0; }
    .code > b { font-family: var(--mono); font-weight: 500; font-size: 18px; }
    .code p { margin: 0; }
    .code p + p { font-size: 16px; color: var(--ink-soft); margin-top: 3px; }
    [hidden] { display: none !important; }
    @media (max-width: 560px) { .code { grid-template-columns: 66px minmax(0, 1fr); } .find input { width: 100%; } }
    .read { margin-top: 56px; padding: 44px 0 34px; background: var(--paper-deep); border-top: 2px solid var(--ink); }
    .read h2 { margin-bottom: 12px; }
    .button { display: inline-block; padding: 12px 20px; background: var(--ink); color: var(--paper); text-decoration: none; font-weight: 700; border-radius: 3px; margin-right: 18px; }
    .button:hover { background: var(--wire15); }
    .read h2 ~ h2 { margin-top: 40px; }
    footer { border-top: 2px solid var(--ink); padding: 28px 0 44px; font-size: 15px; color: var(--ink-soft); }
"""

# Everything happens in the browser. The code after the # in the address isn't sent to any server.
SCRIPT = """
    (function () {
      var box = document.getElementById("q"), none = document.getElementById("none"), start = document.getElementById("start");
      var modules = [].slice.call(document.querySelectorAll(".module")).map(function (m) {
        return { el: m, codes: [].slice.call(m.querySelectorAll(".code")).map(function (c) {
          return { el: c, code: c.firstElementChild.textContent.toLowerCase(), text: (m.querySelector("h2").textContent + " " + c.textContent).toLowerCase() };
        }) };
      });
      var filter = function () {
        var q = box.value.trim().toLowerCase().replace(/^0x/, ""), any = false;
        var exact = modules.some(function (m) { return m.codes.some(function (c) { return c.code === q; }); });
        modules.forEach(function (m) {
          var shown = false;
          m.codes.forEach(function (c) {
            var hit = !q || (exact ? c.code === q : c.text.indexOf(q) >= 0);
            c.el.hidden = !hit; shown = shown || hit;
          });
          m.el.hidden = !shown; any = any || shown;
        });
        none.hidden = any; start.hidden = !!q;
      };
      var fromAddress = function () {
        var h = "";
        try { h = decodeURIComponent(location.hash.slice(1)); } catch (e) { return; }
        if (!h || document.getElementById(h)) return;
        box.value = h; filter(); window.scrollTo(0, document.querySelector(".find").offsetTop);
      };
      box.addEventListener("input", filter);
      window.addEventListener("hashchange", fromAddress);
      fromAddress();
    })();
"""


def esc(text):
    return html.escape(text, quote=True)


def sections(kind):
    """(id, module id, version or None, [(code, entry)]) in the order of the page: the engine first."""
    ids = [m for m in CODES if m.startswith(("E46.", "E39.")) == (kind == "old")]
    order = {"E9x": 0, "E46": 0, "E60": 1, "E39": 1, "E70": 2}
    ids.sort(key=lambda m: (order[m.split(".")[0]], not m.endswith(".DME"), m))
    for module in ids:
        found = {}
        for code, entries in CODES[module].items():
            for entry in entries if isinstance(entries, list) else [entries]:
                for version in entry.get("variants") or [None]:
                    found.setdefault(version, []).append((code, entry))
        for version in sorted(found, key=lambda v: (v is None, v or "")):
            name = module.replace(".", "-").lower() + ("-" + VERSIONS[version][0].split()[0].lower() if version else "")
            yield name, module, version, sorted(found[version], key=lambda c: c[0])


def page(kind, lang):
    t = T[lang]
    say = (lambda s: s) if lang == "en" else (lambda s: SAY[lang][s])
    name = (lambda s: s) if lang == "en" else (lambda s: SAY_NAME[lang].get(s, s))
    file = {"new": "", "old": "e46.html"}[kind]
    up = "../" if lang == "en" else "../../"
    here = SITE + t["home"] + "fault-codes/" + file
    others = "".join(f'<a href="{up}{T[o]["home"]}fault-codes/{file}" lang="{o}" hreflang="{o}">{name_of}</a>' for o, name_of in LANGUAGES.items() if o != lang)
    alternates = "\n".join(f'  <link rel="alternate" hreflang="{o}" href="{SITE}{T[o]["home"]}fault-codes/{file}">' for o in LANGUAGES)
    font, font_url = FONTS[lang]
    jump, body, total = [], [], 0
    for anchor, module, version, codes in sections(kind):
        title = name(NAMES[module]) + ", " + (VERSIONS[version][0] if version else t["family"][module.split(".")[0]])
        jump.append(f'<li><a href="#{anchor}">{esc(title)}</a></li>')
        cars = t["cars"] + VERSIONS[version][1] + ". " if version else ""
        body.append(f'    <section class="module" id="{anchor}">\n      <h2>{esc(title)}</h2>\n      <p class="small">{esc(cars)}{t["count"].format(n=len(codes))}.</p>')
        for code, e in codes:
            total += 1
            more = [esc(say(e["hint"]))] if e.get("hint") else []
            note = [t["engines"] + ", ".join(e["engines"])] if e.get("engines") else []
            if e["confidence"] != "high":
                note.append(t["one"])
            if note:
                note = ", ".join(note)
                more.append(esc(note[0].upper() + note[1:]) + ".")
            more = f'<p>{" ".join(more)}</p>' if more else ""
            body.append(f'      <div class="code"><b>{code}</b><div><p>{esc(say(e["text"]))}</p>{more}</div></div>')
        body.append("    </section>")
    title, desc = t["title"][kind], t["desc"][kind].format(n=total)
    tabs = "".join(f'<a href="{("./" if k == "new" else "e46.html")}"{" aria-current=" + chr(34) + "page" + chr(34) if k == kind else ""}>{t["tabs"][k]}</a>' for k in ("new", "old"))
    out = f"""<!doctype html>
<html lang="{lang}">
<head>
  <!-- Written by scripts/build-code-pages.py from the app's own data. Change the data, not this file. -->
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>{title} | Klemme15</title>
  <meta name="description" content="{esc(desc)}">
  <link rel="canonical" href="{here}">
{alternates}
  <meta property="og:type" content="website">
  <meta property="og:url" content="{here}">
  <meta property="og:title" content="{title}">
  <meta property="og:description" content="{esc(desc)}">
  <meta property="og:image" content="{SITE}brand/klemme15-social.png">
  <meta name="twitter:card" content="summary_large_image">
  <meta name="theme-color" content="#EDEFEA">
  <link rel="icon" href="{up}brand/klemme15-icon.svg" type="image/svg+xml">
  <link rel="preconnect" href="https://fonts.googleapis.com">
  <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
  <link href="https://fonts.googleapis.com/css2?family={font_url}&family=IBM+Plex+Mono:wght@400;500&display=swap" rel="stylesheet">
  <style>{CSS.replace('Archivo', font)}  </style>
</head>
<body>
  <header>
    <div class="wrap">
      <a class="brand" href="../"><img src="{up}brand/klemme15-icon.svg" alt="" width="30" height="30">Klemme15</a>
      <nav aria-label="{t["nav"]}">{others}<a class="get" href="../#download">{t["download"]}</a></nav>
    </div>
  </header>
  <main>
    <div class="wrap top">
      <h1>{title}</h1>
      <p class="lede">{t["lede"][kind]}</p>
      <div class="tabs">{tabs}</div>
    </div>
    <div class="find"><div class="wrap"><label for="q">{t["label"]}</label><input id="q" type="search" autocomplete="off" spellcheck="false" placeholder="{t["hint" if kind == "new" else "hint_old"]}"></div></div>
    <div class="wrap">
    <div id="start" class="module">
      <h2>{t["jump"]}</h2>
      <ul class="jump">{"".join(jump)}</ul>
    </div>
    <p id="none" class="module" aria-live="polite" hidden>{t["none"]}</p>
{chr(10).join(body)}
    </div>
    <div class="read"><div class="wrap">
      <h2>{t["read"]}</h2>
      <p>{t["read_text"]}</p>
      <p><a class="button" href="../#download">{t["get"]}</a><a href="../#cars">{t["cars_link"]}</a></p>
      <h2>{t["about"]}</h2>
      <p>{t["about_text"].format(repo=REPO)}</p>
      <p>{t["wrong"].format(repo=REPO)}</p>
    </div></div>
  </main>
  <footer><div class="wrap">
    <p><a href="{REPO}">{t["src"]}</a> &nbsp; <a href="../#support">{t["support"]}</a></p>
    <p>{t["legal"]}</p>
  </div></footer>
  <script>{SCRIPT}  </script>
</body>
</html>
"""
    target = DOCS / t["home"] / "fault-codes" / (file or "index.html")
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(out, encoding="utf-8", newline="\n")
    print(f"{target.relative_to(ROOT)}: {total} meanings, {len(out) // 1024} KB")


for language in T:
    for which in ("new", "old"):
        page(which, language)

urls = ""
for path in ("", "fault-codes/", "fault-codes/e46.html", "e46-mac.html"):
    alternates = "".join(f'    <xhtml:link rel="alternate" hreflang="{o}" href="{SITE}{T[o]["home"]}{path}"/>\n' for o in LANGUAGES)
    urls += "".join(f"  <url>\n    <loc>{SITE}{T[o]['home']}{path}</loc>\n{alternates}  </url>\n" for o in LANGUAGES)
urls += f"  <url>\n    <loc>{SITE}confirmed/</loc>\n  </url>\n"   # the cars owners have confirmed, in English only
for path in ("", *sorted(p.name for p in (DOCS / "help").glob("*.html") if p.name != "index.html")):   # the help pages, in English only
    urls += f"  <url>\n    <loc>{SITE}help/{path}</loc>\n  </url>\n"
urls += f"  <url>\n    <loc>{SITE}learn/</loc>\n  </url>\n"   # the video tutorials, in English only
(DOCS / "sitemap.xml").write_text(f"""<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">
{urls}</urlset>
""", encoding="utf-8", newline="\n")
