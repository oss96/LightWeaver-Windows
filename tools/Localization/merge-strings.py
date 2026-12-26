"""Adds or updates UI strings in shared/localization/catalog.json and the locale packs.

Input: a JSON file mapping each key to its English text, a context line and the translations:
    {"TopBar.Home": {"text": "Home", "context": "Top bar navigation item", "de": "Start", "ar": "..."}}

For every key the script writes the catalog entry (text, context, and `sources` = the files that
use the key, found by scanning the Windows source and the pinned Core source), and leaves
draft translations unstamped for approval in the translation editor.

Usage: python -I tools/Localization/merge-strings.py <strings.json>
       python -I tools/Localization/merge-strings.py --refresh-sources
The second form only re-records `sources` for every catalog key still used, after code moved.
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent.parent
SHARED = ROOT / "shared"
SCAN = {
    ROOT / "src" / "LightWeaver.Windows": ROOT,
    ROOT / "src" / "LightWeaver.WinUI": ROOT,
    SHARED / "src" / "LightWeaver.Core": SHARED,
}
OWNED_PREFIXES = tuple(base.relative_to(root).as_posix() + "/" for base, root in SCAN.items())
USE = re.compile(r'L\.(?:Text|Format|Resolve)\(\s*"([^"]+)"|\{loc:Text\s+(?:Key=)?([^}\s]+)\s*\}')


def sources() -> dict[str, set[str]]:
    found: dict[str, set[str]] = {}
    for base, root in SCAN.items():
        for path in base.rglob("*"):
            if path.suffix not in (".cs", ".xaml") or {"bin", "obj"} & set(path.parts):
                continue
            rel = path.relative_to(root).as_posix()
            for match in USE.finditer(path.read_text(encoding="utf-8-sig")):
                found.setdefault(match.group(1) or match.group(2), set()).add(rel)
    return found


def merge_sources(entry: dict, used: set[str]) -> list[str]:
    other = {path for path in entry.get("sources", []) if not path.startswith(OWNED_PREFIXES)}
    return sorted(other | used)


def refresh_sources() -> None:
    used = sources()
    catalog_path = SHARED / "localization" / "catalog.json"
    catalog = json.loads(catalog_path.read_text(encoding="utf-8-sig"))
    changed = 0
    for key, entry in catalog["strings"].items():
        paths = merge_sources(entry, used.get(key, set()))
        if entry.get("sources") != paths:
            entry["sources"] = paths
            changed += 1
    catalog_path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{changed} source lists refreshed")


def main() -> None:
    if sys.argv[1] == "--refresh-sources":
        refresh_sources()
        return
    spec = json.loads(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8"))
    used = sources()
    catalog_path = SHARED / "localization" / "catalog.json"
    catalog = json.loads(catalog_path.read_text(encoding="utf-8-sig"))
    missing = [k for k in spec if k not in used]
    if missing:
        sys.exit("keys not used in source: " + ", ".join(missing))
    # Validate every locale before writing anything, so a gap never leaves a partial merge.
    locales = sorted((SHARED / "localization" / "locales").glob("*.json"))
    packs = {loc: json.loads(loc.read_text(encoding="utf-8-sig")) for loc in locales}
    gaps = [f"{key}: no {pack['language']}" for pack in packs.values() for key, entry in spec.items() if not isinstance(entry.get(pack["language"]), str) or not entry[pack["language"]].strip()]
    if gaps:
        sys.exit("missing translations: " + ", ".join(gaps))
    for key, entry in spec.items():
        catalog["strings"][key] = {"text": entry["text"], "context": entry["context"], "sources": merge_sources(catalog["strings"].get(key, {}), used[key])}
    catalog["strings"] = dict(sorted(catalog["strings"].items(), key=lambda kv: kv[0]))
    catalog_path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    for locale, pack in packs.items():
        lang = pack["language"]
        for key, entry in spec.items():
            pack["strings"][key] = entry[lang]
            pack.setdefault("sourceHashes", {})[key] = ""
        pack["strings"] = dict(sorted(pack["strings"].items()))
        pack["sourceHashes"] = dict(sorted(pack["sourceHashes"].items()))
        locale.write_text(json.dumps(pack, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{len(spec)} strings merged")


if __name__ == "__main__":
    main()
