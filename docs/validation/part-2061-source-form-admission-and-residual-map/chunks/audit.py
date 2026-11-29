import collections
import json
import pathlib
import struct
import sys

def roster(path):
    data = path.read_bytes()
    if len(data) < 12 or data[:4] != b"FOR1" or data[8:12] != b"BEAM":
        raise ValueError(path)
    tags = []
    cursor = 12
    while cursor < len(data):
        tag, size = struct.unpack_from(">4sI", data, cursor)
        tags.append(tag.decode("ascii"))
        cursor += 8 + (size + 3) // 4 * 4
    if cursor != len(data):
        raise ValueError(path)
    return tuple(tags)

root = pathlib.Path(sys.argv[1])
images = {}
counts = collections.Counter()
formats = collections.Counter()
for beam in sorted(root.rglob("*.beam")):
    tags = roster(beam)
    counts.update(tags)
    formats[tags] += 1
    images[str(beam.relative_to(root))] = tags
known = {"AtU8", "Code", "StrT", "ImpT", "ExpT", "FunT", "LitT", "Meta",
         "LocT", "Attr", "CInf", "Dbgi", "Docs", "Line", "Type"}
extra = {p: sorted(set(tags) - known) for p, tags in images.items() if set(tags) - known}
report = dict(Total=len(images), Counts=dict(sorted(counts.items())), Extra=extra,
              Orders=[dict(Order=order, Count=n) for order, n in formats.most_common()])
print(json.dumps(report, indent=2))
