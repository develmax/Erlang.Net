# ETS and reverse reduction replay

Run this from a repository checkout with a prebuilt Release directory,
Python 3.11 or later, a matching .NET 10 SDK and a local installation of
OTP 29.2.1. Use absolute paths. The output directory must be new.

~~~powershell
$probe = 'docs/validation/part-2750/ets-reductions/run.py'
py -3 -B $probe $Dotnet $OtpRoot $Release $NewDirectory
~~~

The controller builds a single small host using the existing
[direct-reference project](../../part-2748/process/inline/Probe.csproj).
Only the supplied seven Erlang libraries are used. Each DLL is hashed
before and after the run. The host selects managed erlang and ets and
loads the exact compiled fixture as a BEAM caller. Both reverse groups
and the match_spec_run/2 wrapper additionally select managed lists with
an explicit dependency from ets. The process checks the selected module
backends and the caller image digest before invoking each case.

The 12 fixture sources here preserve the original workload bytes.
The scanner programs retain their historical arithmetic_* module names.
Each caller is compiled locally with +deterministic. For each module,
the driver specializes the shared oracle template by replacing its
module identifier. The manifest pins all source, compiled image and
specialized oracle digests. The two fresh OTP runs use one and two
schedulers. The .NET observations use one logical worker setting and
an empty PATH. Process counts are recorded by lane, with no sum across
repeats.

| Groups | Rows per implementation |
|---|---:|
| short, stress, bounds, limits, spec | 2,378 |
| guest | 495 |
| changes, segments | 2,242 |
| slices, neighbors | 1,518 |
| capacity, chunks | 2,051 |
| insertbudget | 5,724 |
| rs0, rsedge | 507 |
| wrapper | 451 |
| Default total | 15,366 |

Each of the 62 selected cases runs in a fresh process. The driver checks
the number and identities of rows, records value and charge differences
separately and requires the complete ordered ETF streams to be identical.
The single reverse call retains its eight-second deadline. Other reverse
cases have thirty seconds and other suites have ninety seconds inside
the host. A comparison failure, an unexpected assembly or a timeout
keeps the run nonzero. Inspect runs.json and the individual case logs,
ETF files and BEAM disassemblies in the new directory.

For a focused rerun repeat the group option. The separate parallel
diagnostic deliberately retains the difference between the two OTP
scheduler profiles on the historical machine. It returns nonzero if
the observations diverge, including when .NET matches one of them.

~~~powershell
py -3 -B $probe $Dotnet $OtpRoot $Release $FreshReverse --group rs0 --group rsedge --group wrapper
py -3 -B $probe $Dotnet $OtpRoot $Release $FreshDiagnostic --group parallel
~~~

The comparisons cover the workloads in inputs.json. They do not
establish arbitrary concurrent ETS interleavings or native lock-stride
equivalence. The OTP sources used to design the checks are
[erl_db.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_db.c),
[erl_db_hash.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_db_hash.c),
[erl_db_tree.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_db_tree.c),
[erl_bif_lists.c](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_bif_lists.c)
and the [ets wrapper](https://github.com/erlang/otp/blob/OTP-29.2.1/lib/stdlib/src/ets.erl).
