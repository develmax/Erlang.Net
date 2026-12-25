"""Extract live words from GC traces and compare complete report snapshots separately."""
import re
import subprocess


def compare(escript, source, work, command, parse):
    template = (source / "gc.escript").read_text()
    for width in range(10):
        # Use static expressions. Calling a tuple builder in the child changes
        # both the allocation sequence and the number of function entries.
        expr = "Own" if width == 0 else "{Own" + ",ok" * (width - 1) + "}"
        if width == 2:
            expr = "{report,Own}"
        code = template.replace("Parent ! {report,Own}", "Parent ! " + expr)
        code = code.replace("{report,Own}<-Reports", expr + "<-Reports,is_list(Own)")
        script = work / f"shell-{width}.escript"
        script.write_text(code)
        capture = subprocess.check_output([escript, script], text=True)
        (work / f"shell-{width}.txt").write_text(capture)
        traces = [line for line in capture.splitlines() if line.startswith("[{")]
        young = [int(re.search(r"gc_minor_end,\[(\d+),610,46,", line)[1]) for line in traces[:2]]
        if len(young) != 2 or len(set(young)) != 1:
            raise SystemExit(f"Unstable survivor profile for width {width}")
        actual = subprocess.check_output(command + ["send", "--width", str(width)], text=True)
        reference = parse(capture)
        observed = parse(actual)
        if observed != reference:
            raise SystemExit(f"Width {width} OTP {reference}, managed {observed}")
        print(f"width {width} young {young[0]} matched {len(reference)} snapshots", flush=True)
