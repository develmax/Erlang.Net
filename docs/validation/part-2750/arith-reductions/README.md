# Integer work in live processes

Run from a clean checkout with Python 3.11 or later, a .NET 10 SDK, a
local installation of OTP 29.2.1 and the existing Release library directory.
Pass absolute paths and a new destination.

~~~powershell
$probe = 'docs/validation/part-2750/arith-reductions/verify.py'
py -3 -B $probe $Dotnet $OtpRoot $Release $NewDirectory
~~~

The one small host references the supplied libraries and does not build the
runtime. It explicitly selects managed erlang and one BEAM caller at a time.
It verifies both selections and the actual image digest. The three original
guest sources are compiled with +deterministic. The sibling
[ETS replay](../ets-reductions/run.py) supplies the same native oracle,
ETF reader, separate cost and value comparisons, and failure handling.
[The shared project helper](../seqgc/host.py) sets up a private build
directory with no package feeds.

| Selection | Profiles | Observations |
|---|---:|---:|
| arithmetic | 11 | 4,903 |
| edges | 4 | 676 |
| carries | 3 | 2,170 |

The default runs all 18 profiles. Repeat --group to choose a subset.
Each comparison includes the complete observation between the two
process_info(self(), reductions) calls, including the observation cost.
Every profile runs in fresh processes with one and two OTP schedulers
and one .NET worker setting. The native observations must match the
original recorded OTP digests. Values, reductions, total row count,
key order and complete ETF encoding must agree. Any missing row,
timeout or changed input remains a failure. Keep runs.json with the
individual ETF files, BEAM images, logs and disassemblies.

The cases exercise instructions and exported calls, neutral operations,
shifts, signs, digit carry, paired arithmetic, saturation of the reduction
slice and failure paths. The independent 156-row match specification
group belongs to [ETS](../ets-reductions/README.md). It is excluded from
the 7,749 here. The [sequence and arithmetic replay](../seqgc/README.md)
uses separate workers to test values and memory before and after collection.

These checks are for the observed 64-bit OTP 29.2.1 execution paths.
They do not establish arbitrary scheduler histories or prove general
instruction equivalence. The native sources are
[erl_arith.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_arith.c),
[the x86 arithmetic emitter](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/jit/x86/instr_arith.cpp)
and [the match-spec evaluator](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_db_util.c).
