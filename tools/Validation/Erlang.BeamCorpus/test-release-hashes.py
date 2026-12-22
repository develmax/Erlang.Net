"""Exercise acceptance failures without performing another compilation."""
import importlib.util
import hashlib
import json
import runpy
from pathlib import Path
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("release", Path(__file__).with_name("verify-release.py"))
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


class ReleaseChecks(unittest.TestCase):
    def test_target_difference_requires_exact_bytes_and_status(self):
        profiles = runpy.run_path(str(Path(__file__).with_name("windows-profiles.py")))
        validate = profiles["validate"]
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            name = "sample.beam"
            (root / "queue.txt").write_text(name + "\n")
            output = root / "report.json.generated" / name
            output.parent.mkdir()
            output.write_bytes(b"target")
            known = {name: hashlib.sha256(b"target").hexdigest()}
            pins = {name: hashlib.sha256(b"release").hexdigest()}
            row = dict(Beam=name, Status="Different")
            report = dict(OtpVersion="29.2.1", Total=1, Counts={"Different": 1}, Modules=[row])
            (root / "report.json").write_text(json.dumps(report))
            validate(root, [name], pins, known)
            with self.assertRaises(ValueError):
                validate(root, [name], pins, {})
            output.write_bytes(b"changed")
            with self.assertRaises(ValueError):
                validate(root, [name], pins, known)
            output.write_bytes(b"target")
            (root / "queue.txt").write_text("")
            with self.assertRaises(ValueError):
                validate(root, [name], pins, known)

    def test_complete_balanced_queues(self):
        names = (release.SCOPE / "all.txt").read_text(encoding="utf-8-sig").splitlines()
        timings = json.loads(release.TIMINGS.read_bytes())["Modules"]
        ordered, *groups = release.queues(names, timings)
        self.assertEqual(len(groups), 4)
        self.assertEqual(len(names), 1366)
        self.assertEqual(sorted(sum(groups, [])), sorted(names))
        self.assertEqual([group[0] for group in groups], ordered[:4])
        for group in groups:
            self.assertEqual(group, sorted(group, key=ordered.index))
        with self.assertRaises(ValueError):
            release.queues(names, timings[:-1] + timings[:1])
        with self.assertRaises(ValueError):
            release.queues(names[:-1], timings)

    def test_sets_bytes_and_report(self):
        self.addCleanup(setattr, release, "SIZE", release.SIZE)
        self.addCleanup(setattr, release, "SCOPE", release.SCOPE)
        for fault in ("control", "changed", "missing", "extra", "alias", "rejected", "oracle", "stale"):
            with self.subTest(fault=fault), tempfile.TemporaryDirectory() as folder:
                work = Path(folder)
                reference = work / "reference"
                reference.mkdir()
                generated = work / "report.json.generated"
                name = "sample.beam"
                data = b"original"
                (reference / name).write_bytes(data)
                release.SCOPE = work
                release.SIZE = 1
                (work / "all.txt").write_text(name)
                (work / "independent-images.json").write_text(json.dumps({name: {"otp": release.sha(data)}}))
                if fault == "stale":
                    generated.mkdir()
                    with self.assertRaises(ValueError):
                        release.verify(reference, work, True)
                    continue
                release.verify(reference, work, True)
                generated.mkdir()
                target = generated / name
                if fault == "alias":
                    target.hardlink_to(reference / name)
                elif fault != "missing":
                    target.write_bytes(data if fault != "changed" else data + b"x")
                if fault == "extra":
                    (generated / "other.beam").write_bytes(data)
                if fault == "oracle":
                    (reference / name).write_bytes(b"replacement")
                status = "SourceRejected" if fault == "rejected" else "Equal"
                (work / "report.json").write_text(json.dumps({
                    "OtpVersion": "29.2.1", "Total": 1, "Counts": {"Equal": 1},
                    "Modules": [{"Beam": name, "Status": status}]
                }))
                if fault == "control":
                    release.verify(reference, work, False)
                else:
                    with self.assertRaises(ValueError):
                        release.verify(reference, work, False)


if __name__ == "__main__":
    unittest.main()
