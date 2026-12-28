"""Run individual memory controls against the exact product assemblies of a Release catalog."""
from pathlib import Path
from hashlib import sha256
import ast
import json
import os
import shutil
import subprocess
import sys

controls = """
sourceLocation146 hostCopy827 functionUnique212 controlRoots826 capacity273
literal800 lifetime801 empty803 binary805 tokenMutable550 tokenLiteral814
trace817 prefix817 priority817 onheap817 sourceLiteral819 suspensionRoot821
nativeBinaryInfo822 binaryOwner823
""".split()
root = Path(__file__).resolve().parents[4]
sdk, release, out, otp = (Path(x).resolve() for x in sys.argv[1:])
out.mkdir(exist_ok=False, parents=True)
env = dict(os.environ, DOTNET_ROOT=str(sdk.parent), DOTNET_PROCESSOR_COUNT="2",
           PATH=str(sdk.parent) + os.pathsep + os.environ["PATH"])


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def register_cases():
    # Reuse the observation project's actual assembler flags and worker
    # expression. Keep all outputs inside this new directory.
    project = root / "tests/Runtime/Erlang.NativeGc.Observations"
    generator = root / "tools/Runtime/Erlang.NativeGc825Observations/collect.py"
    version = (otp / "releases/29/OTP_VERSION").read_text().strip()
    if version != "29.2.1":
        raise ValueError(version)
    tree = ast.parse(generator.read_bytes())
    value, = [n.value for n in ast.walk(tree) if isinstance(n, ast.Assign)
              and any(isinstance(t, ast.Name) and t.id == "capacity_expression" for t in n.targets)]
    folder = out / "capacity"
    folder.mkdir()
    for item in (project / "Resources/RegisterCapacity273").glob("register_capacity273_*"):
        if item.suffix in {".erl", ".S"}:
            shutil.copyfile(item, folder / item.name)
    with (out / "capacity-otp.log").open("wb") as log:
        subprocess.run([otp / "bin/erl.exe", "+S", "2:2", "+A", "1", "-noshell", "-noinput",
                        "-eval", ast.literal_eval(value)], env=env, cwd=folder, check=True,
                       stdout=log, stderr=subprocess.STDOUT, timeout=60)
    images = sorted(folder.glob("*.beam"))
    if len(images) != 4:
        raise ValueError("missing capacity images")
    env["ERLANG_REGISTER_CAPACITY273_FIXTURES"] = str(folder)
    return dict(otp=version, generator=digest(generator), original=digest(folder / "original.etf"),
                images={b.name: digest(b) for b in images})


def run(label, *args):
    log = out / (label + ".log")
    with log.open("wb") as stream:
        result = subprocess.run([sdk, *args], cwd=root, env=env, stdout=stream, stderr=subprocess.STDOUT,
                                timeout=900 if label == "build" else 180)
    return result.returncode == 0 and (label == "build" or log.read_bytes().splitlines()[-1] == b"PASS " + label.encode())


capacity = register_cases()
if not run("build", "build", "tests/Runtime/Erlang.NativeGc.Observations", "-m:1", "-c", "Release",
           "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", "--artifacts-path", out / "build",
           "-o", out / "output"):
    raise RuntimeError("Memory control build failed")
folder = out / "output"
pinned = {}
for item in sorted(folder.glob("Erlang.*.dll")):
    current = release / item.name
    # The executable and NativeGc.TestSupport both use friend identities
    # for internal access. The catalog has different tests with those names.
    if item.name not in {"Erlang.Tests.dll", "Erlang.NifNativeBackend.dll"} and current.is_file():
        pinned[item.name] = digest(current)
        if digest(item) != pinned[item.name]:
            shutil.copyfile(current, item)
        if digest(item) != pinned[item.name]:
            raise ValueError(item)
if not {"Erlang.Runtime.dll", "Erlang.Runtime.Beam.dll", "Erlang.Terms.dll"} <= pinned.keys():
    raise ValueError("missing product DLL")
driver = folder / "Erlang.Tests.dll"
results = dict(capacity=capacity, driver=digest(driver), support=digest(folder / "Erlang.NifNativeBackend.dll"),
               release=pinned, status={})
for check in controls:
    passed = run(check, driver, check)
    print(check, passed, flush=True)
    results["status"][check] = passed
if any(digest(release / k) != v or digest(folder / k) != v for k, v in pinned.items()):
    raise ValueError("assembly changed")
(out / "results.json").write_bytes((json.dumps(results, indent=2) + "\n").encode())
if not all(results["status"].values()):
    raise RuntimeError("Memory control failure")
