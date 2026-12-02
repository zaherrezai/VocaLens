"""Extract explicitly recorded Wiktionary translations into a VocaLens package."""

import argparse
import gzip
import hashlib
import io
import json
from pathlib import Path


def inflected_forms(entry: dict) -> list[str]:
    """Keep written forms explicitly supplied by the German inflection table."""
    headword = entry["word"]
    return list(dict.fromkeys(
        form.strip()
        for item in entry.get("forms", [])
        if isinstance(form := item.get("form"), str) and form.strip() and form.strip() != headword
        and (item.get("source") or "").startswith("Flexion:")
    ))


def build(source: Path, destination: Path, target: str) -> int:
    count = 0
    opener = gzip.open if source.suffix == ".gz" else open
    partial = destination.with_suffix(destination.suffix + ".partial")
    with opener(source, "rt", encoding="utf-8") as entries, partial.open("xb") as output:
        with gzip.GzipFile(filename="", fileobj=output, mode="wb", mtime=0) as compressed:
            with io.TextIOWrapper(compressed, encoding="utf-8", newline="\n") as writer:
                for line in entries:
                    entry = json.loads(line)
                    if entry.get("lang_code") != "de" or not entry.get("word"):
                        continue
                    groups = {}
                    for translation in entry.get("translations", []):
                        word = translation.get("word")
                        if translation.get("lang_code") == target and isinstance(word, str) and word.strip():
                            definition = translation.get("sense") or None
                            groups.setdefault(definition, dict())[word.strip()] = None
                    if not groups:
                        continue
                    senses = [
                        {"definition": definition, "translations": {target: list(words)}}
                        for definition, words in groups.items()
                    ]
                    writer.write(json.dumps({"word": entry["word"], "pos": entry.get("pos"),
                                            "forms": inflected_forms(entry), "senses": senses},
                                            ensure_ascii=False) + "\n")
                    count += 1
    if not count:
        raise ValueError(f"No German translations for {target} in {source}")
    partial.replace(destination)
    return count


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("--target", default="uk")
    args = parser.parse_args()
    count = build(args.source, args.destination, args.target)
    with args.destination.open("rb") as package:
        digest = hashlib.file_digest(package, "sha256").hexdigest()
    print(f"{count} entries, {args.destination.stat().st_size} bytes, SHA-256 {digest}")
