"""Keep work-part numbers out of GitHub Actions labels and identifiers."""
import re
import unittest
from pathlib import Path

from policy import REQUIRED


class WorkflowNames(unittest.TestCase):
    def test_required_workflows_exist(self):
        root = Path(__file__).resolve().parents[3]
        for path in REQUIRED:
            self.assertTrue((root / path).is_file(), path)

    def test_actions_labels(self):
        root = Path(__file__).resolve().parents[3] / ".github" / "workflows"
        label = re.compile(r"^\s*(?:- )?(?:name|run-name|id|group):\s+|^  [\w-]+:\s*$")
        # Ignore expressions, standard digest names and standalone case counts.
        suffix = re.compile(r"[a-zA-Z]\d{3,4}(?!\d)")
        for path in sorted(root.glob("*.y*ml")):
            for index, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
                if label.match(line):
                    text = re.sub(r"\${{.*?}}|sha-?256", "", line, flags=re.I)
                    self.assertNotRegex(text, suffix, f"{path.name}:{index}")
