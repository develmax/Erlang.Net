"""Reproduce process admission and local trace observations with Windows OTP 29.2.1."""
from hashlib import sha256
from pathlib import Path
import json
import os
import subprocess
import sys

here = Path(__file__).resolve().parent
images = here.parents[3] / "tests/Erlang.Tests/Resources/Beam"
otp = Path(sys.argv[1]).resolve(strict=True)
out = Path(sys.argv[2]).resolve()
if not __debug__ or (otp / "releases/29/OTP_VERSION").read_text().strip() != "29.2.1":
    raise ValueError("Use Python without -O and the pinned release")
out.mkdir(parents=True, exist_ok=False)


def fingerprint(file):
    return sha256(file.read_bytes()).hexdigest().upper()


fixtures = {
    "beam_fixture_local": "A39D312185ADDF60EA56B93CB2648725377A5D90B7BAE1E8CCB1DCE2144270DB",
    "beam_fixture_closure": "FD49A3886DB38D91D5C65D92C16C03A637E5F12F8BDA5239F9DDAB907111C82C",
    "beam_fixture_closure_changed677": "A6A50CC157D7342166BAD2EDF5943A091EDCFDDD66D3204E3C9DFA748A997804",
}
expected = {
    "new": "9D64432FCAF74F3368840D77371ED58B30B16748E4AB2808C77A6157C9AEBEB0",
    "same": "9A22E078FA1F462951A9D1EF137A6B5DC004C5680A6914F3885C762DFC19C49A",
    "changed": "B0417FB2F627B11C7BB68820CA2814676DD6E85922FB5C998D2E4C7AAC895F27",
    "sessions": "9A27D4CE47832E3D182E99FFC589504471CBC681FEDF065F31776A0C53D4E462",
}
for stem, pinned in fixtures.items():
    assert fingerprint(images / (stem + ".beam")) == pinned
guest = here / "tracenew/trace_spawn_guest.erl"
receipts = {}
for n in (1, 2):
    work = out / ("n" + str(n))
    work.mkdir()
    env = dict(os.environ, ERL_FLAGS=f"+S {n}:{n} +SDcpu 1:1 +SDio 1 +A 1")
    subprocess.run([otp / "bin/erlc.exe", "-o", work, guest], cwd=work, env=env, timeout=40, check=True)
    results = {}
    for key, digest in expected.items():
        script = here / ("tracenew" if key == "new" else "tracelocal")
        script /= "sessions.escript" if key == "sessions" else "inspect.escript"
        target = work / (key + ".etf")
        params = [work, target] if key == "new" else [images, target, "same" if key == "sessions" else key]
        with (work / (key + ".log")).open("xb") as log:
            subprocess.run([otp / "bin/escript.exe", script, *params], cwd=work, env=env, timeout=60,
                           stdout=log, stderr=subprocess.STDOUT, check=True)
        actual = fingerprint(target)
        assert actual == digest, (key, actual)
        results[key] = {"driver": fingerprint(script), "terms": actual}
    receipts[n] = results
report = dict(images=fixtures, guest=fingerprint(guest), otp="29.2.1", profiles=receipts)
(out / "trace.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print("Matched all four native captures at both scheduler counts.")
