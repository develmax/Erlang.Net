"""Recount every actor, message boundary and physical allocation from the archived runs."""
from collections import Counter
from hashlib import sha256
from pathlib import Path
import json
import sys
from zipfile import ZipFile

HERE = Path(__file__).resolve().parent
PREVIOUS = HERE.parent / "part-2748/tuple-heap"
sys.path.insert(0, str(PREVIOUS))
from matrix import LATE, decode, differences

LIMITS = (500, 828, 830, 831, 832, 833, 834, 835, 836, 840, 850, 975, 980, 1600)
TAGS = ("original", "tuples", "integrated")
KEYS = [("promotion", n, limit, kill)
        for n in range(116, 131) for limit in LIMITS for kill in ("true", "false")]


def packet(data):
    records = decode(data)
    assert len(records) == len(KEYS) == 420
    states = {}
    layouts = {}
    for expected, row in zip(KEYS, records):
        assert len(row) == 7 and row[:4] == expected
        _, _, size, kill, options, state, storage = row
        assert options == ["monitor", ("min_heap_size", 233),
                           ("max_heap_size", {"size": size, "kill": kill, "error_logger": "false"})]
        if state in ("killed", LATE):
            assert kill == "true"
        if storage == "undefined":
            assert state in ("killed", LATE)
        else:
            assert state != "killed" and isinstance(storage, tuple)
            sizes, layers = storage
            assert all(isinstance(t, tuple) and len(t) == 3 for t in (sizes, layers))
            assert all(isinstance(n, int) and n >= 0 for n in sizes + layers)
            assert sizes[1] >= sizes[0] and layers[1] <= layers[0]
            assert state in (sizes, LATE)
        states[expected] = state
        layouts[expected] = storage
    return states, layouts


def counts(states, layouts):
    waiting = [layout for layout in layouts.values() if layout != "undefined"]
    return dict(normal=sum(isinstance(s, tuple) and s != LATE for s in states.values()),
                killed=sum(s == "killed" for s in states.values()),
                killedAfterReady=sum(s == LATE for s in states.values()),
                waiting=len(waiting), oldSpace=sum(layout[1][0] > 0 for layout in waiting),
                fragments=sum(layout[1][2] > 0 for layout in waiting))


def compare(files):
    states, layouts = packet(files["otp.etf"])
    assert counts(states, layouts) == dict(normal=337, killed=18, killedAfterReady=65, waiting=402,
                                          oldSpace=94, fragments=168)
    for sample in layouts.values():
        if sample != "undefined":
            (heap, total, stack), (capacity, old, fragments) = sample
            assert heap == 233 and stack == 3 and total == heap + capacity + fragments
            assert (capacity, old) in ((0, 0), (376, 100))
    summary = {"otp": counts(states, layouts)}
    for tag in TAGS:
        current, storage = packet(files[tag + ".etf"])
        wrong = [k for k in states if states[k] != current[k] or layouts[k] != storage[k]]
        summary[tag] = dict(**counts(current, storage), differences=len(wrong),
                            stateDifferences=differences(states, current),
                            storageDifferences=sum(layouts[k] != storage[k] for k in layouts),
                            readoutOnly=sum(states[k] == current[k] for k in wrong))
    assert [summary[k]["differences"] for k in TAGS] == [280, 28, 0]
    assert summary["tuples"]["stateDifferences"] == {"extraKill": 28}
    assert files["integrated.etf"] == files["otp.etf"]
    return summary


def transitions(files):
    samples = {tag: json.loads(files[tag + ".json"]) for tag in TAGS}
    request = ("used", "need", "limit", "kill", "mature", "bare", "registers", "log")
    keys = [tuple(r[k] for k in request) for r in samples["integrated"]]
    assert len(set(keys)) == len(keys) == 21
    for group in samples.values():
        assert [tuple(r[k] for k in request) for r in group] == keys
        assert all(r["before"]["OldSlab"] == r["retiredOldWords"] == 0 for r in group)
        assert all(r["before"]["Capacity"] == 233 and r["before"]["Reserved"] == r["registers"] for r in group)
    changed = Counter()
    accepted = 0
    for earlier, fixed in zip(samples["tuples"], samples["integrated"]):
        assert earlier["before"] == fixed["before"] and earlier["result"] == fixed["result"]
        if fixed["result"] == "normal":
            assert earlier["duringCancel"] is fixed["duringCancel"] is None
            accepted += 1
            continue
        assert fixed["result"] == "killed"
        before = earlier["duringCancel"]
        after = fixed["duringCancel"]
        assert before["Collections"] == 1 and after["Collections"] == 0
        assert after == fixed["before"] == fixed["after"]
        key = (before["Capacity"] + before["Reserved"], after["Capacity"] + after["Reserved"])
        changed[key] += 1
    assert accepted == 6 and changed == {(612, 236): 13, (379, 236): 1, (609, 233): 1}
    return dict(normal=accepted, rejected=sum(changed.values()), capacityAndRegisters=[
        dict(before=a, after=b, cases=count) for (a, b), count in sorted(changed.items())])


def analyze(path):
    with ZipFile(path) as archive:
        listing = archive.namelist()
        assert len(listing) == len(set(listing)) == 7
        files = {k: archive.read(k) for k in listing}
    return dict(samples=compare(files), allocator=transitions(files),
                digests={k: sha256(data).hexdigest() for k, data in files.items()})


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O")
    print(json.dumps(analyze(HERE / "observations.zip"), indent=2))
