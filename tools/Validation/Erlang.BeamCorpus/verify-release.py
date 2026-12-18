"""Pin the complete OTP file set before compilation and compare fresh output."""
import hashlib
import json
from pathlib import Path
import sys

SCOPE = Path(__file__).resolve().parents[3] / "docs/validation/part-2593-compiler-passes/corpus"
SIZE = 1366


def require(condition, message):
    if not condition:
        raise ValueError(message)


def images(root):
    paths = [p.relative_to(root).as_posix() for p in root.rglob("*")
             if p.suffix.lower() == ".beam"]
    require(len(paths) == len({p.casefold() for p in paths}), "Duplicate BEAM path")
    return set(paths)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def verify(reference, work, before):
    names = (SCOPE / "all.txt").read_text(encoding="utf-8-sig").splitlines()
    pins = json.loads((SCOPE / "independent-images.json").read_bytes())
    require(len(names) == len(set(names)) == SIZE, "Incomplete or duplicate scope")
    require(set(names) == set(pins) == images(reference), "Unexpected reference set")
    actual = {name: sha((reference / name).read_bytes()) for name in names}
    for name in names:
        require(actual[name] == pins[name]["otp"], "Reference changed: " + name)
    frozen = work / "reference-sha256.json"
    generated = work / "report.json.generated"
    report = work / "report.json"
    if before:
        require(not generated.exists() and not report.exists(), "Stale compilation outputs")
        with frozen.open("x", encoding="utf-8") as stream:
            json.dump(actual, stream, indent=2)
        print(f"Verified {len(actual)} pinned reference hashes")
        return
    require(json.loads(frozen.read_bytes()) == actual, "Reference changed during compilation")
    outputs = images(generated)
    rows = {}
    for name in sorted(set(names) | outputs):
        candidate = generated / name
        digest = None
        same = False
        if name in outputs:
            data = candidate.read_bytes()
            digest = sha(data)
            if name in actual:
                original = reference / name
                require(not original.samefile(candidate), "Aliased reference: " + name)
                same = data == original.read_bytes()
        rows[name] = dict(reference=actual.get(name), candidate=digest,
                          equal=same and digest == actual.get(name))
    failed = [name for name, row in rows.items() if not row["equal"]]
    with (work / "comparison.json").open("x", encoding="utf-8") as stream:
        json.dump(rows, stream, indent=2)
    print(f"Equal {len(rows)-len(failed)}/{SIZE}, mismatched paths {len(failed)}")
    require(not failed, "Missing, extra or different BEAM files: " + str(failed[:20]))
    result = json.loads(report.read_bytes())
    items = result["Modules"]
    require(result["OtpVersion"] == "29.1.1" and result["Total"] == len(items) == SIZE
            and result["Counts"] == {"Equal": SIZE}
            and {row["Beam"].replace(chr(92), "/") for row in items} == set(names)
            and all(row["Status"] == "Equal" for row in items), "Compiler report disagrees")


if __name__ == "__main__":
    mode, installation, directory = sys.argv[1:]
    require(mode in ("before", "after"), "Expected before or after")
    verify(Path(installation), Path(directory), mode == "before")
