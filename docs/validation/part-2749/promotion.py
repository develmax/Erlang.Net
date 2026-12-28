"""Run the same exported worker and record the full process_info sample for each release."""
import argparse
import json
from pathlib import Path
import shutil
import sys

HERE = Path(__file__).resolve().parent


def run(root, sdk, release, out, peak):
    from replay import digest, environment, invoke

    out.mkdir(parents=True)
    env = environment(sdk, out)
    beam = root / "tests/Erlang.Tests/Resources/Beam"
    template = root / "docs/validation/part-2748/tuple-heap/probes/Probe.csproj.in"
    folder = HERE / "peak" if peak else HERE
    shutil.copyfile(folder / "Program.cs", out / "Program.cs")
    shutil.copyfile(HERE / "PromotionNames.cs", out / "PromotionNames.cs")
    project = template.read_text(encoding="utf-8").replace(
        '<Compile Include="Program.cs" />', '<Compile Include="Program.cs;PromotionNames.cs" />')
    if peak:
        # The allocator observer needs the same internal access as the permanent test.
        project = project.replace("<OutputType>", "<AssemblyName>Erlang.Tests</AssemblyName><OutputType>")
    (out / "Probe.csproj").write_text(project, encoding="utf-8")
    for kind in ("props", "targets"):
        (out / f"Directory.Build.{kind}").write_text("<Project />\n", encoding="utf-8")
    (out / "NuGet.Config").write_text(
        "<configuration><packageSources><clear /></packageSources></configuration>\n", encoding="utf-8")
    invoke([sdk, "build", "Probe.csproj", "-c", "Release", "-m:1", "-warnaserror",
            "-p:UseSharedCompilation=false", "-p:NuGetAudit=false", f"-p:RuntimeAssemblies={release}",
            "-o", "bin/sample"], out, out / "build.log", env)
    binaries = out / "bin/sample"
    hashes = {f.name: digest(f) for f in sorted(binaries.glob("Erlang.*.dll")) if f.name != "Erlang.Tests.dll"}
    assert len(hashes) == 7 and all(digest(release / k) == h for k, h in hashes.items())
    if peak:
        invoke([sdk, "exec", "--fx-version", "10.0.11", binaries / "Erlang.Tests.dll", out / "allocator.json"],
               out, out / "result.log", dict(env, PATH=""))
        rows = json.loads((out / "allocator.json").read_bytes())
        assert len(rows) == 21 and all(r["retiredOldWords"] == 0 for r in rows)
        print("Observed 21 allocator transitions", flush=True)
        return 0
    status = invoke([sdk, "exec", "--fx-version", "10.0.11", binaries / "Probe.dll", beam, out / "actual.etf"],
                    out, out / "result.log", dict(env, PATH=""), allowed=(0, 1))
    packet = out / "actual.etf"
    assert packet.is_file()
    summary = (out / "result.log").read_text().strip().splitlines()[-1]
    assert summary.startswith("rows=420 mismatches=")
    assert (summary == "rows=420 mismatches=0") == (status == 0)
    report = dict(assemblies=hashes, packet=digest(packet), exit=status, summary=summary)
    (out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(summary, flush=True)
    return status


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--root", type=Path, default=HERE.parents[2])
    parser.add_argument("--sdk", type=Path, required=True)
    parser.add_argument("--release", type=Path, required=True)
    parser.add_argument("--peak", action="store_true")
    args = parser.parse_args()
    root = args.root.resolve()
    sys.path.insert(0, str(root / "docs/validation/part-2748/tuple-heap"))
    sys.exit(run(root, args.sdk.resolve(), args.release.resolve(), args.output.resolve(), args.peak))
