import collections
import hashlib
import json
import pathlib
import subprocess
import sys

root, path = sys.argv[1:]
baseline = subprocess.check_output(["git", "-C", root, "show", "HEAD:docs/supported-mfas.json"])
candidate = pathlib.Path(path).read_bytes()
normalize = lambda value: value.decode("utf-8-sig").replace("\r\n", "\n")
before, after = [json.loads(normalize(value)) for value in (baseline, candidate)]
modules = collections.Counter(row["Module"] for row in after)
report = dict(Registered=len(after), Modules=dict(sorted(modules.items())),
              SameOrderedEntries=before == after, SameNormalizedText=normalize(baseline)==normalize(candidate),
              PriorDigest=hashlib.sha256(baseline).hexdigest().upper(),
              GeneratedDigest=hashlib.sha256(candidate).hexdigest().upper())
print(json.dumps(report, indent=2))
