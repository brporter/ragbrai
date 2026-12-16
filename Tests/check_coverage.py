"""Require a hit on every authored C# production line and report source generators separately."""
from collections import defaultdict
import json
from pathlib import Path
import sys

tests = Path(__file__).resolve().parent
root = tests.parent


def check(report):
    # Discover production source independently: an uninstrumented assembly must fail too.
    expected = {
        path for project in root.glob("*/*.csproj") if project.parent != tests
        for path in project.parent.rglob("*.cs")
        if not {"bin", "obj"}.intersection(path.relative_to(project.parent).parts)
    }
    if not expected:
        raise ValueError("No production C# files found")
    hits = defaultdict(dict)
    for files in report.values():
        for filename, classes in files.items():
            path = Path(filename).resolve()
            for methods in classes.values():
                for method in methods.values():
                    for line, count in method["Lines"].items():
                        number = int(line)
                        hits[path][number] = hits[path].get(number, 0) + count

    generated = {p for p in hits if p.is_relative_to(root) and "obj" in p.relative_to(root).parts}
    missing = expected - hits.keys()
    for path in sorted(missing):
        print(f"Missing instrumentation: {path.relative_to(root)}")

    failed = bool(missing)
    for group, paths in [("Production", hits.keys() - generated), ("Compiler-generated", generated)]:
        total = sum(len(hits[p]) for p in paths)
        missed = 0
        for path in sorted(paths):
            uncovered = sorted(n for n, count in hits[path].items() if not count)
            if uncovered and group == "Production":
                print(f"Uncovered lines in {path}: {uncovered}")
                failed = True
            missed += len(uncovered)
        print(f"{group} line coverage: {total - missed}/{total}")
    return int(failed)


if __name__ == "__main__":
    sys.exit(check(json.loads((tests / "coverage.json").read_text())))
