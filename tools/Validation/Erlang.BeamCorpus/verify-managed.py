"""Verify every original queue member against its C# output and Roslyn status."""
import collections
import json
from pathlib import Path
import sys

diagnostics = json.loads(Path(__file__).with_name("ManagedCorpusDiagnostics.json").read_bytes())

root = Path(sys.argv[1])
queue = (root / 'queue.txt').read_text().splitlines()
rows = json.loads((root / 'report.json').read_text())['Modules']
manifest = Path(__file__).resolve().parents[3] / 'docs/validation/part-2593-compiler-passes/corpus/all.txt'
if sorted(queue) != sorted(manifest.read_text(encoding='utf-8-sig').splitlines()):
    sys.exit(diagnostics["QueueMismatch"])
if len(set(queue)) != 1366 or sorted(queue) != sorted(r['Beam'].replace(chr(92), '/') for r in rows):
    sys.exit(diagnostics["WrongModules"])
sources = root / 'report.json.sources'
expected = {Path(r['Beam']).with_suffix('.g.cs') for r in rows if r['Status'] in ('Built', 'RoslynFailed')}
actual = {p.relative_to(sources) for p in sources.rglob('*.g.cs') if p.stat().st_size}
counts = collections.Counter(r['Status'] for r in rows)
prepared = sum(counts[k] for k in ('Built', 'RoslynFailed', 'GenerationFailed'))
print(f"Prepared {prepared}/1366, generated {len(actual)}/1366, Roslyn {counts['Built']}/1366")
print(counts)
assemblies = root / 'report.json.assemblies'
built = {Path(r['Beam']).with_suffix('.dll') for r in rows if r['Status'] == 'Built'}
images = {p.relative_to(assemblies) for p in assemblies.rglob('*.dll') if p.stat().st_size}
if expected != actual or built != images or counts['Built'] != 1366:
    sys.exit(1)
