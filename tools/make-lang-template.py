"""Collects every English text in the source into lang/_template.json (and adds new texts to the language files).

    python tools/make-lang-template.py          writes the template
    python tools/make-lang-template.py check    fails when the template is out of date (used by the build)

Values inside a text become {0}, {1}… in order, exactly as Kestrel.Core/Loc.cs looks them up.
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).parent.parent
ESC = {"n": "\n", "t": "\t", "\\": "\\", '"': '"', "'": "'", "r": "\r", "0": "\0"}


def literal(s: str, i: int):
    """Reads one C# string literal at s[i:]; returns (template, end), or None when it isn't a plain or $ literal."""
    while s[i].isspace():
        i += 1
    interp = s[i] == "$"
    i += interp
    if s[i] != '"' or s[i:i + 3] == '"""':
        return None
    i, out, n = i + 1, [], 0
    while s[i] != '"':
        c = s[i]
        if c == "\\":
            if s[i + 1] == "u":
                out.append(chr(int(s[i + 2:i + 6], 16)))
                i += 6
            else:
                out.append(ESC[s[i + 1]])
                i += 2
        elif interp and c in "{}" and s[i + 1] == c:
            out.append(c * 2)
            i += 2
        elif interp and c == "{":
            depth, i = 1, i + 1
            while depth:
                if s[i] == '"':  # a string inside the hole
                    i += 1
                    while s[i] != '"':
                        i += 2 if s[i] == "\\" else 1
                depth += {"{": 1, "}": -1}.get(s[i], 0)
                i += 1
            out.append("{%d}" % n)
            n += 1
        else:
            out.append(c)
            i += 1
    return "".join(out), i + 1


def collect() -> list[str]:
    found = {}
    for f in sorted((ROOT / "src").rglob("*.cs")):
        if {"obj", "bin"} & set(f.parts):
            continue
        s = f.read_text(encoding="utf-8-sig")
        for m in re.finditer(r"Loc\.T\(", s):
            if (r := literal(s, m.end())) and re.search(r"[A-Za-z]", re.sub(r"\{\d+\}", "", r[0])):
                found[r[0]] = ""
        # Texts kept in tables: ("id", "English", "Turkish") on the card and the startup knowledge base.
        for pat in (r'\("[a-z]+", (?=")', r'\((?:true|false|[\d.]+), (?=")', r'new\((?="(?:[^"\\]|\\.)*", "(?:[^"\\]|\\.)*", Advice\.)'):
            if f.name in ("DesktopCard.cs", "KnownEntries.cs"):
                for m in re.finditer(pat, s):
                    if r := literal(s, m.end()):
                        found[r[0]] = ""
    return sorted(found, key=str.casefold)


def dump(p: Path, d: dict) -> str:
    return json.dumps(d, ensure_ascii=False, indent=2) + "\n"


if __name__ == "__main__":
    texts = collect()
    t = ROOT / "lang/_template.json"
    new = dump(t, {k: "" for k in texts})
    if sys.argv[1:] == ["check"]:
        sys.exit(0 if t.exists() and t.read_text(encoding="utf-8") == new else "lang/_template.json is out of date: run python tools/make-lang-template.py")
    t.write_text(new, encoding="utf-8", newline="\n")
    for f in ROOT.glob("lang/??.json"):
        old = json.loads(f.read_text(encoding="utf-8"))
        f.write_text(dump(f, {k: old.get(k, "") for k in texts}), encoding="utf-8", newline="\n")
        print(f.name, sum(bool(old.get(k)) for k in texts), "of", len(texts))
    print(len(texts), "texts")
