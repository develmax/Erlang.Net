# Sequence and arithmetic replay

The default run repeats 14 profiles from a clean repository checkout
against an existing Release directory. Python 3.11 or later, a matching
.NET 10 SDK, a local OTP 29.2.1 installation and a local OTP Git checkout
are required. Pass absolute paths. The directory supplied to --root
must already exist. Each invocation creates its own artifacts directory
below it and prints the path of the evidence.

~~~powershell
$driver = 'docs/validation/part-2750/seqgc/integrated.py'
py -3 -B $driver $Dotnet $OtpRoot $Release --otp $OtpGit --root $Work
~~~

The original test source is obtained from the local object
OTP-29.2.1:lib/stdlib/test/lists_SUITE.erl and verified against its
SHA-256 digest. The command uses no network fetch. Every other default
profile can also be selected individually without the Git checkout.

| Profile | Scope per applicable provider |
|---|---|
| identity | Four origins, 40 observations of integer ownership |
| arithmetic | Eight operators, 252 observations before and after collection |
| ranges | 192 observations of signed integer sequences and boundary widths |
| fraction | 168 observations of uneven steps, signs, widths and remainders |
| pair, private | 128 observations each, multiplication and addition with distinct uses |
| division | 210 observations of quotient and remainder |
| sequence | 105 live generation snapshots plus boundaries, errors, cancellation and heap limits |
| sites | Call and error locations with the original reserved heap |
| actors | Fresh, medium and reserved workers with the caller already loaded |
| original | Six unmodified lists_SUITE cases including otp_7230 |
| hibernate | Ten caller and ownership cases |
| types | 8,670 admission projections |
| fconv | 565 conversion cases at each of two .NET worker settings |

The sequence and arithmetic programs compile each guest with OTP.
A managed lists provider still has a BEAM caller. The original provider
runs the OTP lists image on .NET. The execution modes are recorded
separately from the native OTP runs. The native arithmetic and list
controls run under one and two schedulers. All profiles retain the
original per-case deadlines, and mismatches remain failures.

The host uses [the existing reference-only project](../../part-2748/process/inline/Probe.csproj)
and references the supplied Release libraries. It does not rebuild
Erlang.Net. The seven numeric profiles share a single compiled
controller. Keep the complete output directory when moving results,
as their per-profile receipts refer to the first host by sibling name.
The other primary inputs are the repository's [sequence](../../../../tests/Erlang.Tests/Resources/Beam/seq_probe.erl)
and [call site](../../../../tests/Erlang.Tests/Resources/Beam/seq_sites.erl)
fixtures, the original [inline hibernation replay](../../part-2748/process/inline/run.py)
and the [float conversion fixtures](../../part-2747/fconv/).

The main report is summary.json. Exit 0 requires complete agreement for
all selected profiles. A complete disagreement returns 1. An incomplete
run returns 2 or a setup error. Compare individual case reports and the
retained ETF terms for claims about values, aliases and heap generations.
A correct endpoint alone does not establish a matching heap history.
Whole-module equivalence and arbitrary concurrent schedules are outside
these observations.

## Focused and diagnostic selections

The diagnostic variants retain the independent cold and unreserved
measurements. Their callers have different initial conditions from the
primary profiles. They can exit nonzero even when the reserved controls
pass. The optional paired-tests profile requires Erlang.Tests.dll and
runs the 77 existing test names with an explicit partial report.

~~~powershell
py -3 -B $driver $Dotnet $OtpRoot $Release --root $Work --profiles sequence sites actors
py -3 -B $driver $Dotnet $OtpRoot $Release --root $Work --profiles identity arithmetic ranges fraction pair private division
py -3 -B $driver $Dotnet $OtpRoot $Release --root $Work --profiles cold unreserved
py -3 -B $driver $Dotnet $OtpRoot $Release --root $Work --profiles paired-tests
~~~

To recheck an existing matrix without invoking either VM, supply a
profile and its raw artifact directory. The assembly inputs, compiler
settings and recorded worker files must match the selected probe.

~~~powershell
py -3 -B $driver $Dotnet $OtpRoot $Release --root $Work --inspect "sequence=$PreviousSequence"
~~~
