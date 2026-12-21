"""Check BEAM file naming, strict imports and late publication independently of P1."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

import beam_diagnostics

erl, cli, feed = [Path(p).resolve(strict=True) for p in sys.argv[1:]]
here = Path(__file__).resolve().parent
root = Path(tempfile.mkdtemp(dir=Path('artifacts').resolve()))
shutil.copy(here.parent / 'Probe.csproj', root)
for file in ['Program.cs', 'ImportDiagnostics.cs', 'ImportAtoms.cs']:
    shutil.copy(here / file, root)


def run(*args, expected=0):
    result = subprocess.run(args, cwd=root, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                            text=True, errors='replace', timeout=120)
    if result.returncode != expected:
        sys.exit(result.stdout[:2000] or str(result.returncode))
    return result.stdout


def otp(expr):
    return run(erl, '+S', '2', '-noshell', '-eval', expr + ',halt().')


alias = root / 'alias.erl'
alias.write_text('-module(declared).\n-export([value/0]).\nvalue()->ok.\n')
otp('error=compile:file(alias,[deterministic])')
for options in [[], ['-pa', '.'], ['-pz', '.']]:
    message = run(cli, 'compile-beam', alias, 'out.beam', *options, expected=1)
    if 'source basename' not in message or (root / 'out.beam').exists():
        sys.exit(beam_diagnostics.EXPECTED_REJECTION)
    print('rejected renamed file', *options)
alias.write_text(alias.read_text().replace('-export', '-compile(no_error_module_mismatch).\n-export'))
otp('{ok,declared}=compile:file(alias,[deterministic])')
run(cli, 'compile-beam', alias, 'out.beam')
if (root / 'out.beam').read_bytes() != (root / 'alias.beam').read_bytes():
    sys.exit(beam_diagnostics.OVERRIDE_DIFFERS)
print('explicit override matched OTP bytes')

(root / 'consumer.erl').write_text(
    '-module(consumer).\n-export([value/0]).\n'
    'value()->try provider:fetch(42) catch error:undef -> missing end.\n')
(root / 'provider.erl').write_text(
    '-module(provider).\n-export([fetch/1]).\nfetch(42)->present.\n')
otp('{ok,consumer}=compile:file(consumer),missing=consumer:value(),'
    '{ok,provider}=compile:file(provider),present=consumer:value()')
for name in ['consumer', 'provider']:
    run(cli, 'compile-beam', name+'.erl', name+'.beam')
run('dotnet', 'build', 'Probe.csproj', '-m:1', '--source', feed, '--packages', root/'packages')
print(run('dotnet', 'bin/Debug/net10.0/Probe.dll').strip())
