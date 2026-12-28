"""Static dependency closure and per-source generator admission evidence."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import re

PREFIX = "src/Otp/Original/"
GENERATOR = "tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"
LIMITED = {"crypto", "public_key", "ssh", "ssl"}
DYNAMIC = {"fun_variable", "computed_function", "dynamic_remote", "external_fun_reference",
           "on_load", "callback", "behavior", "behaviour", "receive"}
META = {"module_info/0", "module_info/1"}
INCLUDE = re.compile(r'^\s*-include(_lib)?\s*\(\s*"([^"]+\.hrl)"\s*\)\s*\.', re.M)


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def read(path):
    return json.loads(Path(path).read_bytes())


def save(path, value):
    data = json.dumps(value, sort_keys=True, ensure_ascii=False, indent=2) + "\n"
    path.write_bytes(data.encode("utf8"))


def unique(rows, key):
    result = {row[key]: row for row in rows}
    require(len(result) == len(rows), "Duplicate " + key)
    return result


def components(dependencies):
    # Iterative Kosaraju traversal. Every component retains all its members.
    reverse = {name: [] for name in dependencies}
    for caller, targets in dependencies.items():
        for target in targets:
            reverse[target].append(caller)
    visited = set()
    order = []
    for start in sorted(dependencies):
        stack = [(start, False)]
        while stack:
            name, returning = stack.pop()
            if returning:
                order.append(name)
            elif name not in visited:
                visited.add(name)
                stack.append((name, True))
                stack.extend((target, False) for target in sorted(dependencies[name], reverse=True))
    assigned = {}
    groups = []
    for start in reversed(order):
        if start in assigned:
            continue
        number = len(groups)
        names = []
        stack = [start]
        while stack:
            name = stack.pop()
            if name in assigned:
                continue
            assigned[name] = number
            names.append(name)
            stack.extend(reverse[name])
        groups.append(sorted(names))
    require(len(assigned) == len(dependencies), "Lost component")
    return groups, assigned


def dynamic(row):
    flags = set(row["features"]) & DYNAMIC
    for call in row["external"]:
        if call.startswith(("erlang:apply/", "erlang:spawn", "erlang:load_nif/", "code:load")):
            flags.add(call)
    return sorted(flags)


def scenario(rows, exports, missing, supplements):
    candidates = {name: row for name, row in rows.items()
                  if row["candidate"] and name not in supplements}
    dependencies = {name: set() for name in candidates}
    blockers = {name: set() for name in candidates}
    for name, row in candidates.items():
        for call in row[missing]:
            target, function = call.split(":", 1)
            if target in candidates and function in exports[target]:
                dependencies[name].add(target)
            else:
                blockers[name].add(call)
    groups, assigned = components(dependencies)
    edges = {}
    unresolved = {}
    for index, group in enumerate(groups):
        edges[index] = {assigned[other] for name in group for other in dependencies[name]} - {index}
        unresolved[index] = {call for name in group for call in blockers[name]}
    # Kosaraju enumerates importers before suppliers. A component can only
    # be unlocked as a whole when every outgoing MFA has a known supplier.
    depths = {}
    roots = {}
    blocked = {}
    for index in reversed(range(len(groups))):
        require(all(child > index for child in edges[index]), "SCC ordering")
        concrete = set(unresolved[index])
        reachable = {index}
        for child in edges[index]:
            concrete.update(blocked[child])
            reachable.update(roots[child])
        blocked[index] = concrete
        roots[index] = reachable
        if not concrete:
            depths[index] = 1 + max((depths[child] for child in edges[index]), default=0)
    users = collections.Counter()
    gain = collections.Counter()
    weight = [sum(candidates[name]["publicEntries"] for name in group) for group in groups]
    for consumer in depths:
        for dependency in roots[consumer]:
            if dependency != consumer:
                users[dependency] += len(groups[consumer])
                gain[dependency] += weight[consumer]

    records = []
    for index, names in enumerate(groups):
        records.append({
            "members": names, "publicEntries": weight[index], "wave": depths.get(index),
            "cyclic": len(names) > 1 or any(name in dependencies[name] for name in names),
            "dependsOn": sorted({target for name in names for target in dependencies[name]} - set(names)),
            "directMissing": sorted(unresolved[index]),
            "transitiveMissingCount": len(blocked[index]),
            "awaitingCallers": sum(candidates[name]["awaitingCallers"] for name in names),
            "downstreamModules": users[index], "downstreamEntries": gain[index],
            "dynamic": {name: dynamic(candidates[name]) for name in names if dynamic(candidates[name])}
        })
    records.sort(key=lambda item: (item["wave"] or len(groups) + 1, -item["downstreamEntries"],
                  -item["awaitingCallers"], -item["publicEntries"], item["members"]))
    ready = [row for row in records if row["wave"]]
    return {"groups": records, "candidateModules": len(candidates),
            "reachableModules": sum(len(row["members"]) for row in ready),
            "reachableEntries": sum(row["publicEntries"] for row in ready),
            "cyclicGroups": sum(row["cyclic"] for row in records),
            "reachableCycles": sum(row["cyclic"] for row in ready),
            "waves": max(depths.values(), default=0), "assumed": sorted(supplements)}


def first_reason(row):
    if row.get("Node"):
        return row["Node"]
    detail = row.get("Detail", "")
    categories = {
        "Unexpected or unused direct OTP header": "include resolution",
        "Unexpected direct OTP source input": "source path",
        "Missing direct OTP source notices or license identifier": "source notices or license",
        "Direct OTP inputs must match": "source or callback pins",
        "OTP import mismatch": "unaccounted imports",
        "Unexpected OTP module or declaration": "module declaration",
        "OTP source exports differ": "export set",
        "OTP preprocessing or lint rejected": "preprocessing or lint",
    }
    for prefix, category in categories.items():
        if detail.startswith(prefix):
            return category
    if detail.startswith("Unsupported direct OTP form: "):
        body = detail.partition(": ")[2]
        if re.fullmatch(r"[^: ]+:[^ ]+/[0-9]+", body):
            return "unapproved import " + body
        if re.fullmatch(r"[^: ]+/[0-9]+", body):
            return "local function"
        return "unclassified form"
    return row.get("Type") or row["Stage"]


def first_blockers(profile, attempts, known, skipped, rows):
    # A successful in-memory emission is still provisional if any static
    # dependency failed earlier. Count each importing module once per blocker.
    by_name = {}
    for group in profile["groups"]:
        if not group["wave"]:
            continue
        own = set()
        inherited = set()
        for required in group["dependsOn"]:
            require(required in by_name, "Unexpected dependency order " + required)
            inherited.update(by_name[required])
        for name in group["members"]:
            if name in skipped:
                own.add("Outside probe / " + skipped[name])
                continue
            status = attempts[name]
            if status["Stage"] == "Emitted":
                require(status["Public"] == rows[name]["publicEntries"], "Unexpected emitted API " + name)
                additional = set(status["RequiredModules"]) - known - set(group["members"]) - set(group["dependsOn"])
                for extra in additional:
                    own.add("Additional registry dependency / " + extra)
            else:
                own.add(status["Stage"] + " / " + first_reason(status))
        for name in group["members"]:
            by_name[name] = sorted(own | inherited)
    counts = []
    for reason in sorted({tag for tags in by_name.values() for tag in tags}):
        users = [name for name, tags in by_name.items() if reason in tags]
        only = [name for name in users if len(by_name[name]) == 1]
        counts.append({"reason": reason, "affectedModules": sorted(users), "singleReasonModules": sorted(only),
                       "affectedEntries": sum(rows[name]["publicEntries"] for name in users),
                       "singleReasonEntries": sum(rows[name]["publicEntries"] for name in only)})
    counts.sort(key=lambda row: (-row["singleReasonEntries"], -row["affectedEntries"], row["reason"]))
    clear = sorted(name for name, tags in by_name.items() if not tags)
    return {"byName": by_name, "impact": counts, "emittedWithEmittedDependencies": clear}


def verify():
    fixture = {"a": ["b:f/0"], "b": ["a:f/0"], "c": ["a:f/0"],
               "x": ["y:f/0", "absent:f/0"], "y": ["x:f/0"], "z": ["x:f/0"],
               "badcall": ["a:missing/0"], "leaf": []}
    rows = {n: {"candidate": True, "missing": calls, "features": [], "external": calls,
                "publicEntries": 1, "awaitingCallers": 0} for n, calls in fixture.items()}
    graph = scenario(rows, {n: {"f/0"} for n in rows}, "missing", set())
    result = {tuple(group["members"]): group["wave"] for group in graph["groups"]}
    require(result == {("a", "b"): 1, ("c",): 2, ("leaf",): 1, ("x", "y"): None,
                       ("z",): None, ("badcall",): None}, "Static closure self-test")
    require(graph["reachableCycles"] == 1 and graph["reachableModules"] == 4, "Closure counts")
    ok = {"Stage": "Emitted", "Public": 1, "RequiredModules": []}
    refused = {"Stage": "Emission", "Node": "call", "Type": "Unsupported"}
    impact = first_blockers(graph, {"a": refused, "b": ok, "c": ok, "leaf": ok}, set(), {}, rows)
    require(impact["emittedWithEmittedDependencies"] == ["leaf"], "Emitted SCC closure")
    require(impact["impact"][0]["singleReasonModules"] == ["a", "b", "c"], "First blocker propagation")


def otp_root(path):
    require(path.startswith(PREFIX) and "/Otp/" in path[len(PREFIX):], path)
    return path.rsplit("/Otp/", 1)[0] + "/Otp"


def local_file(path):
    root = Path(PREFIX).resolve()
    require(path.startswith(PREFIX) and "\\" not in path and ".." not in path.split("/"), path)
    file = Path(path)
    require(file.resolve().is_relative_to(root), path)
    return file


def include_files(source, app, bases):
    # Only explicit vendor files are admitted. Ambiguous, conditional or
    # missing includes remain visible in the strict source-reader results.
    visited = set()
    headers = []

    def scan(current, current_app):
        if current in visited:
            return
        visited.add(current)
        text = local_file(current).read_text(encoding="utf-8-sig", errors="replace")
        for library, request in INCLUDE.findall(text):
            owner, _, rest = request.partition("/")
            if library:
                candidates = [(folder, rest) for folder in bases.get(owner, ())]
            else:
                owner = current_app
                folder = otp_root(current)
                candidates = [(str(Path(current).parent.as_posix()), request),
                              (folder, request), (folder + "/include", request), (folder + "/src", request)]
            choices = set()
            for folder, tail in candidates:
                if "\\" in tail or ":" in tail or tail.startswith("/"):
                    continue
                path = (Path(folder) / tail).resolve()
                bound = Path(otp_root(current)) if not library else Path(folder)
                if path.is_relative_to(bound.resolve()) and path.is_file():
                    choices.add(path.relative_to(Path.cwd()).as_posix())
            if len(choices) != 1:
                continue
            chosen = next(iter(choices))
            suffix = chosen.rsplit("/Otp/", 1)[1]
            header = {"Source": chosen, "Request": request, "Origin": f"lib/{owner}/{suffix}",
                      "Sha256": digest(local_file(chosen).read_bytes())}
            if current != source:
                header["IncludedFrom"] = current
            if header not in headers:
                headers.append(header)
            scan(chosen, owner)
    scan(source, app)
    return headers


def inspect_input(row, bases):
    source = row["vendorSource"]
    name = row["name"]
    original = row["original"]
    app = row["application"]
    # The installed source path is a conservative fallback for generated
    # release sources with no one-to-one path in the upstream tag.
    paths = row["sourcePaths"]
    origin = paths[0] if len(paths) == 1 else row["installedSource"] or source
    return {"Application": app, "Module": name, "Source": source, "Origin": origin,
            "Sha256": digest(local_file(source).read_bytes()),
            "Headers": include_files(source, app, bases), "Image": row["vendorBeam"],
            "ImageSha256": original["sha256"], "Exports": sorted(set(original["exports"]) - META),
            "Imports": sorted(original["imports"])}


def plan(inventory, folder):
    summary = read(folder / "summary.json")
    manifest = read(GENERATOR)
    require(summary["inventorySha256"] == digest(inventory.read_bytes()), "Inventory changed")
    require(summary["manifestSha256"] == digest(Path(GENERATOR).read_bytes()), "Manifest changed")
    catalog = read(inventory)
    require(summary["otp"] == manifest["Otp"] == "29.2.1", "OTP version")
    require(summary["revision"] == manifest["Commit"] == catalog["baseline"]["commit"], "OTP tag")
    rows = unique(read(folder / "modules.json"), "module")
    source = unique(catalog["modules"], "name")
    require(set(source) == set(rows), "Source census differs from registry")
    exports = {n: set(row["original"]["exports"]) - META for n, row in source.items()}
    supplemented = set(summary["additionalCollections"] + summary["additionalCore"])
    baseline = scenario(rows, exports, "missing", set())
    core = scenario(rows, exports, "missingCore", supplemented)
    reach = {n for group in core["groups"] if group["wave"] for n in group["members"]}
    require(set(summary["groups"]["reachableModules"]) <= reach, "Lost statically reachable modules")
    require(not (set(summary["generatedModules"]) & reach), "Re-proposed an existing registration")
    bases = collections.defaultdict(set)
    for row in source.values():
        path = row["vendorSource"]
        if path and "/Otp/" in path[len(PREFIX):]:
            bases[row["application"]].add(otp_root(path))
    controls = {item["Input"]["Module"]: item for group in ("CompilerModules", "DataModules")
                for item in manifest.get(group, [])}
    baseline_names = {name for name, row in source.items() if row["implementation"].startswith("Partially")}
    selected_names = set(summary["strictModules"])
    generated = [item["Input"] for key, profile in manifest.items() if key.endswith("Modules") for item in profile]
    generated_names = {item["Module"] for item in generated}
    require(len(generated_names) == len(generated), "Duplicate generated module")
    generated_paths = {item["Source"] for item in generated}
    require(len(generated_paths) == len(generated), "Duplicate generated source")
    other_paths = {source[name]["vendorSource"] for name in baseline_names | supplemented if name not in generated_names}
    require(not generated_paths.intersection(other_paths), "Alias with a different module")
    for item in generated:
        row = source[item["Module"]]
        require(row["vendorSource"] == item["Source"] and row["vendorBeam"] == item["Image"], "Source path mismatch")
        require(row["original"]["sha256"] == item["ImageSha256"], "Image digest mismatch")
        require(digest(local_file(item["Source"]).read_bytes()) == item["Sha256"], "Source digest mismatch")
    coverage = {"partial": len(baseline_names), "strict": len(selected_names),
                "partialOutsideStrict": sorted(baseline_names - selected_names),
                "addedAssumptions": sorted(supplemented), "generated": len(generated),
                "generatedAlreadyPartial": sorted(generated_names & baseline_names),
                "generatedAlreadyStrict": sorted(generated_names & selected_names),
                "uniquePartialUnion": len(baseline_names | supplemented | generated_names),
                "uniqueStrictUnion": len(selected_names | supplemented | generated_names)}
    selected = [row["Input"] for row in controls.values()]
    skipped = {}
    schedule = {}
    for group in core["groups"]:
        if not group["wave"]:
            continue
        for name in group["members"]:
            row = source[name]
            if row["application"] in LIMITED:
                skipped[name] = "registration metadata only"
                continue
            if not row["vendorSource"] or "/Otp/" not in row["vendorSource"][len(PREFIX):]:
                skipped[name] = "unsupported vendor source layout"
                continue
            candidate = inspect_input(row, bases)
            require(len(candidate["Exports"]) == row["apiCount"], "Unexpected API " + name)
            selected.append(candidate)
            schedule[name] = group["wave"]
    require(len(selected) + len(skipped) == len(controls) + len(reach), "Probe plan coverage")
    result = {"Otp": manifest["Otp"], "Commit": manifest["Commit"], "Modules": selected}
    save(folder / "probe-draft.json", result)
    graph = {"otp": manifest["Otp"], "revision": manifest["Commit"],
             "inventorySha256": summary["inventorySha256"], "manifestSha256": summary["manifestSha256"],
             "modulesSha256": digest((folder / "modules.json").read_bytes()),
             "strictWithGenerated": baseline, "withCollectionsAndCore": core,
             "controls": {name: item["GeneratedSha256"] for name, item in controls.items()},
             "skipped": skipped, "schedule": schedule, "coverage": coverage}
    save(folder / "closure.json", graph)
    print(f"{len(source)} images, {len(reach)} reachable, {len(selected)} probes with {len(controls)} controls")


def escape(value):
    return str(value).replace("|", r"\|").replace("\n", " ").replace("\r", " ")


def table(headers, rows):
    return ["| " + " | ".join(map(escape, row)) + " |" for row in [headers, ["---"] * len(headers)] + rows] + [""]


def report(inventory, folder):
    graph = read(folder / "closure.json")
    require(graph["inventorySha256"] == digest(inventory.read_bytes()), "Inventory changed")
    require(graph["manifestSha256"] == digest(Path(GENERATOR).read_bytes()), "Manifest changed")
    require(graph["modulesSha256"] == digest((folder / "modules.json").read_bytes()), "Modules changed")
    rows = unique(read(folder / "modules.json"), "module")
    supplied = read(folder / "probe-inputs.json")["Modules"]
    attempts = unique([json.loads(line) for line in (folder / "probe-results.jsonl")
                       .read_text(encoding="utf-8-sig").splitlines() if line.strip()], "Module")
    require(set(attempts) == set(graph["controls"]) | set(graph["schedule"]), "Incomplete generator probe")
    require([row["Module"] for row in supplied] == list(attempts), "Probe order or identities changed")
    for module, expected in graph["controls"].items():
        require(attempts[module].get("GeneratedSha256") == expected, "Control changed " + module)

    def volume(names):
        return sum(rows[name]["publicEntries"] for name in names)

    first = collections.defaultdict(list)
    states = collections.defaultdict(list)
    for name in graph["schedule"]:
        result = attempts[name]
        stage = result["Stage"]
        key = first_reason(result)
        first[(stage, key)].append(name)
        states[stage].append(name)
    summary = read(folder / "summary.json")
    known = set(summary["strictModules"] + summary["generatedModules"] + graph["coverage"]["addedAssumptions"])
    impact = first_blockers(graph["withCollectionsAndCore"], attempts, known, graph["skipped"], rows)
    save(folder / "blockers.json", impact)
    content = ["# Direct OTP dependency closure and source admission", "",
        "The version is OTP " + graph["otp"] + " at \x60" + graph["revision"] + "\x60.", "",
        "The registry and generated manifests supply actual declared MFAs. "
        "The first scenario adds the generated manifest to strict startup selections. "
        "The second assumes full exports of any pending collections and Core Erlang ports. "
        "A wave contains every component whose remaining imports can be supplied by earlier waves or its own members. "
        "An external missing MFA blocks its entire component and every importer. "
        "A successful static closure leaves dynamic calls, callbacks, runtime services and error handling unverified.",
        "", "## Static counts", ""]
    values = [("Strict plus generated", graph["strictWithGenerated"]),
              ("With collections and Core", graph["withCollectionsAndCore"])]
    content += table(["Scenario", "Candidate modules", "Reachable modules", "Public MFAs", "Waves", "Closed cycles", "All cycles"],
        [[name, row["candidateModules"], row["reachableModules"], row["reachableEntries"], row["waves"],
          row["reachableCycles"], row["cyclicGroups"]] for name, row in values])
    coverage = graph["coverage"]
    content += ["The inventory includes " + str(coverage["partial"]) + " partial registrations and "
                + str(coverage["strict"]) + " strict startup selections. The strict count excludes "
                + (", ".join(coverage["partialOutsideStrict"]) or "no partial modules") + ".",
                "", "Every generated source path and digest and the paired image path and digest match the inventory. "
                "After deduplication, " + str(coverage["uniqueStrictUnion"])
                + " module names contribute strict selections, generated exports or explicit assumptions.", ""]
    core = graph["withCollectionsAndCore"]
    content += ["The additional assumptions cover " + (", ".join(core["assumed"]) or "no modules") + ".", "",
                "## Dependency order", "",
                "Downstream counts include every later component whose closure uses that component. "
                "Those counts overlap. Runtime review flags come from source forms and explicit imports.", ""]
    content += table(["Wave", "Modules", "Public MFAs", "Requires", "Downstream MFAs", "Runtime review flags"],
        [[group["wave"], ", ".join(group["members"]), group["publicEntries"], ", ".join(group["dependsOn"]) or "—",
          group["downstreamEntries"], ", ".join(sorted({key for flags in group["dynamic"].values() for key in flags})) or "—"]
         for group in core["groups"] if group["wave"]])
    content += ["## First source rejections", "",
                "Each candidate uses the same input validation, source reader and compiler emitter as the build. "
                "A fresh emitter runs per module. Emitted source has passed this step only. "
                "The controls must reproduce their release source hashes. "
                "Conditional includes, optimized callback names and compiler-generated aliases can require reviewed input pins.",
                "", "The controls cover " + (", ".join(sorted(graph["controls"])) or "no previous compiler or data modules") + ".", ""]
    content += table(["Stage", "First tag or category", "Modules", "Public MFAs", "Candidates"],
        [[stage, key, len(names), volume(names), ", ".join(sorted(names))]
         for (stage, key), names in sorted(first.items(), key=lambda item: (-volume(item[1]), item[0]))])
    content += table(["Candidate", "Wave", "Public MFAs", "Stage", "Tag", "Line", "First diagnostic or generated SHA-256"],
        [[name, graph["schedule"][name], rows[name]["publicEntries"], attempts[name]["Stage"],
          first_reason(attempts[name]), attempts[name].get("Line") or "—",
          attempts[name].get("Detail") or attempts[name].get("GeneratedSha256")]
         for name in graph["schedule"]])
    content += ["## First rejection by dependency chain", "",
                "A group is clear at this stage if each member and every statically required candidate emitted source. "
                "A failed dependency contributes its first known rejection to each importer. "
                "The single-reason column counts chains with one distinct known reason across all required inputs. "
                "Removing that reason can reveal later failures. Affected totals can overlap.", ""]
    clear = impact["emittedWithEmittedDependencies"]
    content += table(["First known reason", "Affected modules", "Affected MFAs", "Single-reason MFAs", "Single-reason modules"],
        [[item["reason"], len(item["affectedModules"]), item["affectedEntries"], item["singleReasonEntries"],
          ", ".join(item["singleReasonModules"]) or "—"] for item in impact["impact"]])
    content += ["Source emission including static candidate dependencies cleared " + str(len(clear))
                + " modules covering " + str(volume(clear)) + " public entries. "
                + (", ".join(clear) + "." if clear else "The current probe has no such module."), ""]
    if graph["skipped"]:
        content += ["## Outside the source probe", ""]
        content += table(["Name", "Boundary"], sorted(graph["skipped"].items()))
    files = ["summary.json", "modules.json", "closure.json", "blockers.json", "probe-draft.json", "probe-inputs.json", "probe-results.jsonl"]
    content += ["## Reproduction digests", ""]
    content += table(["Input", "SHA-256"], [["Runtime inventory", graph["inventorySha256"]],
                 ["Generator manifest", graph["manifestSha256"]]] +
                 [[name, digest((folder / name).read_bytes())] for name in files])
    (folder / "closure.md").write_bytes("\n".join(content).encode("utf8"))
    print({stage: (len(names), volume(names)) for stage, names in states.items()})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["plan", "report"])
    parser.add_argument("inventory", type=Path)
    parser.add_argument("folder", type=Path)
    args = parser.parse_args()
    verify()
    (plan if args.action == "plan" else report)(args.inventory, args.folder)
