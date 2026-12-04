"""Standard-library localization checks used by ordinary builds and packaging."""
import argparse
import json
import pathlib
import sys

LANGUAGES = ("zh-CN", "en-US", "es-US", "ja", "de-DE", "ru", "ar-SA", "pl", "fr")
KEYS = {"show_locked_titles", "hide_locked_titles", "settings_save_failed"}


def require(condition, detail):
    if not condition:
        raise ValueError(str(detail))


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Duplicate translation key: " + key)
        result[key] = value
    return result


def verify(directory):
    require({p.name for p in directory.glob("*.json")} == {x + ".json" for x in LANGUAGES}, "Expected nine native display languages")
    for language in LANGUAGES:
        data = json.loads((directory / (language + ".json")).read_text(encoding="utf-8"), object_pairs_hook=unique_object)
        require(set(data) == KEYS, (language, "Missing or unknown keys"))
        require(all(isinstance(v, str) and v.strip() for v in data.values()), language)
        require(data["show_locked_titles"] != data["hide_locked_titles"], language)
        require(all("<" not in v and ">" not in v for v in data.values()), "Unexpected rich text")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--localization", type=pathlib.Path, required=True)
    parser.add_argument("--output", type=pathlib.Path)
    args = parser.parse_args()
    verify(args.localization)
    if args.output:
        copied = args.output / "AI2U.EndingListInPauseMenu" / "Localization"
        verify(copied)
        for language in LANGUAGES:
            require((copied / (language + ".json")).read_bytes() == (args.localization / (language + ".json")).read_bytes(), language)
        require((args.output / "AI2U.EndingListInPauseMenu.dll").is_file(), "Built DLL missing")
    print("PASS: 9 native UI languages / 27 labels" + ("; output copies match" if args.output else ""))


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
