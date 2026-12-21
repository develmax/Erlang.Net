"""Independent OTP library layouts. Each on-disk header has a distinct value."""
from zipfile import ZipFile, ZIP_DEFLATED

# Each tuple contains the root, application directory, layout and header value.
older = ("first", "garden-1", "installed", 41)
newer = ("second root", "garden-9", "installed", 49)
packed = ("first", "garden-2", "archive", 72)
overlay = ("first", "garden-2", "headers", 42)
layouts = {
    "first_root": [older, newer],
    "nested_roots": [older, ("second root", "toolshed-2", "installed", 62)],
    "reversed_roots": [newer, older],
    "explicit_roots": [older, newer],
    "missing_root": [newer],
    "no_code": [overlay, newer],
    "explicit_missing": [overlay],
    "no_fallback": [("first", "garden-3", "code", None), newer],
    "root_versions": [older, ("first", "garden-3", "installed", 43), newer],
    "archive_only": [packed],
    "archive_shadows": [packed, newer],
    "archive_wins": [older, packed, newer],
    "archive_overlay": [packed, overlay, newer],
    "short_overlay": [("first", "garden-2", "short", 72), overlay, newer],
    "plain_overlay": [("first", "garden", "archive", 70), ("first", "garden", "headers", 40), newer],
    "explicit_archive": [packed, overlay, newer],
    "directory_wins": [packed, ("first", "garden-3", "installed", 43), newer],
    "equal_version": [packed, ("first", "garden-2", "installed", 42), newer],
    "invalid_archive": [("first", "garden-2", "invalid", None), newer],
    "wrong_subdir": [("first", "garden-2", "unrelated", 72), newer],
    "archive_no_code": [("first", "garden-2", "no_code", 72), newer],
    "empty_ebin": [("first", "garden-2", "empty", 72), overlay, newer],
}

rejections = {"explicit_missing", "no_fallback", "archive_only", "archive_shadows", "archive_wins"}


def prepare(work, case, row):
    roots = ["missing"] if case in ("missing_root", "explicit_missing") else []
    for parent, name, kind, value in layouts[case]:
        if parent not in roots:
            roots.append(parent)
        directory = work / parent
        directory.mkdir(parents=True, exist_ok=True)
        app = directory / name
        header = f"-define(ANSWER, {value}).\n"
        if kind in ("installed", "headers", "code"):
            if kind != "headers":
                (app / "ebin").mkdir(parents=True)
            if kind != "code":
                (app / "include").mkdir(parents=True)
                (app / "include/settings.hrl").write_text(header)
                row["headers"][app.relative_to(work).as_posix()] = value
            continue
        path = directory / (name + ".ez")
        if kind == "invalid":
            path.write_bytes(b"invalid archive")
            continue
        prefix = {"short": "garden", "unrelated": "other"}.get(kind, name)
        with ZipFile(path, "w", compression=ZIP_DEFLATED) as archive:
            if kind == "empty":
                archive.mkdir(prefix + "/ebin/")
            elif kind != "no_code":
                archive.writestr(prefix + "/ebin/garden.app", "{application,garden,[]}.")
            archive.writestr(prefix + "/include/settings.hrl", header)
        row["headers"][path.relative_to(work).as_posix()] = value
    if case == "nested_roots":
        (work / "first/garden-1/include/settings.hrl").write_text(
            '-include_lib("toolshed/include/settings.hrl").\n')
        del row["headers"]["first/garden-1"]
    row["roots"] = roots
    return [work / name for name in roots]
