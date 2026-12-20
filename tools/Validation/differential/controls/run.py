"""Compare independent lifecycle and large initializer probes with native OTP."""
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

erl, cli, feed = [Path(p).resolve(strict=True) for p in sys.argv[1:]]
here = Path(__file__).resolve().parent
root = Path(tempfile.mkdtemp(dir=Path('artifacts').resolve()))
print(root, flush=True)
os.environ.update(TEMP=str(root), TMP=str(root), DOTNET_CLI_HOME=str(root))
for file in ['Host.cs', 'Probe.csproj']:
    shutil.copy(here.parent / file, root)
for fixture in here.glob('*.erl'):
    shutil.copy(fixture, root)
count = 6000
(root / 'large.erl').write_text('-module(large).\n-export([value/0]).\n'
    + f'value() -> {{lookup(0),lookup({count//2}),lookup({count-1})}}.\n'
    + ';\n'.join(f'lookup({i}) -> {{{i},item}}' for i in range(count)) + '.\n')

def run(*args):
    r = subprocess.run(args, cwd=root, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                       text=True, errors='replace', timeout=120)
    if r.returncode:
        sys.exit(r.stdout[:2000] or str(r.returncode))
    return r.stdout

for name in ['lifecycle', 'config_check', 'start_check', 'shutdown_check', 'io_check', 'root_exit_check', 'failed_start_check', 'prep_state_check', 'pending_check', 'large']:
    run(cli, 'compile', name+'.erl', name+'.g.cs')
run('dotnet', 'build', 'Probe.csproj', '-m:1', '--source', feed, '--packages', root/'packages')
for name in ['lifecycle', 'config_check', 'start_check', 'shutdown_check', 'io_check', 'root_exit_check', 'failed_start_check', 'prep_state_check', 'pending_check', 'large']:
    for mode in (['clr', 'selected-clr'] if name != 'large' else ['clr']):
        log = run('dotnet', 'bin/Debug/net10.0/Probe.dll', mode, name)
        encoded = re.search(r'^ETF (\S+)', log, re.M)[1]
        run(erl, '+S', '2', '-noshell', '-eval',
            f'{{ok,{name}}}=compile:file({name}),true={name}:value()=:=binary_to_term(base64:decode("{encoded}")),halt().')
        print(name, mode, 'matched OTP', flush=True)
