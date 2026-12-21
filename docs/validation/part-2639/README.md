# Part 2639 · OTP candidate checks

The source snapshot was dd992d8ef0a0d7ca25dd19f89492c257cc1280c9. The active tag remained OTP-29.1.1. The official target was [OTP-29.2.1](https://github.com/erlang/otp/releases/tag/OTP-29.2.1) at 6c3c93a67d57d665c2fe204fcf587cb22eaf328f. The cached official win64 ZIP had SHA-256 DE29FFC872567D271D1EF94A8D174DBFCD63E44700540E3130571CED09EABB8F. The local tag mirror was read without changing its checkout.

## Reproduction

Run from a PowerShell session with access to the repositories and the matching trusted ZIP and installation. For this run the SDK installed on the host was 10.0.404. The build was launched from the external scratch directory using an absolute project path. The project's 10.0.400 pin was not modified. Commands use local variables for the two roots and the untracked external cache.

```powershell
$project = "$w/tools/Build/Erlang.OtpUpdate"
$tool = "$project/bin/Debug/net10.0/Erlang.OtpUpdate.dll"
$run = "$a/otp-29.2.1"
Set-Location $a
$env:DOTNET_PROCESSOR_COUNT = '4'
dotnet build $project -v:q
Set-Location $w
& "$project/test-update.ps1" -Tool $tool -OtpGit "$a/delta" -Output $run -Archive "$a/release.zip"
& "$a/oracle/bin/escript.exe" "$project/verify-images.escript" $w "$run/full"
& "$project/test-oracle.ps1" -Stage "$run/full" -OtpHome "$a/oracle" -Output "$run/probes"
```

## Scope and failures found

- The first candidate produced matching instructions but used the old compiler version in CInf. A second comparison using the same deterministic option isolated this field across four probes. The updater now derives BeamEmissionFormat.CompilerVersion from the target release table and checks the previous constant before replacing it.
- Two development runs matched on the full import manifest, generator input hashes, primordial atoms and 175 C# files in the two pass output directories including retained boot atoms. The final full test also compares two analysis runs byte for byte. A separate single-step analysis for OTP-29.1.2 reported 101 paths.
- The tool refuses malformed versions, the current release, existing output, output within the project, and a bad release hash. No candidate is created on a digest failure. No external services or repository writes are needed for the local archive mode other than normal build outputs.
- The independently generated image comparison reads only ExpT and ImpT via OTP beam_lib. It excludes the two custom backend-selection variants. The source-based inventory includes internal exports. Equal counts alone do not prove interchangeable implementations.
- No full solution or CI matrix, managed parity suite, native integration, boot atom capture, corpus-wide binary comparison or execution on the .NET runtime was attempted. Automatic retrieval over the network was not tested end to end. No NuGet publication or remote branch operation was performed.

## Final results

The [receipt](report.json) covers 36 applications, 488 changed paths, 3,051 verified imports, 1,323 regular BEAM images, 96 recipes and 104 + 24 generator inputs. The rebuilt compiler includes 7,143 main and 1,551 ASN.1 translated functions. The [source export delta](exports.json) contains 25 additions and 14 removals. The [image audit](beam-api.tsv) found 25 added and 14 removed exports plus 117 added and 66 removed import entries. All [four probes](comparison.json) matched byte for byte after the version fix and executed on official ERTS 17.1.4. The updater regression and targeted layout checks passed.
