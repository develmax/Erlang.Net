from pathlib import Path
import subprocess

def route(work, name):
    path = work / name
    (path/"changes").mkdir(parents=True)
    (path/"changes/plain").touch(exist_ok=False)
    return path

def verify(path):
    result = sorted(p.relative_to(path/"changes").as_posix() for p in (path/"changes").rglob("*"))
    if result != ["a","a/b","c","c/d","c/d/e","f","plain"]:
        raise RuntimeError(f"Unexpected on-disk directory effects {result}")
    if not (path/"changes/plain").is_file():
        raise RuntimeError("The original regular file was replaced")
    return result

def prepare(otp,work,env):
    live = work / "live"
    live.mkdir()
    for path in ("nested/inner","src/nested","ebin","priv","c_src","asn1"):
        (live/path).mkdir(parents=True)
    for path in ("ko.txt","fb.txt","nested/inner/deep.txt","nested/ab.text",
                 "файл.text","[literal]","a@e","a@@e",".hidden","src/nested/sample.erl",
                 "ebin/parser.yrl","c_src/native.c","ebin/build.src","asn1/schema.asn1"):
        (live/path).write_bytes(b"filelib-test\n")
    link = "yes"
    try:
        (live/"alias").symlink_to("nested",target_is_directory=True)
    except OSError as error:
        if getattr(error,"winerror",None) != 1314:
            raise
        link = "no"
    cwd = route(work,"Erlang")
    subprocess.run([otp/"bin/escript.exe",Path(__file__).with_name("host.escript"),live,
                    work/"host.etf",link],cwd=cwd,env=env,check=True,timeout=90)
    return {"symlink":link,"effects":verify(cwd)}
