"""Exercise acceptance failures without performing another compilation."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("release", Path(__file__).with_name("verify-release.py"))
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


class ReleaseChecks(unittest.TestCase):
    def test_sets_bytes_and_report(self):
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
                    "OtpVersion": "29.1.1", "Total": 1, "Counts": {"Equal": 1},
                    "Modules": [{"Beam": name, "Status": status}]
                }))
                if fault == "control":
                    release.verify(reference, work, False)
                else:
                    with self.assertRaises(ValueError):
                        release.verify(reference, work, False)


if __name__ == "__main__":
    unittest.main()
