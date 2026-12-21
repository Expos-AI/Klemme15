#!/usr/bin/env python3
# Klemme15: lists the database texts that need a translation, and checks a language's files.
#
#   python tools/translations/db_texts.py missing de            texts with no German yet, per file
#   python tools/translations/db_texts.py export de out_dir     one JSON per file of untranslated texts {english: ""}
#
# Translations live in src/Klemme15.Data/db/<lang>/<file>, keyed by the English text.
import json, os, sys

DB = os.path.join(os.path.dirname(__file__), "..", "..", "src", "Klemme15.Data", "db")

def walk(node, steps):
    if not steps:
        if isinstance(node, str):
            yield node
        return
    step, rest = steps[0], steps[1:]
    if step == "[]":
        if isinstance(node, list):
            for item in node:
                yield from walk(item, rest)
    elif step == "*":
        if isinstance(node, dict):
            for key, item in node.items():
                if not key.startswith("$"):
                    yield from walk(item, rest)
    elif isinstance(node, dict) and step in node:
        yield from walk(node[step], rest)

def split(path):
    steps = []
    for part in path.replace("[]", ".[]").split("."):
        if part:
            steps.append(part)
    return steps

def texts(file, paths):
    with open(os.path.join(DB, file), encoding="utf-8") as f:
        data = json.load(f)
    seen = []
    for path in paths:
        for text in walk(data, split(path)):
            if text.strip() and text not in seen:
                seen.append(text)
    return seen

def main():
    with open(os.path.join(DB, "translatable.json"), encoding="utf-8") as f:
        files = json.load(f)["files"]
    cmd, lang = sys.argv[1], sys.argv[2]
    for file, paths in files.items():
        done = {}
        own = os.path.join(DB, lang, file)
        if os.path.exists(own):
            with open(own, encoding="utf-8") as f:
                done = json.load(f)
        missing = [t for t in texts(file, paths) if not done.get(t)]
        if cmd == "missing":
            print(f"{file}: {len(missing)} missing")
        elif cmd == "export":
            os.makedirs(sys.argv[3], exist_ok=True)
            with open(os.path.join(sys.argv[3], file), "w", encoding="utf-8", newline="\n") as f:
                json.dump({t: "" for t in missing}, f, ensure_ascii=False, indent=1)

if __name__ == "__main__":
    main()
