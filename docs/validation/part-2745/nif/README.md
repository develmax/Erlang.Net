# NIF call sites and errors on Windows

Run from the repository root with the .NET 10.0.400 SDK, Python 3.12 and the installed OTP 29.2.1 oracle. The release directory must contain the build of Erlang.Tests and its project references.

```powershell
& $dotnet build tests/Erlang.Tests/Erlang.Tests.csproj -c Release -m:1 -o "$PWD/artifacts/tests"
& $python "$evidence/run.py" artifacts/tests $dotnet $escript
```

The script recompiles the checked-in fixture with `erlc +deterministic`, checks its BEAM bytes, runs the oracle in a fresh directory and compares the entire resulting ETF file with each CLR route. It checks assembly locations and input hashes. The paths target a nonexistent directory. No third-party library or initializer participates in the probe.

The 41 rows contain 27 direct filename cases and seven alternative calls with two paths each. They include UTF-8, Latin-1 fallback, a supplementary character, malformed terms, embedded zeroes, DLL suffixes and lengths around the 4092-byte Windows boundary. The compared data contains the inputs and full results. For exceptions it contains class, reason and first frame. Native diagnostics follow the host locale. The recorded digest is specific to the test host. The comparator uses fresh OTP bytes.

| Stage | AST | Generated C# | Original BEAM on .NET |
| --- | ---: | ---: | ---: |
| Before | 20/41 | 20/41 | 19/41 |
| Runtime changes | 35/41 | 35/41 | 41/41 |
| Runtime and compiler changes | 41/41 | 41/41 | 41/41 |

The Release build completed with zero warnings and errors. All 196 selected regression cases passed. Their names are in [results.json](results.json).

The compiler folds literal calls as in OTP 29.2.1 `lib/compiler/src/sys_core_fold.erl`. A computed target, a passed-in fun or a computed argument list remains indirect. ERTS validates embedded zeroes before the platform branches in `erts/emulator/beam/erl_unicode.c` (2058–2124). The driver and NIF entry points use that conversion. See `erts/emulator/beam/erl_bif_ddll.c` (261–272), `erts/emulator/beam/erl_nif.c` (4530–4797), `erts/emulator/sys/win32/erl_win_sys.h` (64) and `erts/emulator/sys/win32/erl_win32_sys_ddll.c` (76–112, 162–170, 210–245).

This evidence leaves open native ABI and lifecycle coverage, actual initializers, upgrades, other platforms and locales, full caller stack tails and broader compiler constant propagation. The historical Unix filename probe has a different first-NUL expectation. That sealed record does not certify the current Erlang-facing behavior.
