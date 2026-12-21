# Windows OTP 29.1.1 library comparison

Used the [differential runner](../../../tools/Validation/differential/README.md) with SDK 10.0.404, local CLI and SDK packages. Each application directory has a distinct macro value. The baseline uses the previous Part 2628 binaries. The updated packages are identified in [report.json](report.json).

```powershell
py -3 tools/Validation/differential/includes.py $erl $cli $feed
py -3 tools/Validation/differential/run.py $erl $cli $feed
py -3 tools/Validation/differential/table.py "$run/report.json"
```

[Before](before.json) 6/16. [After](includes.json) 16/16. Both BEAM hosts use the same compiled file. Each success below includes identical bytes and return values on ERTS, generated C# and BEAM on .NET. Rejection requires a matching diagnostic and no output.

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

[P1](table.md) passed 30/30 per mode. P0 passed all six consumer values and four rejection checks using test-cli-files.ps1 with the isolated installed tool path and local feed.

```
plain 41
relative 42
nested 43
library 44
conditional 45
quoted {atom,1,foo}
```
