from pathlib import Path
import subprocess
from shutil import copyfile

def prepare(otp, folder, source, environment, mode):
    (folder/"filelib_SUITE.erl").write_bytes(source)
    (folder/"Erlang").mkdir()
    env = dict(environment,ERL_FLAGS="+S 2:2 +A 2")
    extra = []
    if mode == "groups":
        copyfile(Path(__file__).with_name("filelib_groups.erl"),folder/"filelib_groups.erl")
        extra = ["+export_all","filelib_groups.erl"]
    subprocess.run([otp/"bin/erlc.exe","+deterministic",*extra,"filelib_SUITE.erl"],
                   cwd=folder,env=env,check=True,timeout=60)
    subprocess.run([otp/"bin/escript.exe",Path(__file__).with_name("suite.escript"),mode],
                   cwd=folder,env=env,check=True,timeout=120)
