"""Build a release in a clean disposable checkout. No credentials or publication."""
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from contextlib import contextmanager
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
INTEGRATION = ROOT / "src/Integration"
OUT = ROOT / "artifacts/delivery"
FEED = OUT / "nuget"


def version_of(tag):
    if not re.fullmatch(r"v(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}", tag):
        raise ValueError("Expected vMAJOR.MINOR.PATCH")
    if max(map(int, tag[1:].split("."))) > 65534:
        raise ValueError("Version outside assembly range")
    return tag[1:]


def run(*args, cwd=ROOT):
    subprocess.run(args, cwd=cwd, check=True)


@contextmanager
def stamped(version):
    # Preserve the BOM, newlines and developer defaults even after a failed build.
    files = [
        INTEGRATION / "Erlang.Net.Sdk/Sdk/Sdk.targets",
        INTEGRATION / "Erlang.Net.VSCode/package.json",
        INTEGRATION / "Erlang.Net.VSCode/Pack.proj",
        ROOT / "tools/Build/Erlang.Otp.Sdk/OtpPackages.cs",
        ROOT / "tools/Build/Erlang.Otp.Sdk/Sdk.targets",
        *INTEGRATION.glob("*/extension.vsixmanifest"),
        *(INTEGRATION / "Erlang.Net.Templates/content").glob("*/*.erlproj"),
    ]
    originals = {path: path.read_bytes() for path in files}
    try:
        for path, data in originals.items():
            if b"0.1.0" not in data:
                raise ValueError(f"Review release placeholder in {path}")
            path.write_bytes(data.replace(b"0.1.0", version.encode()))
        yield
    finally:
        for path, data in originals.items():
            path.write_bytes(data)


def package_metadata(path):
    with ZipFile(path) as package:
        spec, = [x for x in package.namelist() if x.endswith(".nuspec")]
        meta = ET.fromstring(package.read(spec)).find("{*}metadata")
        return meta.findtext("{*}id"), meta.findtext("{*}version"), {
            item.get("id"): item.get("version") for item in meta.iterfind(".//{*}dependency")
        }


def verify_feed(version):
    packages = {}
    for path in sorted(FEED.glob("*.nupkg")):
        name, actual, dependencies = package_metadata(path)
        if actual != version or path.name != f"{name}.{version}.nupkg" or name in packages:
            raise ValueError(f"Wrong or duplicate package {path}")
        packages[name] = dependencies
    expected = {
        "Erlang.Analysis",
        "Erlang.Build.Tasks",
        "Erlang.Net.Beam.Format",
        "Erlang.Net.CSharp",
        "Erlang.Net.Compiler",
        "Erlang.Net.Hybrid",
        "Erlang.Net.Runtime",
        "Erlang.Net.Runtime.Beam",
        "Erlang.Net.Runtime.Clr",
        "Erlang.Net.Runtime.Core",
        "Erlang.Net.Sdk",
        "Erlang.Net.Serialization",
        "Erlang.Net.Templates",
        "Erlang.Net.Terms",
        "Erlang.Net.Tool",
        "Erlang.Otp.Behaviours",
        "Erlang.Otp.Kernel.Managed",
        "Erlang.Otp.Stdlib.Managed",
    }
    expected.update(p.stem for p in (ROOT / "src/Otp/Original").glob("*/*/*.csproj"))
    if missing := expected - packages.keys():
        raise ValueError(f"Missing packages {sorted(missing)}")
    for name, deps in packages.items():
        for dep, requirement in deps.items():
            if dep.startswith("Erlang.") and (dep not in packages or
                    requirement.split(",")[0].strip("[] ") != version):
                raise ValueError(f"{name} requires {dep} {requirement}")
    (OUT / "packages.json").write_text(json.dumps(packages, indent=2), encoding="utf8")


def check_vsix(path, version, code):
    with ZipFile(path) as archive:
        manifest = ET.fromstring(archive.read("extension.vsixmanifest"))
        identity = manifest.find(".//{*}Identity")
        if identity.get("Version") != version:
            raise ValueError(f"VSIX identity mismatch in {path}")
        prefix = "extension/" if code else ""
        archive.getinfo(prefix + "server/Erlang.LanguageServer.dll")
        if code and json.loads(archive.read("extension/package.json"))["version"] != version:
            raise ValueError("Incorrect Code extension version")
        if not code:
            archive.getinfo("Erlang.Net.VisualStudio.dll")
            for kind in ("console", "lib", "test"):
                archive.getinfo(f"ProjectTemplates/Erlang/{kind}.zip")


def consume(version):
    # Resolve from a new folder with no ancestor project settings or global package cache.
    with tempfile.TemporaryDirectory() as folder:
        work = Path(folder)
        for sample in ("SdkOrders", "SdkPricing"):
            source = ROOT / "examples" / sample
            shutil.copytree(source / "src", work / sample / "src")
            for project in source.glob("*.erlproj"):
                (work / sample / project.name).write_bytes(
                    project.read_bytes().replace(b"0.1.0", version.encode()))
        config = ET.fromstring("<configuration><packageSources><clear/></packageSources></configuration>")
        ET.SubElement(config[0], "add", key="release", value=str(FEED))
        ET.ElementTree(config).write(work / "NuGet.Config")
        # Windows can keep task DLLs mapped after publish. Keep the fresh cache
        # in the disposable checkout outside the temporary consumer and release assets.
        cache = OUT.parent / "delivery-consumer-cache"
        cache.mkdir()
        env = dict(os.environ, NUGET_PACKAGES=str(cache), MSBUILDDISABLENODEREUSE="1")
        subprocess.run(["dotnet", "publish", "SdkOrders/Orders.erlproj", "--disable-build-servers", "-c", "Release",
                        "-m:1", "-p:ErlangBackend=Both", "-o", "out"], cwd=work, env=env, check=True)
        for backend in ("clr", "beam"):
            result = subprocess.check_output(
                ["dotnet", "out/Orders.dll", "--erlang-backend=" + backend, "customer"],
                cwd=work, env=env, text=True)
            if result.strip() != "42":
                raise ValueError(f"Orders {backend}: {result}")
            print(f"PASS Orders {backend}: 42", flush=True)


def build(version, run_examples=True):
    FEED.mkdir(parents=True)
    props = ["-p:Version=" + version, "-p:PackageVersion=" + version, "-m:1"]
    with stamped(version):
        run("dotnet", "build", "Erlang.Net.slnx", "-c", "Release", *props)
        run("dotnet", "msbuild", "tools/Build/PackErlang.proj",
            "-p:PackageOutputPath=" + str(FEED), *props)
        verify_feed(version)
        for name in ("VSCode", "VisualStudio"):
            staging = OUT.parent / ("delivery-" + name)
            staging.mkdir()
            extra = []
            if name == "VisualStudio" and os.getenv("VS_ROOT"):
                extra.append("-p:VsRoot=" + os.environ["VS_ROOT"])
            run("dotnet", "msbuild", INTEGRATION / ("Erlang.Net." + name) / "Pack.proj",
                "-p:Destination=" + str(staging), *extra)
            vsix, = staging.glob("*.vsix")
            check_vsix(vsix, version, name == "VSCode")
            shutil.copyfile(vsix, OUT / f"Erlang.Net.{name}-{version}.vsix")
    consume(version)
    if run_examples:
        run("pwsh", "-NoProfile", "-File", "examples/Interop/run-sketches.ps1")
    shutil.make_archive(str(OUT / ("Erlang.Net-feed-" + version)), "zip", FEED)
    with (OUT / "SHA256SUMS").open("w", encoding="utf8", newline="\n") as sums:
        for file in sorted(OUT.rglob("*")):
            if file.is_file() and file.name != "SHA256SUMS":
                with file.open("rb") as stream:
                    digest = hashlib.file_digest(stream, "sha256").hexdigest()
                print(digest, file.relative_to(OUT).as_posix(), sep="  ", file=sums)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tag")
    parser.add_argument("--separate-examples", action="store_true",
                        help="CI runs the interop suite in a parallel required job")
    options = parser.parse_args()
    build(version_of(options.tag), not options.separate_examples)
