import json
import sys
from pathlib import Path

path = Path(sys.argv[1])
ns = {}
exec(path.read_text().split("compiler_rows(resource)", 1)[0], ns)
patch = ns['patch']
resource, private, integrated, owned, pending, reallocation = (
    ns['resource'], ns['private'], ns['integrated'], ns['owned'], ns['pending'], ns['reallocation'])
root = ns['compiler']
changed = ['src/Compiler/Erlang.Compiler/Compilation/BeamModuleCompiler.AppendChainFrame.cs']
additions = []

def compiler_rows(manifest):
    for dependency in changed:
        patch(manifest, dependency)
    for new, before in additions:
        patch(manifest, root + new, before=root + before)

def nested_rows(manifest, dependencies):
    for dependency in dependencies:
        if ns['re'].search(ns['row_pattern'](dependency), Path(manifest).read_bytes()):
            patch(manifest, dependency)

compiler_rows(resource)
compiler_rows(private)
patch(integrated, resource)
patch(ns['integrated_workflow'], integrated, "INTEGRATED_PLAN")
patch(owned, integrated)
compiler_rows(pending)
nested_rows(pending, (owned, private, integrated, resource))
patch(ns['pending_workflow'], pending, "REVIEWED_SOURCE_PLAN_SHA256")
compiler_rows(reallocation)
nested_rows(reallocation, (owned, private, integrated, resource, pending, ns['pending_workflow']))
patch(ns['reallocation_workflow'], reallocation, "REVIEWED_REALLOCATION_PLAN_SHA256")
print(json.dumps(ns['updates'], indent=2))
