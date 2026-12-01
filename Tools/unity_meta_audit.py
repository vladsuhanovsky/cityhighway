#!/usr/bin/env python3
"""Check tracked Unity metadata before spending time on Unity import/CI."""
import argparse
import collections
import pathlib
import re
import subprocess
import sys
import unittest

GUID = re.compile(r"^guid:[ \t]*([0-9a-fA-F]{32})[ \t]*\r?$", re.MULTILINE)
GUID_LINE = re.compile(r"^guid[ \t]*:", re.MULTILINE)


def audit(entries):
    """entries: iterable of (repo-relative path, text); pure for unit tests."""
    issues = []
    owners = collections.defaultdict(list)
    for path, content in entries:
        found = GUID.findall(content)
        if len(found) != 1 or len(GUID_LINE.findall(content)) != 1:
            issues.append(f"{path}: expected exactly one top-level 32-hex GUID")
            continue
        owners[found[0].lower()].append(path)
    for guid, paths in sorted(owners.items()):
        if len(paths) > 1:
            issues.append(f"duplicate GUID {guid}: {', '.join(sorted(paths))}")
    return sorted(issues)


def check_repo():
    root = pathlib.Path(subprocess.check_output(
        ["git", "rev-parse", "--show-toplevel"], text=True).strip())
    paths = subprocess.check_output(
        ["git", "ls-files", "-z", "--", "Assets"], cwd=root
    ).decode("utf-8").split("\0")
    paths = sorted(set(p for p in paths if p.endswith(".meta")))
    if not paths:
        print("No tracked Unity metadata found.", file=sys.stderr)
        return 1
    entries = []
    errors = []
    for path in paths:
        try:
            entries.append((path, (root / path).read_text(encoding="utf-8-sig")))
        except (OSError, UnicodeError) as exc:
            errors.append(f"{path}: {exc}")
    errors.extend(audit(entries))
    for error in errors:
        print(f"::error::{error}")
    print(f"Unity metadata: {len(paths)} tracked files, {len(errors)} issue(s)")
    return 1 if errors else 0


class AuditTests(unittest.TestCase):
    def test_valid(self):
        self.assertEqual([], audit([("A.meta", "fileFormatVersion: 2\nguid: " + "a"*32 + "\n")]))
    def test_invalid_length(self):
        for size in (31, 33):
            self.assertEqual(1, len(audit([("A.meta", "guid: " + "a"*size)])))
    def test_nonhex_and_missing(self):
        for content in ("guid: " + "z"*32, "fileFormatVersion: 2"):
            self.assertEqual(1, len(audit([("A.meta", content)])))
    def test_duplicate_guid(self):
        self.assertEqual(1, len(audit([("A.meta", "guid: " + "a"*32),
                                        ("B.meta", "guid: " + "A"*32)])))
    def test_repeated_top_level_field(self):
        self.assertEqual(1, len(audit([("A.meta", "guid: " + "a"*32 + "\nguid: invalid")])))
    def test_nested_reference_is_not_asset_guid(self):
        self.assertEqual([], audit([("A.meta", "guid: " + "a"*32 + "\n  guid: " + "b"*32)]))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        suite = unittest.defaultTestLoader.loadTestsFromTestCase(AuditTests)
        sys.exit(0 if unittest.TextTestRunner(verbosity=2).run(suite).wasSuccessful() else 1)
    sys.exit(check_repo())
