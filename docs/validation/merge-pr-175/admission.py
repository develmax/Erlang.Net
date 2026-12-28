"""Run the passive checks for the integrated PR 175 source manifests."""
from pathlib import Path
import hashlib
import json
import subprocess
import sys
import textwrap

root = Path.cwd()
if len(sys.argv) != 2:
    raise SystemExit("admission.py NEW_OUTPUT_DIRECTORY")
out = Path(sys.argv[1]).resolve()
out.mkdir(parents=True, exist_ok=False)
workflow = (root / ".github/workflows/validate.yml").read_text(encoding="utf-8")
step = workflow.split("id: focused-source-admission", 1)[1].split("run: |", 1)[1].split("\n      - name:", 1)[0]
content = textwrap.dedent(step).strip().encode() + b"\n"
if hashlib.sha256(content).hexdigest() != "ad1487f834db6b8e6fdb68fb8eccd819328306d04122ee6095fdd6c7440a2e8f":
    raise ValueError("Unexpected validation step. Reproduce with the integration commit.")
script = out / "check.py"
script.write_bytes(content)


def run(entry, name, *arguments):
    target = out / (name + ".json")
    subprocess.run([sys.executable, "-B", entry, *arguments, "--output", target], check=True)
    result = json.loads(target.read_bytes())
    if not result["Passed"]:
        raise ValueError(name)
    return result


pins = run("tools/Build/Erlang.Tool/verify-mfa-source-bindings.py", "bindings", "--repository", ".")
plans = run(script, "plans", "--repository", ".")
source = Path("tools/Native/Erlang.NifResource529Observations")
digest = hashlib.sha256((source / "source-plan.json").read_bytes()).hexdigest().upper()
resource = run(source / "verify-source-plan.py", "resource", "--plan-sha256", digest)
if len(plans["Checks"]) != plans["ExpectedPlans"] or not all(p["Passed"] for p in plans["Checks"]):
    raise ValueError("Plan coverage")
if any(s["NativeExecuted"] or s["BuildOrVmExecuted"] for s in (resource, plans)):
    raise ValueError("Expected passive checks only")
print("Bindings", pins["AllSourceEvidenceRows"], "plans", len(plans["Checks"]), "resources", resource["Dependencies"])
