"""Compare the managed smoke calls with the pinned native installation."""
import json
from pathlib import Path
import subprocess
import sys

diagnostics = json.loads(Path(__file__).with_name("ManagedCorpusDiagnostics.json").read_bytes())

run, installation = map(Path, sys.argv[1:])
rows = [json.loads(line) for line in (run / "initialization.jsonl").read_text().splitlines()]
expected = {"queue": "reverse", "gb_trees": "lookup", "gb_sets": "is_element", "ordsets": "union"}
arguments = {"queue": "{[c],[a,b]}", "gb_trees": "b,gb_trees:from_orddict([{b,c}])",
             "gb_sets": "b,gb_sets:singleton(b)", "ordsets": "[a,c],[b,c]"}
calls = {Path(row["target"]).stem: row for row in rows if row["function"]}
if {key: row["function"] for key, row in calls.items()} != expected:
    sys.exit(diagnostics["WrongSamples"])
for module, function in expected.items():
    row = calls[module]
    if row["error"] or not row["value"]:
        sys.exit(diagnostics["SampleFailed"].format(module, row["error"]))
    check = f'true = {module}:{function}({arguments[module]}) =:= binary_to_term(base64:decode("{row["value"]}")),halt().'
    subprocess.run([installation / "bin/erl.exe", "+S", "2", "-noshell", "-eval", check],
                   cwd=run, check=True, timeout=30)
    print(f"{module}:{function}({arguments[module]}) matched OTP")
