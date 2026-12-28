"""Verify the exact release sources, nested plan sizes and CI bindings."""
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path


def records(node):
    if isinstance(node, list):
        for child in node:
            yield from records(child)
    elif isinstance(node, dict):
        if "Path" in node and "Sha256" in node:
            yield node
        for child in node.values():
            yield from records(child)


def source_manifest(root, plan_names):
    distinct = set()
    cache = {}
    totals = Counter()
    plans = {}
    for name in sorted(plan_names):
        plan = root / name
        data = plan.read_bytes()
        modes = Counter()
        for row in records(json.loads(data)):
            parent = plan.parent if row.get("Scope") == "Tool" else root
            if name == "docs/mfa-compatibility.json" and row["Path"].startswith("validation/"):
                parent = root / "docs"
            path = parent / row["Path"]
            method = row.get("HashMode") or "Raw"
            assert method in ("Raw", "TextLF", "BinaryExact")
            if (path, method) not in cache:
                assert path.resolve().is_relative_to(root) and not path.is_symlink(), path
                source = path.read_bytes()
                if method == "TextLF":
                    source = source.replace(b"\r\n", b"\n")
                cache[(path, method)] = sha256(source).hexdigest(), len(source)
            digest, length = cache[(path, method)]
            assert digest == row["Sha256"].lower(), path
            assert row.get("Bytes", length) == row.get("SealedBytes", length) == length, path
            distinct.add(path)
            modes[method] += 1
        assert modes, plan
        plans[name] = dict(count=sum(modes.values()), methods=dict(modes), fileSha256=sha256(data).hexdigest())
        totals.update(modes)
    return dict(plans=plans, occurrences=sum(totals.values()), distinct=len(distinct), methods=dict(totals))


def plan_names(here):
    old = here.parent / "ci-windows/gate/bindings.json"
    plans = set(json.loads(old.read_bytes())["plans"])
    plans.remove("docs/validation/part-2748/ci-windows/monitor-current-source.json")
    plans.add("docs/validation/part-2748/tuple-heap/monitor-current-source.json")
    assert len(plans) == 23
    return plans


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O")
    here = Path(__file__).resolve().parent
    manifest = source_manifest(here.parents[3], plan_names(here))
    assert json.loads((here / "bindings.json").read_bytes()) == manifest
    print("Verified", manifest["occurrences"], "source records for", manifest["distinct"], "files.")
