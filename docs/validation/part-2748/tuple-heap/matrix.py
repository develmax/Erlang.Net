"""Compare observed OTP tuples and both releases, preserving exit timing."""
from collections import Counter
from pathlib import Path
from zipfile import ZipFile
import json

HERE = Path(__file__).resolve().parent
BATCHES = {
    f"{function}-{start}-{start + 41}": 1260
    for function in ("packed", "repeat") for start in (0, 42, 84)
}
BATCHES.update({f"{name}-spot": 420 for name in ("again", "filled", "snapshot", "shared", "nested", "released")})
SIZES = {"range": 6682, "tuple_limits": 660, **BATCHES}
TAGS = ("otp", "published", "candidate")
LATE = ("after_ready", "killed")


def decode(data):
    """Read only the small ETF subset emitted by the pinned worker oracles."""
    pos = 0

    def take(n):
        nonlocal pos
        assert 0 <= n <= len(data) - pos, (pos, n)
        pos += n
        return data[pos - n:pos]

    def uint(n):
        return int.from_bytes(take(n), "big")

    def term():
        kind = uint(1)
        if kind == 97:
            return uint(1)
        if kind == 98:
            return int.from_bytes(take(4), "big", signed=True)
        if kind == 119:
            return take(uint(1)).decode("utf8")
        if kind == 104:
            return tuple(term() for _ in range(uint(1)))
        if kind == 108:
            result = [term() for _ in range(uint(4))]
            assert uint(1) == 106
            return result
        if kind == 116:
            pairs = [(term(), term()) for _ in range(uint(4))]
            assert len(dict(pairs)) == len(pairs)
            return dict(pairs)
        raise ValueError((kind, pos))

    assert uint(1) == 131
    result = term()
    assert pos == len(data) and isinstance(result, list)
    return result


def keyed(data):
    cases = {}
    for row in decode(data):
        if len(row) == 6:
            function, argument, size, kill, options, result = row
            assert kill in ("true", "false")
            assert options == [
                "monitor", ("min_heap_size", 233),
                ("max_heap_size", {"size": size, "kill": kill, "error_logger": "false"}),
            ]
            key = (function, argument, size, kill)
        else:
            function, argument, result = row
            key = (function, argument)
        assert isinstance(function, str) and isinstance(argument, int) and argument >= 0
        if result in ("killed", ("after_ready", "killed")):
            assert len(key) == 4 and key[3] == "true"
        else:
            assert isinstance(result, tuple) and len(result) == 3
            assert all(isinstance(v, int) and v >= 0 for v in result)
            assert result[1] >= result[0]
        assert key not in cases
        cases[key] = result
    return cases


def differences(expected, observed):
    assert list(expected) == list(observed)
    counts = Counter()
    for case, otp in expected.items():
        actual = observed[case]
        if otp == actual:
            continue
        exit_otp = otp == "killed" or otp == LATE
        exit_actual = actual == "killed" or actual == LATE
        if exit_otp and exit_actual:
            reason = "lateExit" if actual == LATE else "earlyExit"
        elif exit_otp:
            reason = "missedKill"
        elif exit_actual:
            reason = "extraKill"
        elif actual[2] != otp[2]:
            reason = "stack"
        else:
            reason = "capacity"
        counts[reason] += 1
    return dict(sorted(counts.items()))


def compare(cases):
    expected = cases["otp"]
    old = differences(expected, cases["published"])
    new = differences(expected, cases["candidate"])
    assert not new, new
    return dict(workers=len(expected), published=old, candidate=new,
                killedBeforeReady=sum(value == "killed" for value in expected.values()),
                killedAfterReady=sum(value == LATE for value in expected.values()),
                split=sum(value not in ("killed", LATE) and value[0] != value[1] for value in expected.values()))


def join(parts):
    result = {tag: {} for tag in TAGS}
    for part in parts:
        for tag, cases in part.items():
            previous = result[tag]
            for key, value in cases.items():
                assert previous.setdefault(key, value) == value, (tag, key)
    return result


def summarize(here=HERE):
    data = {}
    expected = {f"{tag}/{label}.etf" for tag in TAGS for label in SIZES}
    with ZipFile(here / "observations.zip") as archive:
        assert len(archive.namelist()) == len(expected) and set(archive.namelist()) == expected
        for label, count in SIZES.items():
            part = {tag: keyed(archive.read(f"{tag}/{label}.etf")) for tag in TAGS}
            assert all(len(cases) == count for cases in part.values())
            if label == "range":
                assert all(len(key) == 2 for key in part["otp"])
            else:
                assert all(len(key) == 4 for key in part["otp"])
                if label in BATCHES:
                    assert {key[0] for key in part["otp"]} == {label.split("-")[0]}
            data[label] = part
    batches = join(data[label] for label in BATCHES)
    assert len(batches["otp"]) == 10080
    union = join((batches, data["tuple_limits"]))
    assert len(union["otp"]) == 10296
    report = {label: compare(part) for label, part in data.items()}
    summary = dict(groups=report, sweep=compare(batches), allLimits=compare(union))
    assert summary["allLimits"]["published"] == dict(capacity=3701, extraKill=192, lateExit=66, missedKill=449)
    assert report["range"]["published"] == dict(capacity=3514)
    summary.update(ordinaryAndLimited=16978, correctedRows=7922)
    assert sum(report["range"]["published"].values()) + sum(summary["allLimits"]["published"].values()) == 7922
    return summary


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O")
    result = summarize()
    assert result == json.loads((HERE / "matrix.json").read_bytes())
    print("OTP 29.2.1", result["ordinaryAndLimited"], "unique cases,", result["correctedRows"], "corrected.")
