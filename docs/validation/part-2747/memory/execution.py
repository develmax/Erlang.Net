"""Match exact cost and stack observations and replay both observed key layouts."""
from hashlib import sha256
from pathlib import Path
import re

here = Path(__file__).resolve().parent
fixed = [
    ("red", "red_case", 78, "run"),
    ("slice", "slice_cost", 136, "run"),
    ("gc", "gc_cost", 111, "run"),
    ("entry", "entry_roots", 51, "run"),
    ("exception", "exception_heap", 518, "run"),
    ("payload", "exception_values", 306, "run"),
    ("callbacks", "callback_roots", 16, "run"),
    ("receive", "receive_cost", 94, "run"),
    ("stack_contract", "stack_case", 7, "contract"),
]
workers = [name for _, name, _, _ in fixed] + ["spawn_cost"]


def require(condition, message):
    if not condition:
        raise ValueError(message)


def indices(rows):
    line, = [l for l in rows if re.fullmatch(r"indices \d+,\d+", l)]
    pair = [int(x) for x in line.split()[1].split(",")]
    require(len(set(pair)) == 2, "missing or duplicate atom ordinals")
    return pair


def layout(pair):
    return "same" if pair[0] % 8 == pair[1] % 8 else "distinct"


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def exercise(work, sources, escript, host, probe, run, compile_worker):
    records = {}

    def check(label, name, count, entry, d, allow_tags=False):
        beam, oracle = d / (name + ".beam"), d / (name + ".etf")
        code, output = run(d / (label + "-clr.log"), host, probe, beam, oracle, entry,
                           codes=(0, 1) if allow_tags else (0,))
        success = [l[8:] for l in output if l.startswith("matched ")]
        diff = [l[9:] for l in output if l.startswith("mismatch ")]
        require(len(success) + len(diff) == len(set(success + diff)) == count, label + " total")
        require((not diff and not code) or (allow_tags and code == 1 and diff == ["tags"] and
                output[-1] == "mismatches 1"), label + " mismatch")
        record = dict(rows=count, matched=len(success), differences=diff, oracle=digest(oracle), image=digest(beam))
        records[label] = record
        print(label, len(success), "/", count, "differences", diff, flush=True)
        return record, output

    for label, name, count, entry in fixed:
        run(work / (label + "-otp.log"), escript, here / (label + ".escript"), work)
        oracle = name + ".etf"
        require((work / oracle).read_bytes() == (sources / oracle).read_bytes(), label + " changed fixture")
        check(label, name, count, entry, work)
        if label == "receive":
            check("child", name, count, "sample", work)

    def spawn(d, label, keys=None):
        _, reference = run(d / "spawn-otp.log", escript, here / "spawn.escript", d)
        if keys is None:
            run(d / "spawn-fixed.log", escript, here / "spawn.escript", d, sources / "spawn_cost.etf")
        result, actual = check(label, "spawn_cost", 13, "run", d, allow_tags=keys is None)
        left, right = (indices(reference), indices(actual)) if keys is None else (keys, keys)
        cells = [l.split()[1:] for l in actual if l.startswith("heap ")]
        values = {key: [a, b] for key, a, b in cells}
        require(len(values) == len(cells) == 13, label + " heap rows")
        require(values["same"][0] != values["distinct"][0], label + " degenerate controls")
        require(values["tags"] == [values[layout(left)][0], values[layout(right)][1]], label + " key layout")
        result.update(otpKeys=left, clrKeys=right, tags=values["tags"])
        return result

    def stack(d, label, keys=None):
        _, reference = run(d / "stack-otp.log", escript, here / "stack.escript", d)
        _, actual = run(d / "stack-clr.log", host, probe, d, "stack")
        _, output = run(d / "compare.log", escript, here / "stack.escript", d, "compare")
        success = [l[6:] for l in output if l.startswith("match ")]
        diff = [l for l in output if l.startswith("mismatch ")]
        names = [s.split()[1] for s in diff]
        require(len(success) + len(diff) == len(set(success + names)) == 195, label + " cases")
        left, right = (indices(reference), indices(actual)) if keys is None else (keys, keys)
        require(left[1] == right[1], label + " predefined label changed")
        unequal = layout(left) != layout(right)
        modes = ["untouched", "true", "false"]
        allowed = ["{{{remote," + k + "},all},garbage_collection_info}" for k in modes] if unequal else []
        require(names == allowed, label + " unexplained differences " + str(names))
        cells = [l.split()[1:] for l in output if l.startswith("heap ")]
        require([row[0] for row in cells] == modes, label + " heap rows")
        require(all(same == "true" and (a != b) == unequal for k, a, b, same in cells),
                label + " heap contents")
        heap = [[int(row[p]) for row in cells] for p in (1, 2)]
        record = dict(rows=195, matched=len(success), differences=diff, heap=heap, otpKeys=left, clrKeys=right,
                      image=digest(d / "stack_case.beam"), cases=digest(d / "cases.etf"))
        records[label] = record
        print(label, len(success), "/ 195 differences", names, flush=True)
        return record

    for stem, label, profile, field in [("stack_case", "stack", stack, "heap"),
                                        ("spawn_cost", "spawn", spawn, "tags")]:
        raw = profile(work, label)
        for i, side in enumerate(["otp", "clr"]):
            keys = raw[side + "Keys"]
            tag = label + "-" + side + "-ordinals"
            d = work / tag
            d.mkdir()
            source = (sources / (stem + ".erl")).read_text(encoding="utf-8")
            if stem == "stack_case":
                # Keep the predefined label so the selector still observes it.
                source, n = re.subn(r"\bkey\b", str(keys[0]), source)
                require(n == 6, tag + " key replacement")
            else:
                for old, new in zip(["key", "'$process_label'"], keys):
                    literal = "put(" + old + ","
                    require(source.count(literal) == 1, tag + " replacement " + literal)
                    source = source.replace(literal, "put(" + str(new) + ",")
            path = d / (stem + ".erl")
            path.write_bytes(source.encode())
            compile_worker(path, d)
            twin = profile(d, tag, keys)
            require(raw[field][i] == twin[field][0] == twin[field][1], tag + " replay")
            if stem == "spawn_cost" and i == 0:
                require(twin["oracle"] == raw["oracle"], tag + " full OTP reply")
            if stem == "stack_case":
                require(twin["cases"] == raw["cases"], tag + " changed case set")
    return records
