"""Independently read all release files. Usage: python verify.py <installed> <report.json.generated>."""
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path
import sys


HERE = Path(__file__).resolve().parent
SIZE = 1366


def require(condition, message):
    if not condition:
        raise ValueError(message)


def images(root):
    paths = [p.relative_to(root).as_posix() for p in root.rglob("*.beam")]
    require(len(paths) == len({p.casefold() for p in paths}) == SIZE, root)
    return set(paths)


def code(data):
    require(data[:4] == b"FOR1" and data[8:12] == b"BEAM", "Not a BEAM")
    require(int.from_bytes(data[4:8], "big") + 8 == len(data), "Container length")
    cursor = 12
    body = None
    while cursor < len(data):
        tag = data[cursor:cursor + 4]
        size = int.from_bytes(data[cursor + 4:cursor + 8], "big")
        cursor += 8
        require(cursor + size <= len(data), "Truncated chunk")
        if tag == b"Code":
            require(body is None, "Duplicate Code")
            body = data[cursor:cursor + size]
        cursor += (size + 3) & ~3
    require(body is not None and cursor == len(data), "Incomplete BEAM")
    return body


def compare(reference, generated):
    scope = (HERE / "all.txt").read_text(encoding="utf-8-sig").splitlines()
    evidence = json.loads((HERE / "independent-images.json").read_bytes())
    require(len(scope) == SIZE and set(scope) == set(evidence), "Unexpected scope")
    require(set(scope) == images(reference) == images(generated), "Path set differs")
    result = Counter({"Equal": 0, "Different": 0, "CodeEqual": 0, "Bytes": 0})
    for name in scope:
        source, output = reference / name, generated / name
        require(not source.samefile(output), name)
        before, after = source.read_bytes(), output.read_bytes()
        require(sha256(before).hexdigest() == evidence[name]["otp"], name + " reference")
        # Compare exact files including headers, chunk padding and metadata.
        if before == after:
            result["Equal"] += 1
        else:
            result["Different"] += 1
            print(name, sha256(after).hexdigest(), file=sys.stderr)
        result["Bytes"] += len(after)
        result["CodeEqual"] += int(code(before) == code(after))
    print(json.dumps(result, sort_keys=True))
    require(result["Equal"] == SIZE, "Whole-file comparison failed")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    compare(Path(sys.argv[1]), Path(sys.argv[2]))
