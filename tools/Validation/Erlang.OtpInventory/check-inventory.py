"""Independent checks of the Windows OTP 29.2.1 inventory. Python 3.10+."""
import argparse
import json
from collections import Counter, defaultdict
from pathlib import Path

META = {"module_info/0", "module_info/1"}
ROUTES = ("defaultRuntime", "readinessRegistry", "catalogAdditions", "selectedManaged", "hostComponent")
STATUS = {"verifiedMfa": "Verified compatible", "divergentMfa": "Known differences",
          "pendingInLedger": "Needs verification"}


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(condition, detail):
    if not condition:
        raise ValueError(detail)


def unique(rows, key):
    result = {row[key]: row for row in rows}
    require(len(result) == len(rows), f"Duplicate {key}")
    return result


def verify(report, oracle, sources, ledger):
    baseline = report["baseline"]
    require(baseline["tag"] == sources["Tag"] == ledger["Tag"] == "OTP-" + oracle["version"] == "OTP-29.2.1", "tag")
    require(baseline["commit"] == sources["Commit"] == ledger["Commit"], "commit")
    expected = unique(oracle["modules"], "name")
    entries = unique(report["modules"], "name")
    require(len(entries) == 1321 and set(entries) == set(expected) == set(oracle["available"]), "primary modules")
    require(set(oracle["snifs"]) == {f"{row['Name']}/{row['Arity']}" for row in sources["Bifs"]}, "bif.tab")
    require(len(oracle["snifs"]) == len(sources["Bifs"]) == 553, "native duplicates")
    require({"erlang://2", "erlang:=/=/2", "erlang:++/2", "erlang:not/1"} <= set(oracle["snifs"]), "quoted BIFs")
    require(len(oracle["applications"]) == len(report["applications"]) == 36, "application directories")
    apps = unique(oracle["applications"], "name")
    preloaded = unique(oracle["preloaded"], "name")
    require(len(preloaded) == 22 and len(preloaded["erlang"]["exports"]) == 353, "preloads")
    require(len(oracle["supplementary"]) == 45 and oracle["supplementary"] == [
        row["original"] for row in report["supplementary"]], "supplementary")
    require(report["scope"]["metadata"] == sorted(META), "metadata filter")
    require(report["totals"]["functionalStubCount"] is None, "unproved functional stub count")
    exported, missing, natives, seen = set(), set(), set(), {}
    counts = Counter()
    for name, row in entries.items():
        original = row["original"]
        require(original == expected[name], f"{name} capture drift")
        exports = set(original["exports"])
        require(META <= exports and len(exports) == len(original["exports"]), f"{name} export table")
        api = exports - META
        require(row["apiCount"] == len(api), f"{name} API count")
        require(row["preloaded"] == (name in preloaded), f"{name} preloaded flag")
        if name in preloaded:
            require(preloaded[name]["exports"] == original["exports"], f"{name} live exports")
        require(row["declared"] == (name in apps[row["application"]]["declared"]), f"{name} descriptor")
        direct = set().union(*(row[key] for key in ROUTES))
        require(direct <= api and len(direct) == row["directRegistrations"], f"{name} routes")
        require(row["missingDirectMfa"] == sorted(api - direct) and row["missingDirect"] == len(api - direct),
                f"{name} registration gaps")
        require(row["completeRegistration"] == bool(api and direct == api), f"{name} completeness")
        require(row["implementation"] == ("Partially managed C#" if direct else "BEAM-only"), f"{name} classification")
        for field, status in STATUS.items():
            for sig in row[field]:
                key = f"{name}:{sig}"
                require(sig in row["readinessRegistry"] and key not in seen, f"{key} registry")
                seen[key] = status
            counts[field] += len(row[field])
        require(set(row["readinessRegistry"]) == set().union(*(row[k] for k in STATUS)), f"{name} ledger")
        exported |= {f"{name}:{f}" for f in exports}
        natives |= {f"{name}:{f}" for f in row["staticNatives"]}
        missing |= {f"{name}:{f}" for f in api - direct}
        counts["nonMetadataMfa"] += len(api)
        counts["directUnionMfa"] += len(direct)
        counts["unverified"] += len(api - set(row["verifiedMfa"]) - set(row["divergentMfa"]))
        counts["imports"] += len(original["imports"])
        counts["beamOnly"] += not direct
        counts["partiallyManaged"] += bool(direct)
        counts["completeRegistration"] += bool(api and direct == api)
        counts["capturedNativeBindings"] += len(row["originalPreparation"]["captured"])
        counts["unboundNativeStubs"] += len(row["originalPreparation"]["unbound"])
    require(natives == set(oracle["snifs"]) <= exported, "native coverage")
    require(len(exported) == 46011 and counts["nonMetadataMfa"] == 43369, "API denominator")
    require(seen == {f"{r['Module']}:{r['Function']}/{r['Arity']}": r["Status"] for r in ledger["Entries"]}, "ledger drift")
    counts["verifiedInLedger"] = counts.pop("verifiedMfa")
    counts["knownDivergence"] = counts.pop("divergentMfa")
    counts["needsVerificationInLedger"] = counts.pop("pendingInLedger")
    counts["exportedMfa"] = len(exported)
    counts["missingDirectMfa"] = len(missing)
    for key, total in counts.items():
        require(report["totals"][key] == total, f"{key} total {total}")
    orders = {}
    for i, group in enumerate(report["dependencyGroups"], 1):
        require(group["order"] == i and all(0 < k < i for k in group["prerequisites"]), f"group {i}")
        for name in group["members"]:
            require(name not in orders and entries[name]["dependencyGroup"] == i, f"{name} duplicate group")
            orders[name] = i
    require(set(orders) == {s.split(":", 1)[0] for s in missing}, "dependency group coverage")
    needs = defaultdict(set)
    for name, row in entries.items():
        external = {f.split(":", 1)[0] for f in row["original"]["imports"] if f in missing} - {name}
        require(sorted(external) == row["missingImportedModules"], f"{name} dependency list")
        if name in orders:
            needs[orders[name]].update(orders[x] for x in external if orders[x] != orders[name])
    for group in report["dependencyGroups"]:
        index = group["order"]
        require(sorted(needs[index]) == group["prerequisites"], f"group {index} prerequisites")
    for app in report["applications"]:
        require(app["original"] == apps[app["name"]], f"{app['name']} descriptor")
        members = [entry for entry in entries.values() if entry["application"] == app["name"]]
        require(len(members) == app["modules"] and sum(m["directRegistrations"] for m in members) == app["registered"],
                f"{app['name']} totals")
    strict = report["strictStartup"]
    require(set(strict["modules"]) == ({name for name, r in entries.items() if r["startupAssemblies"] is not None}
                                       if strict["available"] else set()), "strict startup")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("capture", "report", "source", "ledger"):
        parser.add_argument(key, type=Path)
    args = parser.parse_args()
    report, oracle, sources, ledger = (load(path) for path in (args.report, args.capture, args.source, args.ledger))
    verify(report, oracle, sources, ledger)
    controls = (
        (report["totals"], "missingDirectMfa", -1),
        (report["modules"][0], "apiCount", -1),
        (report, "modules", report["modules"][:-1]),
        (sources, "Bifs", [item for item in sources["Bifs"] if item["Name"] != "erlang:/"]),
        (report["dependencyGroups"][0], "prerequisites", [1]),
        (oracle["preloaded"][0], "exports", []),
        (ledger["Entries"][0], "Status", "unexpected"),
    )
    for row, key, replacement in controls:
        original = row[key]
        try:
            row[key] = replacement
            verify(report, oracle, sources, ledger)
        except ValueError:
            pass
        else:
            raise ValueError(f"Accepted corrupted {key}")
        finally:
            row[key] = original
    print(f"Verified {len(report['modules'])} primary modules and {report['totals']['nonMetadataMfa']} API entries. "
          f"Rejected {len(controls)} corrupted controls.")


if __name__ == "__main__":
    main()
