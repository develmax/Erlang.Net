"""Check the Windows collector with a complete report and isolated invalid mutations."""
from copy import deepcopy
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
NAME = "component-pending-rpc-gate-child-death"


def exercise(observation, require):
    require(observation)
    changes = {
        "Mode": "release", "Passed": False, "ActualKillIssued": False, "ReachedActualResponse": False,
        "OriginalTaskJoinedBeforeManualRelease": False, "ActualPendingCompletionContinuations": 2,
        "ChildPhysicalExit": False, "ChildPhysicalCleanup": False, "PortReclamationVerified": False,
        "OriginalPendingFault": "", "OriginalPublicFault": None, "PortReclamationFault": "   ",
    }
    rejected = []
    for field, value in changes.items():
        control = deepcopy(observation)
        row, = (case for case in control["Cases"] if case["Name"] == NAME)
        row["Result"][field] = value
        try:
            require(control)
        except ValueError:
            rejected.append(field)
        else:
            raise ValueError(f"Accepted corrupt child-death field {field}")
    return rejected


if __name__ == "__main__":
    sys.path.insert(0, str(ROOT / "tools/Validation/Erlang.AsyncMicrostateValidation"))
    from collect import require_child_death

    report = json.loads(Path(sys.argv[1]).read_bytes())
    print("Rejected changes to " + ", ".join(exercise(report, require_child_death)))
