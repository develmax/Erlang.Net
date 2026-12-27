"""Run the OTP and CLR process-memory workers against one rebuilt test output."""
from hashlib import sha256
from pathlib import Path
import json
import os
import re
import subprocess
import sys

sys.dont_write_bytecode = True
from execution import exercise, workers

if len(sys.argv) != 5:
    raise SystemExit("run.py RELEASE_DIRECTORY DOTNET ESCRIPT NEW_OUTPUT_DIRECTORY")
release, host, escript, work = [Path(x).resolve() for x in sys.argv[1:]]
here = Path(__file__).resolve().parent
root = here.parents[3]
sources = root / "tests/Erlang.Tests/Resources/Beam"
work.mkdir(exist_ok=False, parents=True)
env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_PROCESSOR_COUNT="2",
           PATH=str(host.parent) + os.pathsep + os.environ["PATH"], DOTNET_NOLOGO="true")


def require(value, message):
    if not value:
        raise ValueError(message)


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def assemblies():
    return {p.name: digest(p) for p in sorted(release.glob("*.dll"))}


def run(log, *command, codes=(0,)):
    with log.open("wb") as stream:
        result = subprocess.run(command, env=env, cwd=root, stdout=stream, stderr=subprocess.STDOUT, timeout=300)
    require(result.returncode in codes, "Failure in " + str(log))
    return result.returncode, log.read_text(encoding="utf-8-sig", errors="replace").splitlines()


def compile_worker(source, directory):
    run(directory / (source.stem + "-compile.log"), escript.with_name("erlc.exe"), "+deterministic",
        "-o", directory, source)
    return directory / (source.stem + ".beam")


def text_profile(label, name, count, *args):
    _, reference = run(work / (label + "-otp.txt"), escript, here / (label + ".escript"), work)
    _, candidate = run(work / (label + "-clr.txt"), host, probe, work / (name + ".beam"), *args)
    require(len(reference) == count and len(candidate) == count, label + " total")
    for number, (a, b) in enumerate(zip(reference, candidate)):
        require(a == b, f"{label} row {number}, OTP {a}, CLR {b}")
    normalized = ("\n".join(reference) + "\n").encode("ascii")
    if label == "snapshot":
        require(normalized == (sources / "snapshot_case.txt").read_bytes().replace(b"\r\n", b"\n"),
                "catalog snapshot changed")
    profiles[label] = dict(rows=count, normalizedSha256=sha256(normalized).hexdigest())
    print(label, count, "matched", flush=True)


def indices(lines):
    row, = [l for l in lines if re.fullmatch(r"indices \d+(,\d+){5}", l)]
    return [int(x) for x in row.split()[1].split(",")]


def term_profile(label, name, directory, keys, natural=False):
    file = directory / (name + ".etf")
    oracle = "magic_buckets" if name == "magic_case" else label
    _, reference = run(directory / (label + "-otp.log"), escript, here / (oracle + ".escript"), directory, file)
    code, candidate = run(directory / (label + "-clr.log"), host, probe, directory / (name + ".beam"), file,
                          codes=(0, 1) if natural else (0,))
    matched = [s.split()[1] for s in candidate if s.startswith("matched ")]
    differences = [s.split()[1] for s in candidate if s.startswith("mismatch ")]
    require(sorted(matched + differences) == sorted(keys) and (not code) == (not differences), label + " cases")
    if differences:
        require(natural and differences == ["all"] and candidate[-1] == "mismatches 1", label + " mismatch")
    record = dict(matched=matched, differences=differences, oracleSha256=digest(file),
                  beamSha256=digest(directory / (name + ".beam")))
    if name == "magic_case":
        require((directory / (name + ".etf.fixed")).read_bytes() == (sources / "magic_case.etf").read_bytes(),
                "fixed magic reference cases")
        record["clrAll"], = [s[4:] for s in candidate if s.startswith("all ") and
                             s.startswith(("all {", "all ["))]
        if natural:
            record.update(otpIndices=indices(reference), clrIndices=indices(candidate))
    else:
        require(file.read_bytes() == (sources / (name + ".etf")).read_bytes(), label + " fixed oracle")
    profiles[label] = record
    print(label, len(matched), "matched, direct differences", differences, flush=True)
    return record


def numeric(label, numbers):
    directory = work / label
    directory.mkdir()
    text = (sources / "magic_case.erl").read_text(encoding="utf-8")
    require(len(set(numbers)) == 6, label + " duplicate keys")
    for i, n in enumerate(numbers):
        old = "put(" + chr(97 + i) + ","
        require(text.count(old) == 1, old)
        text = text.replace(old, "put(" + str(n) + ",")
    source = directory / "magic_case.erl"
    source.write_bytes(text.encode("utf-8"))
    compile_worker(source, directory)
    result = term_profile(label, "magic_case", directory, magic_keys)
    result["keys"] = numbers
    return result


before = assemblies()
require("Erlang.Runtime.dll" in before and "Erlang.Tests.dll" in before, "missing Release output")
version = (escript.parents[1] / "releases/29/OTP_VERSION").read_text().strip()
require(version == "29.2.1", version)
profiles = {}
fixtures = {}
for name in ["memory_case", "snapshot_case", "dictionary_case", "info_identity", "magic_case", *workers]:
    source = sources / (name + ".erl")
    image = compile_worker(source, work)
    require(image.read_bytes() == source.with_suffix(".beam").read_bytes(), "stale " + name)
    fixtures[name] = dict(source=digest(source), image=digest(image))
run(work / "build.log", host, "build", here / "beam/BeamProbe.csproj", "-c", "Release", "-m:1",
    "-p:NuGetAudit=false", "-p:ReleaseDirectory=" + str(release), "--artifacts-path", work / "build")
probe = work / "build/bin/BeamProbe/release/BeamProbe.dll"
for assembly, checksum in before.items():
    local = probe.parent / assembly
    if local.exists():
        require(digest(local) == checksum, "probe shadowed " + assembly)

text_profile("memory", "memory_case", 86)
text_profile("dict", "memory_case", 304, "detailed")
text_profile("snapshot", "snapshot_case", 180, "snapshot")
term_profile("entries", "dictionary_case", work, "small reverse collision lists tuple large binary mixed".split())
term_profile("identity", "info_identity", work, ["local", "remote"])
magic_keys = "invalid atomics counter concurrent single multi large all remote".split()
natural = term_profile("atoms", "magic_case", work, magic_keys, natural=True)
for name, numbers in {"plain": [1, 2, 3, 4, 5, 6], "one": [1, 9, 3, 4, 5, 6],
                      "two": [1, 9, 3, 11, 5, 6], "three": [1, 9, 3, 11, 5, 13]}.items():
    numeric(name, numbers)

# The initial dictionary has eight buckets. Runtime atom ordinals can
# differ even across independent starts of the same OTP installation.
# Check every row at both actual layouts and retain the raw comparison.
otp_twin = numeric("otp-ordinals", natural["otpIndices"])
clr_twin = numeric("clr-ordinals", natural["clrIndices"])
require(natural["oracleSha256"] == otp_twin["oracleSha256"], "OTP atom order is not explained by ordinal keys")
require(natural["clrAll"] == clr_twin["clrAll"], "CLR atom order is not explained by ordinal keys")
if natural["differences"]:
    require([i % 8 for i in natural["otpIndices"]] != [i % 8 for i in natural["clrIndices"]] and
            otp_twin["oracleSha256"] != clr_twin["oracleSha256"], "unexplained magic reference mismatch")
profiles["execution"] = exercise(work, sources, escript, host, probe, run, compile_worker)
require(assemblies() == before, "changed Release assemblies")
result = dict(otp=version, fixtures=fixtures, release=before, probe=digest(probe), profiles=profiles)
(work / "results.json").write_bytes((json.dumps(result, indent=2) + "\n").encode())
print("Completed, see results.json for the unmodified atom-key comparison.")
