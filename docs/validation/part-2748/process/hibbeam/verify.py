"""Recompile the paired fixture and compare two unmodified OTP workers."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile

SOURCE = "57A05C86D70767C42B22902BEEA721C4AD6A345A472EDCCBCE1ADF9FF4300698"
IMAGE = "36BCEF968D603E4B39095F88B394586F281D2258ED96B9070E735F72E5DBBD8C"
OBSERVATIONS = "0A334E769E04EAAD38849158843FF46FF1E346F433FECE83BF210625BE879084"
PURGE = "7D9192785976528F9E66FE6EC09675B77B06973D022F984E3CD6DCE9AA98864C"
NAME = "hibernate_frames"


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def check(path, expected):
    actual = digest(path)
    if actual != expected:
        raise RuntimeError(f"{path.name} expected {expected}, received {actual}")
    return actual


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("oracle", type=Path)
    parser.add_argument("resources", type=Path)
    parser.add_argument("scratch", type=Path)
    args = parser.parse_args()
    out = Path(tempfile.mkdtemp(prefix="hibernate-frames-", dir=args.scratch.resolve()))
    print("Logs", out, flush=True)
    audit = {}
    for ext, expected in [("erl", SOURCE), ("beam", IMAGE)]:
        path = args.resources / f"{NAME}.{ext}"
        audit[path.name] = check(path, expected)
        if ext == "erl":
            (out / path.name).write_bytes(path.read_bytes())
    oracle = args.oracle.resolve() / "bin"
    script = Path(__file__).with_name("inspect.escript").resolve()
    audit[script.name] = digest(script)
    purge = script.with_name("purge.escript")
    audit[purge.name] = digest(purge)

    def execute(tag, schedulers, binary, *arguments):
        exe = oracle / (binary + (".exe" if os.name == "nt" else ""))
        env = dict(os.environ)
        for k in ("ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_LIBS", "ERLANG_HOME", "ERL_COMPILER_OPTIONS"):
            env.pop(k, None)
        env.update(ERL_CRASH_DUMP=str(out / f"{tag}.dump"), TEMP=str(out), TMP=str(out),
                   ERL_FLAGS=f"+S {schedulers}:{schedulers} +SDcpu 1:1 +SDio 1 +A 1 -kernel logger_level emergency")
        audit[exe.name] = digest(exe)
        with (out / f"{tag}.stdout").open("wb") as stdout, (out / f"{tag}.stderr").open("wb") as stderr:
            subprocess.run([exe, *arguments], cwd=out, env=env, timeout=60, check=True,
                           stdin=subprocess.DEVNULL, stdout=stdout, stderr=stderr)

    execute("compile", 1, "erlc", "+deterministic", f"{NAME}.erl")
    audit["rebuilt"] = check(out / f"{NAME}.beam", IMAGE)
    for schedulers in (1, 2):
        tag = f"otp{schedulers}"
        execute(tag, schedulers, "escript", script, ".", f"{tag}.etf")
        audit[tag] = check(out / f"{tag}.etf", OBSERVATIONS)
        tag = f"purge{schedulers}"
        execute(tag, schedulers, "escript", purge, ".", f"{tag}.etf")
        audit[tag] = check(out / f"{tag}.etf", PURGE)
    report = json.dumps(audit, indent=2)
    (out / "digests.json").write_text(report + "\n", encoding="utf-8")
    print(report)


if __name__ == "__main__":
    main()
