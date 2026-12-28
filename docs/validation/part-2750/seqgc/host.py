"""Stage one DLL-only project and locate the optional shared arithmetic controller."""
from pathlib import Path
import shutil

SOURCE = Path(__file__).resolve().parent
VALIDATION = SOURCE.parents[1]
PROJECT = VALIDATION / "part-2748/process/inline/Probe.csproj"
INLINE = PROJECT.parent
FCONV = VALIDATION / "part-2747/fconv"
RESOURCES = SOURCE.parents[3] / "tests/Erlang.Tests/Resources/Beam"


def stage(work: Path, source: Path) -> Path:
    folder = work / "host"
    folder.mkdir()
    for file in (PROJECT, source / "Program.cs"):
        shutil.copyfile(file, folder / file.name)
    for file in ("Directory.Build.props", "Directory.Build.targets"):
        (folder / file).write_text("<Project/>\n", encoding="utf-8")
    (folder / "NuGet.Config").write_text(
        "<configuration><packageSources><clear/></packageSources></configuration>\n", encoding="utf-8"
    )
    return folder / PROJECT.name


def controller(folder: Path, metadata: dict) -> Path:
    key = metadata.get("controller")
    if key is not None:
        if Path(key).name != key or not key.startswith("integer-"):
            raise ValueError("Invalid controller directory")
        original = (folder.parent / key).resolve(strict=True)
        if original.parent != folder.parent.resolve(strict=True):
            raise ValueError("Expected a sibling controller directory")
        folder = original
    return folder / "output/bin/Probe/release"
