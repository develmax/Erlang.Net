"""Rebuild the OTP reference or run isolated C# probes against one release directory."""
import argparse
from hashlib import sha256
import os
from pathlib import Path
import shutil
import subprocess

HERE = Path(__file__).resolve().parent
STORAGE = ("process_full", "process_extension", "pressure_full", "pressure_extension", "exact", "prior_old",
           "empty", "absorb", "low", "request", "multi", "partial", "partial_copy", "move", "full", "borrow", "old")
TRIM = tuple(f"{kind}_{check}" for kind in ("absorb", "shrink", "shared")
             for check in ("copy", "borrow", "pin_header", "pin_view", "numeric", "pin_ref", "reference"))
TRIM += ("shared_strict",)
NAMES = ("storage", "trim", "ordinary", "limits", "identity")


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def invoke(argv, cwd, log, env, timeout=600, allowed=(0,)):
    with log.open("xb") as stream:
        result = subprocess.run(argv, cwd=cwd, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=timeout)
    if result.returncode not in allowed:
        raise RuntimeError(f"exit {result.returncode}, see {log}")
    return result.returncode


def build(sdk, release, output, env, name):
    folder = output / name
    folder.mkdir()
    shutil.copyfile(HERE / "probes" / name / "Program.cs", folder / "Program.cs")
    shutil.copyfile(HERE / "probes/Probe.csproj.in", folder / "Probe.csproj")
    for suffix in ("props", "targets"):
        (folder / f"Directory.Build.{suffix}").write_text("<Project />\n", encoding="utf-8")
    (folder / "NuGet.Config").write_text(
        "<configuration><packageSources><clear /></packageSources></configuration>\n", encoding="utf-8")
    invoke([sdk, "build", "Probe.csproj", "-c", "Release", "-m:1", "-warnaserror",
            "-p:UseSharedCompilation=false", "-p:NuGetAudit=false", f"-p:RuntimeAssemblies={release}",
            "-o", "bin/replay"], folder, folder / "build.log", env)
    binaries = folder / "bin/replay"
    observed = {f.name: digest(f) for f in binaries.glob("Erlang.*.dll")}
    assert {"Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll"} <= observed.keys()
    assert all(digest(release / name) == value for name, value in observed.items())
    return binaries / "Probe.dll"


def environment(sdk, out):
    temp = out / "tmp"
    temp.mkdir()
    env = dict(os.environ, DOTNET_ROOT=str(sdk.parent), DOTNET_PROCESSOR_COUNT="2", DOTNET_NOLOGO="1",
               DOTNET_CLI_TELEMETRY_OPTOUT="1", TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
    env["PATH"] = str(sdk.parent) + os.pathsep + env["PATH"]
    env.pop("TUPLE_ALLOCATION_PROFILE", None)
    return env


def controls(sdk, dlls, out, env):
    for name, args in (("storage", STORAGE), ("trim", TRIM)):
        count = len(args) * 2
        log = out / f"{name}.log"
        invoke([sdk, dlls[name], *args], out, log, env)
        lines = log.read_text(encoding="utf-8-sig").splitlines()
        assert lines[-1] == f"SUMMARY {count}/{count} cleared every span"
        assert all("FAILED" not in line for line in lines)
        if name == "storage":
            pressure = [line for line in lines if line.startswith(("process_", "pressure_"))]
            assert len(pressure) == 8
            for line in pressure:
                assert " after130=376 free=86 " in line
                assert " after80=376 " in line or " after82=376 " in line
                length = "80" if line.startswith("process_") else "82"
                expected = line.startswith(("process_extension ", "pressure_extension "))
                assert f" Fragment{length}={expected} " in line
        print(name, count, flush=True)


def fixture_set(root, out):
    beam = root / "tests/Erlang.Tests/Resources/Beam"
    for name in ("tuple_heap", "tuple_alias", "apply_tail_stack"):
        shutil.copyfile(beam / f"{name}.erl", out / f"{name}.erl")
    return beam


def regenerate(bin_dir, root, out, env):
    from matrix import BATCHES
    from zipfile import ZipFile

    beam = fixture_set(root, out)
    suffix = ".exe" if os.name == "nt" else ""
    erlc = bin_dir / ("erlc" + suffix)
    escript = bin_dir / ("escript" + suffix)
    env = dict(env, ERL_FLAGS="+S 2:2 +SDcpu 1 +SDio 1")
    invoke([erlc, "+deterministic", "tuple_heap.erl", "tuple_alias.erl"], out, out / "build.log", env)

    def capture(label, script, *args):
        invoke([escript, HERE / "oracle" / f"{script}.escript", *args], out, out / f"{label}.log", env)

    capture("stack", "stack", out)
    for name in ("tuple_heap", "tuple_alias", "apply_tail_stack"):
        assert digest(out / f"{name}.beam") == digest(beam / f"{name}.beam"), name
    assert digest(out / "otp.etf") == digest(beam / "apply_tail_stack.etf")
    capture("identity", "identity", out)
    assert "21 cases pass" in (out / "identity.log").read_text()
    capture("smoke", "ordinary", out, out / "smoke.etf", "smoke")
    assert digest(out / "smoke.etf") == digest(beam / "tuple_heap.etf")
    capture("range", "ordinary", out, out / "range.etf", "range")
    capture("tuple_limits", "limits", out, out / "tuple_limits.etf")
    assert digest(out / "tuple_limits.etf") == digest(beam / "tuple_limits.etf")
    with ZipFile(HERE / "observations.zip") as evidence:
        for label in BATCHES:
            parts = label.split("-")
            if parts[1] == "spot":
                script, start, end = "spot", "0", "0"
            else:
                script, start, end = "sweep", parts[1], parts[2]
            capture(label, script, out, out / f"{label}.etf", parts[0], start, end)
        for label in ("range", "tuple_limits", *BATCHES):
            assert (out / f"{label}.etf").read_bytes() == evidence.read(f"otp/{label}.etf"), label
    print("Verified deterministic OTP images and all reference ETF files.", flush=True)


def replay_matrix(sdk, root, out, dlls, env, tag):
    from matrix import keyed, SIZES
    from zipfile import ZipFile

    beam = root / "tests/Erlang.Tests/Resources/Beam"
    for file in ("tuple_heap.beam", "tuple_alias.beam"):
        shutil.copyfile(beam / file, out / file)
    debug = root / "tests/Erlang.Tests/Fixtures/DebugSame420/erts_debug.beam"
    shutil.copyfile(debug, out / debug.name)
    env = dict(env, PATH="")
    alias = out / "identity.log"
    status = invoke([sdk, dlls["identity"], out, "direct", "dynamic", "list"], out, alias, env, allowed=(0, 1))
    lines = alias.read_text().splitlines()
    if tag == "candidate":
        assert status == 0 and len(lines) == 21 and all(" OK " in line for line in lines)
    else:
        assert status == 1 and len(lines) == 3
        assert all(f"{kind} 4 failed " in line and "badmatch,false" in line
                   for kind, line in zip(("direct", "dynamic", "list"), lines))
    with ZipFile(HERE / "observations.zip") as evidence:
        for label, size in SIZES.items():
            (out / f"{label}.etf").write_bytes(evidence.read(f"otp/{label}.etf"))
            observed = out / f"actual-{label}.etf"
            kind = "ordinary" if label == "range" else "limits"
            output = observed.stem if label == "range" else str(observed)
            status = invoke([sdk, dlls[kind], out, label, output], out, out / f"{label}.log", env,
                            timeout=900, allowed=(0, 1))
            actual = keyed(observed.read_bytes())
            retained = keyed(evidence.read(f"{tag}/{label}.etf"))
            assert len(actual) == size and list(actual.items()) == list(retained.items()), label
            assert (status == 0) == (actual == keyed(evidence.read(f"otp/{label}.etf")))
            print(tag, label, size, flush=True)


def main():
    if not __debug__:
        raise SystemExit("Run without -O")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("otp", "published", "candidate", "controls"))
    parser.add_argument("output", type=Path)
    parser.add_argument("--sdk", type=Path)
    parser.add_argument("--release", type=Path)
    parser.add_argument("--otp-bin", type=Path)
    parser.add_argument("--root", type=Path, default=HERE.parents[3])
    args = parser.parse_args()
    out = args.output.resolve()
    out.mkdir(parents=True)
    root = args.root.resolve()
    if args.mode == "otp":
        if args.otp_bin is None:
            parser.error("supply the OTP 29.2.1 bin directory with --otp-bin")
        regenerate(args.otp_bin.resolve(), root, out, os.environ)
        return
    if not args.sdk or not args.release:
        parser.error("supply --sdk and --release")
    sdk = args.sdk.resolve()
    env = environment(sdk, out)
    names = NAMES if args.mode == "candidate" else NAMES[:2] if args.mode == "controls" else NAMES[2:]
    dlls = {name: build(sdk, args.release.resolve(), out, env, name) for name in names}
    if args.mode in ("candidate", "controls"):
        controls(sdk, dlls, out, env)
    if args.mode != "controls":
        replay_matrix(sdk, root, out, dlls, env, args.mode)


if __name__ == "__main__":
    main()
