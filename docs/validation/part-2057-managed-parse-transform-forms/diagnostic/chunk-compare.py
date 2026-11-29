import hashlib
import json
import struct
import sys
from pathlib import Path

def payloads(path):
    data = Path(path).read_bytes()
    offset = 12
    sections = {}
    while offset < len(data):
        tag, size = struct.unpack_from(">4sI", data, offset)
        sections[tag.decode()] = data[offset + 8:offset + 8 + size]
        offset += 8 + (size + 3) // 4 * 4
    return sections

reference, candidate = map(payloads, sys.argv[1:])
rows = []
for tag in dict.fromkeys([*reference, *candidate]):
    left, right = reference.get(tag), candidate.get(tag)
    first = next((i for i, (a, b) in enumerate(zip(left or b"", right or b"")) if a != b), None)
    rows.append(dict(Tag=tag, Equal=left == right, ReferenceBytes=len(left or b""), CandidateBytes=len(right or b""), FirstDifferent=first))
print(json.dumps(rows, indent=2))
