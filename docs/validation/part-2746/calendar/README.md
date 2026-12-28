# Selectable calendar validation

The measurements in this directory cover the calendar change in isolation on Windows x64.
The base was 23118385939f97a637c9309fae7e43f3fb2e9387. The reference was the Windows
OTP 29.2.1 installation and the matching OTP-29.2.1 source at
6c3c93a67d57d665c2fe204fcf587cb22eaf328f. The .NET SDK was 10.0.400.
The retained calendar.beam matched the installed calendar.beam byte for byte.

## Source and change

* lib/stdlib/src/calendar.erl defines the 36 public signatures, date conversions,
  Gregorian arithmetic, RFC 3339 parsing and formatting, option handling and error sites.
  The managed implementation uses BigInteger, existing lists and proplists and Erlang
  clock primitives. DateTime alone cannot represent year zero, negative dates or the
  full integer domain. No third-party package was added. The upstream license and
  attribution accompany the port.
* erts/emulator/sys/win32/sys_time.c lines 300–349, 467–473, 483–602, 675–742,
  erts/emulator/beam/erl_time_sup.c lines 1735–1849 and
  erts/preloaded/src/erlang.erl around line 13514 explain the local time and exception
  boundaries. Windows OTP applies the active zone rule to historical dates. The shared
  runtime now selects the active Windows rule and recognizes the Windows zone IDs used
  in these tests.
* Before this change managed startup rejected calendar. Running retained calendar.beam
  on .NET gave 04:00 for midnight UTC on 1 July 2003 and 1 July 2013 on the Russian
  Standard Time host. OTP and both final selections gave 03:00. Tests include DST
  overlaps, gaps, malformed inputs, leap years, out-of-range years, subsecond rounding,
  malformed option lists and the Pacific year-9999 boundary.

## Observations

Both selections explicitly declare erlang, lists and proplists. Only the BEAM selection
receives calendar.beam. Neither calendar receipt uses registry imports. Dependency
rejection and absence of automatic fallback are covered in the permanent tests.

| Windows child profile | Stable rows | Local rows | Errors in 713 rows | Direct managed-only rows |
| --- | ---: | ---: | ---: | ---: |
| Host, Russian Standard Time | 564 | 149 | 191 | 713 |
| W. Europe Standard Time | 564 | 149 | 195 | 713 |
| Pacific Standard Time | 564 | 149 | 191 | 713 |

The 564 stable rows repeat on each profile. The scripts set TZ only in the child
processes. All three profiles matched OTP on both selections including every worker
exception class, reason and complete stack. Pair.cs executes the BEAM observer,
checks the returned and delivered observations and compares the full ETF files. The
fixed seed corpus adds 598 Gregorian and 537 RFC 3339 rows in the host profile.
The managed-contracts audit adds three live witnesses per selection for local_time/0,
universal_time/0 and iso_week_number/0. These test clock bounds, without assuming
simultaneous samples from independent VMs. See results.json for the isolated regression
selection and audit, and paired.json for SHA-256 identities.

The unmodified lib/stdlib/test/calendar_SUITE.erl was compiled with +deterministic.
The scripts call all 17 test functions from all/0 plus suite setup and teardown.
These are direct test function runs without a Common Test controller. The suite
assumes Central European time. Running the reference on the default Russian profile
first gave 16 of 17, with the expected 13:00 UTC versus actual 11:00 for a January
2003 local conversion. In the W. Europe Standard Time profile all 17 passed on ERTS,
on .NET with managed calendar and on .NET with original calendar. The test suite and
os:type/0 run as original BEAM on .NET. The os module uses explicit registry imports.
This suite run is separate from the managed-only check.

## Managed-only check

The strict build used a source copy with the managed-only guard changes and no
original OTP source tree or BEAM execution engine. The assembly and targets hashes
are in managed.json. The oracle ran in a different process. Each .NET child started
with an empty executable search path and only the input ETF in addition to the build
output. CalendarManaged.cs checks the absence of the BEAM engine, BEAM files and
pinned OTP resources, selects four managed modules with ManagedOnly enabled, verifies
the receipt and all 36 signatures and calls AssertManagedOnly after execution.
Each profile passed all 713 direct comparisons and three live clock witnesses.

For errors direct.escript starts the actual calendar MFA as the OTP process entry
point and captures the entire DOWN exception stack. This preserves the difference
between direct calls and calls with an observer frame. No frames are removed.

## Replay

Run from the repository root on Windows with the selected SDK first on PATH. Set
$dotnet, $otp, $source and $evidence to the SDK executable, OTP installation, OTP
Git checkout containing the tag, and this evidence directory. Use a fresh Release
output folder. The managed check accepts an optional fourth argument pointing to an
isolated source root. Omit it for the integrated source tree.

~~~powershell
$env:DOTNET_PROCESSOR_COUNT = '2'
$release = Join-Path $PWD 'artifacts/calendar-release'
& $dotnet build tests/Erlang.Tests/Erlang.Tests.csproj -c Release -m:1 -p:UseSharedCompilation=false -o $release
python "$evidence/run.py" $release $dotnet $otp $source
python "$evidence/managed.py" $dotnet "$otp/bin/escript.exe" docs/validation/part-2745/managed/NoOriginal.targets
./tools/validate-managed-contracts.ps1 -Installation $otp
~~~

Fresh run directories under artifacts retain direct and worker ETF observations and
suite outputs. Binary hashes depend on the build and checkout, and local observations
depend on the active host zone. The measured scope does not establish parity for all
Windows rules, unavailable time zones, clock changes during a call or other operating
systems.
