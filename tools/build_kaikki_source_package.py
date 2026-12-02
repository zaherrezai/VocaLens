"""Export a source-language Kaikki JSONL file for VocaLens offline import."""

import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path
from urllib.parse import quote


ENTRY_FIELDS = (
    "word", "pos", "sounds", "hyphenation", "hyphenations", "etymology_text",
    "synonyms", "antonyms", "related", "derived", "coordinate_terms",
    "hypernyms", "hyponyms", "holonyms", "meronyms",
)
SENSE_FIELDS = ("id", "glosses", "tags", "examples", "synonyms", "antonyms")


def collect_form_aliases(source: Path, language: str) -> dict:
    open_source = gzip.open if source.name.endswith(".gz") else open
    aliases = defaultdict(dict)
    with open_source(source, "rt", encoding="utf-8") as rows:
        for line in rows:
            if '"form_of"' not in line:
                continue
            row = json.loads(line)
            if row.get("lang_code") != language or not row.get("word"):
                continue
            for sense in row.get("senses", []):
                tags = tuple(tag for tag in sense.get("tags", []) if tag != "form-of")
                for base in sense.get("form_of", []):
                    if base.get("word") and base["word"] != row["word"]:
                        aliases[base["word"]][(row["word"], tags)] = {"form": row["word"], "tags": tags}
    return aliases


def build(source: Path, destination: Path, language: str, definition_language: str) -> int:
    open_source = gzip.open if source.name.endswith(".gz") else open
    aliases = collect_form_aliases(source, language)
    partial = destination.with_name(destination.name + ".partial")
    count = 0
    with open_source(source, "rt", encoding="utf-8") as rows, gzip.open(
        partial, "xt", encoding="utf-8", compresslevel=4
    ) as output:
        for line in rows:
            row = json.loads(line)
            if row.get("lang_code") != language or not row.get("word"):
                continue
            senses = [
                {key: sense[key] for key in SENSE_FIELDS if key in sense}
                for sense in row.get("senses", [])
                if sense.get("glosses") and "form-of" not in sense.get("tags", []) and not sense.get("form_of")
            ]
            if not senses:
                continue
            forms = {}
            for form in row.get("forms", []):
                text = form.get("form")
                tags = tuple(form.get("tags", []))
                if text and not set(tags).intersection({"table-tags", "inflection-template", "class"}):
                    forms[(text, tags)] = {"form": text, "tags": tags}
            already_listed = {text for text, _ in forms}
            forms.update({(text, tags): form for (text, tags), form in aliases.get(row["word"], {}).items()
                          if text not in already_listed})
            entry = {key: row[key] for key in ENTRY_FIELDS if key in row}
            entry.update(
                lang_code=language, definitionLanguage=definition_language, senses=senses,
                forms=list(forms.values()),
                sourceUrl=f"https://{definition_language}.wiktionary.org/wiki/{quote(row['word'])}",
            )
            output.write(json.dumps(entry, ensure_ascii=False, separators=(",", ":")) + "\n")
            count += 1
    if not count:
        partial.unlink()
        raise ValueError(f"No {language} entries found")
    partial.replace(destination)
    return count


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("--language", default="de")
    parser.add_argument("--definition-language", default="en")
    args = parser.parse_args()
    print(build(args.source, args.destination, args.language, args.definition_language))
