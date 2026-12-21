# Windows OTP 29.1.1 library roots and archives

Used SDK 10.0.404, Python 3.12, the installed CLI and a local SDK feed. The [P1 report](report.json) records package hashes. Run from the checkout with the [differential setup](../../../tools/Validation/differential/README.md).

```powershell
py -3 -B tools/Validation/differential/includes.py $erl $cli $feed
py -3 tools/Validation/differential/run.py $erl $cli $feed
py -3 tools/Validation/differential/table.py "$run/report.json"
```

[All 38 checks](includes.json) matched. The 30 compiled images matched OTP bytes and returned the same term on ERTS, generated C# and BEAM on .NET. Eight rejected with include diagnostics and no artifact. The first-root and archive overlay cases also emitted identical images through both hosted paths (-pa and -pz).

OTP code_server chooses the bundle within each root before checking ebin. The first usable root supplies the application. OTP epp calls code:lib_dir/1 and file:open/2. An archive can supply ebin while the matching unpacked application directory supplies the header. A missing header does not restart the search. The probe uses distinct values inside the archive and on disk.

| Case | Selected header | Result |
|---|---|---|
| unique | garden-1 | 51 |
| ambiguous | garden-2 | 52 |
| exact | garden-2 | 53 |
| hyphen | — | rejected |
| underscore | herb_pot-1 | 51 |
| numeric | garden-1.10 | 51 |
| prefix | garden-2.0 | 52 |
| wide | garden-100000000000000000000 | 51 |
| deep | garden-3.1.2.3.10 | 51 |
| tie | garden-1.2 | 52 |
| zero | garden-0 | 51 |
| suffix | garden-2-beta | 52 |
| dotted | garden-1..10 | 51 |
| no_header | — | rejected |
| no_ebin | — | rejected |
| local | local | 99 |
| first_root | first/garden-1 | 41 |
| nested_roots | second root/toolshed-2 | 62 |
| reversed_roots | second root/garden-9 | 49 |
| explicit_roots | first/garden-1 | 41 |
| missing_root | second root/garden-9 | 49 |
| no_code | second root/garden-9 | 49 |
| explicit_missing | — | rejected |
| no_fallback | — | rejected |
| root_versions | first/garden-3 | 43 |
| archive_only | — | rejected |
| archive_shadows | — | rejected |
| archive_wins | — | rejected |
| archive_overlay | first/garden-2 | 42 |
| short_overlay | first/garden-2 | 42 |
| plain_overlay | first/garden | 40 |
| explicit_archive | first/garden-2 | 42 |
| directory_wins | first/garden-3 | 43 |
| equal_version | first/garden-2 | 42 |
| invalid_archive | second root/garden-9 | 49 |
| wrong_subdir | second root/garden-9 | 49 |
| archive_no_code | second root/garden-9 | 49 |
| empty_ebin | first/garden-2 | 42 |

[P1](table.md) passed 30/30 per mode. P0 passed six consumer values and four rejection checks using test-cli-files.ps1 with an isolated tool path and local feed. A separate API check used the first_root source and native zlib from the build. Both compilers honored the environment for ordinary compilation, accepted an explicit root with a release profile and rejected the same profiled input when only the environment supplied the root.

```
plain 41
relative 42
nested 43
library 44
conditional 45
quoted {atom,1,foo}
```
