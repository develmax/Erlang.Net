"""Recheck arithmetic and its callers against a single prebuilt Erlang.Net output."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

from host import INLINE, PROJECT, controller

HERE = Path(__file__).resolve().parent
INTEGER = HERE / "integers"
REQUIRED = {"Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Otp.Stdlib.dll"}
BOTH = ("managed", "beam")
MANAGED = ("managed",)
MIXED = ("mixed",)
SUITE = ("seq_loop", "seq_2", "seq_2_e", "seq_3", "seq_3_e", "otp_7230")
CASES = {
    "identity": (INTEGER, "literal negative private dynamic", MANAGED),
    "arithmetic": (INTEGER, "add subtract multiply quotient remainder bit_and bit_or bit_xor", MANAGED),
    "ranges": (INTEGER, "small up down multiply negative positive_edge negative_edge same", BOTH),
    "fraction": (INTEGER, "aligned_zero aligned_value small_tail big_tail negative_tail different_width opposite_start", BOTH),
    "pair": (INTEGER, "first last repeat separate", MANAGED),
    "private": (INTEGER, "first last repeat separate", MANAGED),
    "division": (INTEGER, "quotient remainder lines_q lines_r uses_q uses_r separate", MANAGED),
    "sequence": (HERE, "up down step boundaries errors limit cancel", MIXED),
    "sites": (HERE / "sites", "calls sites", BOTH),
    "unreserved": (HERE / "sites", "calls sites", BOTH),
    "actors": (HERE / "actors", "fresh medium reserved", BOTH),
    "cold": (HERE / "actors", "fresh medium reserved", BOTH),
    "original": (HERE / "original", " ".join(SUITE), BOTH),
    "hibernate": (INLINE, "queued minimal tail last dynamic deep data both reload_tail reload_last", MIXED),
}
PROFILES = (*CASES, "types", "fconv", "tests", "paired-tests", "prior-tests")
NUMERIC = frozenset(name for name, definition in CASES.items() if definition[0] == INTEGER)
DEFAULT = tuple(name for name in CASES if name not in ("cold", "unreserved")) + ("types", "fconv")
PAIR_TESTS = [
    "runtime/beam/integer-pair-both-orders-and-independent-controls",
    "runtime/beam/integer-pair-errors-floats-and-portable-overrides",
    "runtime/beam/integer-pair-instruction-gc-last-calls-and-function-trace",
    "runtime/lists-sequence-uneven-steps-initial-and-final-ownership",
]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def save(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8", newline="\n")


def directories(values):
    result = {}
    for item in values:
        name, raw = item.split("=", 1)
        if name not in PROFILES or name in result:
            raise ValueError(item)
        result[name] = Path(raw).resolve(strict=True)
    return result


def receipts(name, path, library, output, env):
    if name == "types":
        evidence = read(path / "evidence.json")
        assert evidence["Erlang.Runtime.dll"] == digest(library / "Erlang.Runtime.dll")
        rows = (path / "projection.tsv").read_text().splitlines()
        assert len(rows) == 8670 and all(x.split("\t")[0] == x.split("\t")[3] for x in rows)
        assert evidence["projection.tsv"] == digest(path / "projection.tsv")
        return {"status": "equal", "rows": len(rows), "evidence": evidence}
    file = path / "matrix.json"
    data = read(file)
    if name == "fconv":
        assert [case["workers"] for case in data] == [1, 2]
        for case in data:
            for dll, expected in case["assemblies"].items():
                assert digest(library / dll) == expected, dll
            assert case["actualEtf"] == digest(path / "fixtures" / ("n%d.etf" % case["workers"]))
            assert case["oracleEtf"] == digest(path / "fixtures" / "oracle.etf")
            assert case["result"] == "ok n%d exact=565 errors=32" % case["workers"]
            assert case["proof"] == "ok n%d exact=565" % case["workers"]
        return {"status": "equal", "rowsPerRun": 565, "matrixDigest": digest(file)}
    source, expected, providers = CASES[name]
    assert [row.get("case", row.get("name")) for row in data["cases"]] == expected.split()
    assert data["program"] == digest(source / "Program.cs")
    if "project" in data:
        assert data["project"] == digest(PROJECT)
    if name in ("actors", "cold"):
        assert data["preload"] == (name == "actors")
    if "reserve" in data:
        assert data["reserve"] == (name == "sites")
    binaries = data.get("assemblies", data.get("runtime"))
    assert REQUIRED.issubset(binaries)
    for dll, expected in binaries.items():
        assert digest(library / dll) == expected, dll
    assert digest(controller(path, data) / "Probe.dll") == data["probe"]
    result = subprocess.run([sys.executable, INTEGER / "receipt.py", f"{name}={path}"],
                            env=env, capture_output=True)
    (output / f"{name}-receipt.stderr").write_bytes(result.stderr)
    assert result.returncode == 0, "Receipt verification failed"
    receipt = json.loads(result.stdout)[name]
    save(output / f"{name}-receipt.json", receipt)
    assert len(receipt["cases"]) == len(data["cases"])
    outcomes = {provider: {"complete": 0, "rows": 0, "different": [], "incomplete": []} for provider in providers}
    for case, providers_seen in receipt["cases"].items():
        assert set(providers_seen) == {"native", *providers}
        for provider in providers:
            check = providers_seen[provider]
            value = outcomes[provider]
            total = check.get("rows", 1)
            value["rows"] += total
            value["complete"] += check["completeRows"] if "rows" in check else int(check["passed"])
            value["unit"] = "worker rows" if "rows" in check else "cases"
            if check["passed"]:
                continue
            errors = (path / f"{provider}-{case}.stderr").read_text(errors="replace")
            disposition = "different" if check["termDigest"] and (
                check.get("different") or "OTP term differs." in errors or provider == "mixed") else "incomplete"
            value[disposition].append(case)
    status = "equal"
    if any(x["different"] for x in outcomes.values()):
        status = "different"
    if any(x["incomplete"] for x in outcomes.values()):
        status = "incomplete"
    return {"status": status, "providers": outcomes, "matrixDigest": digest(file)}


def check_tests(name, host, library, output, env):
    tests = list(read(INTEGER / "tests.json"))
    assert len(set(tests)) == len(tests) == 70
    if name in ("tests", "paired-tests"):
        tests.extend(PAIR_TESTS)
    if name == "paired-tests":
        tests.extend([
            "runtime/beam/integer-div-rem-pair-results-and-fragments",
            "runtime/beam/integer-div-rem-pair-errors-and-overrides",
            "runtime/beam/integer-div-rem-pair-lines-collection-saved-calls-trace",
        ])
    path = output / ("focused-" + name + ".json")
    command = [host, library / "Erlang.Tests.dll", "--report", path]
    for test in tests:
        command.extend(["--case", test])
    with (output / (name + ".log")).open("wb") as log:
        result = subprocess.run(command, env=env, stdout=log, stderr=subprocess.STDOUT)
    if not path.is_file():
        raise RuntimeError(f"Test host exited {result.returncode} without a focused report. See {name}.log.")
    rows = read(path)["Tests"]
    assert len(rows) == len(tests) and {row["Name"] for row in rows} == set(tests)
    failed = [row["Name"] for row in rows if row["Status"] != "Passed"]
    return {"status": "equal" if not failed and not result.returncode else "incomplete",
            "passed": len(tests) - len(failed), "failed": failed, "reportDigest": digest(path)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dotnet", type=Path)
    parser.add_argument("oracle", type=Path)
    parser.add_argument("assemblies", type=Path)
    parser.add_argument("--root", type=Path, default=Path.cwd())
    parser.add_argument("--otp", type=Path, help="Pinned OTP Git database for the original list suite.")
    parser.add_argument("--profiles", choices=PROFILES, nargs="+")
    parser.add_argument("--replay", action="append", default=[], metavar="profile=directory",
                        help="Reuse a checked probe binary and rerun both VMs with the supplied DLLs.")
    parser.add_argument("--inspect", action="append", default=[], metavar="profile=directory",
                        help="Verify retained outputs only. No Erlang or .NET application is run.")
    args = parser.parse_args()
    if not __debug__:
        raise SystemExit("Use Python without -O")
    replay = directories(args.replay)
    inspect = directories(args.inspect)
    profiles = args.profiles or list(inspect) or list(DEFAULT)
    if len(set(profiles)) != len(profiles):
        parser.error("Duplicate profile")
    if inspect and (replay or set(profiles) != set(inspect) or set(inspect) - set(CASES) - {"types", "fconv"}):
        parser.error("Inspection requires one retained directory per probe profile and no execution")
    if set(replay) - (set(CASES) & set(profiles)):
        parser.error("Replay must refer to a selected matrix profile")
    if not inspect and "original" in profiles and args.otp is None:
        parser.error("The original suite requires --otp")
    host, oracle, library = (p.resolve(strict=True) for p in (args.dotnet, args.oracle, args.assemblies))
    assert (oracle / "releases/29/OTP_VERSION").read_text().strip() == "29.2.1"
    base = args.root.resolve(strict=True) / "artifacts"
    base.mkdir(exist_ok=True)
    output = Path(tempfile.mkdtemp(prefix="arithmetic-replay-", dir=base))
    print("Evidence", output, flush=True)
    temp = output / "tmp"
    temp.mkdir()
    env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="1",
               TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp), PYTHONDONTWRITEBYTECODE="1",
               PYTHONUTF8="1", PYTHONIOENCODING="utf-8")
    observed = {p.name: digest(p) for p in sorted(library.glob("Erlang.*.dll"))}
    assert REQUIRED.issubset(observed)
    summary = {"mode": "inspect" if inspect else "execute", "assemblies": observed, "profiles": {}}
    shared = None
    for name in profiles:
        item = {"role": "diagnostic" if name in ("cold", "unreserved") else "comparison"}
        try:
            if name in ("tests", "paired-tests", "prior-tests"):
                item.update(check_tests(name, host, library, output, env))
            else:
                exit_code = None
                if inspect:
                    path = inspect[name]
                else:
                    script = HERE / "integrated-fconv.py" if name == "fconv" else (
                        HERE / "types" if name == "types" else CASES[name][0]) / "run.py"
                    item["script"] = digest(script)
                    engine = oracle / "bin" / ("escript.exe" if os.name == "nt" else "escript") if name == "fconv" else oracle
                    command = [sys.executable, script, host, engine]
                    if name == "original":
                        command.append(args.otp.resolve(strict=True))
                    command.extend([library, "--root", output])
                    if name in NUMERIC:
                        command.extend(["--profile", name])
                        if shared is not None and name not in replay:
                            command.extend(["--shared-host", shared])
                    if name in CASES and CASES[name][2] == MANAGED:
                        command.extend(["--backend", "managed"])
                    if name in ("original", "actors", "cold"):
                        for case in CASES[name][1].split():
                            command.extend(["--case", case])
                    if name == "sites":
                        command.append("--reserve")
                    if name == "cold":
                        command.append("--cold")
                    if name in replay:
                        command.extend(["--replay", replay[name]])
                    process = subprocess.run(command, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
                    exit_code = item["exitCode"] = process.returncode
                    (output / f"{name}.log").write_bytes(process.stdout)
                    folder = next(x[5:] for x in process.stdout.decode("utf-8").splitlines() if x.startswith("Logs "))
                    path = Path(folder).resolve(strict=True)
                    assert path.parent == output / "artifacts"
                    item["run"] = path.name
                item.update(receipts(name, path, library, output, env))
                if name in NUMERIC and shared is None and not inspect and name not in replay:
                    shared = path
                if exit_code is not None and (item["status"] == "equal") != (exit_code == 0):
                    raise ValueError("Runner and verified result disagree")
        except Exception as exc:
            item.update(status="incomplete", problem=f"{type(exc).__name__}: {exc}")
        summary["profiles"][name] = item
        save(output / "summary.json", summary)
        print(name, item["status"], item.get("problem", ""), flush=True)
    assert observed == {p.name: digest(p) for p in sorted(library.glob("Erlang.*.dll"))}
    statuses = {p["status"] for p in summary["profiles"].values()}
    return 2 if "incomplete" in statuses else 1 if "different" in statuses else 0


if __name__ == "__main__":
    raise SystemExit(main())
