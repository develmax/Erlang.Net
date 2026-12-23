import unittest
from unittest.mock import patch
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile
import delivery


class DeliveryTests(unittest.TestCase):
    def test_versions(self):
        self.assertEqual("1.20.0", delivery.version_of("v1.20.0"))
        for bad in ["1.0.0", "v1.0", "v01.2.3", "v1.0.0-beta", "v65535.0.0", "v1.0.0/extra"]:
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                delivery.version_of(bad)

    def test_restore_after_error(self):
        sdk = delivery.INTEGRATION / "Erlang.Net.Sdk/Sdk/Sdk.targets"
        original = sdk.read_bytes()
        with self.assertRaises(RuntimeError):
            with delivery.stamped("3.2.1"):
                self.assertIn(b"[3.2.1]", sdk.read_bytes())
                raise RuntimeError("compiler failed")
        self.assertEqual(original, sdk.read_bytes())

    def test_missing_package(self):
        with TemporaryDirectory() as folder, patch.object(delivery, "FEED", Path(folder)):
            with self.assertRaisesRegex(ValueError, "Missing packages"):
                delivery.verify_feed("1.2.3")

    def test_inconsistent_vsix(self):
        with TemporaryDirectory() as folder:
            path = Path(folder) / "code.vsix"
            with ZipFile(path, "w") as archive:
                archive.writestr("extension.vsixmanifest", '<PackageManifest><Identity Version="1.2.3"/></PackageManifest>')
                archive.writestr("extension/server/Erlang.LanguageServer.dll", b"")
                archive.writestr("extension/package.json", '{"version":"1.2.2"}')
            with self.assertRaisesRegex(ValueError, "Code extension"):
                delivery.check_vsix(path, "1.2.3", True)


if __name__ == "__main__":
    unittest.main()
