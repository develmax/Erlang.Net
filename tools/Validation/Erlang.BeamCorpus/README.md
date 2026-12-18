# Compare Erlang sources with the Windows OTP release

[Erlang.BeamCorpus](Program.cs) compiles a selected set of files with the [C# implementation of the Erlang compiler](../../../src/Compiler/Erlang.Compiler/Compilation/README.md). It enumerates reference paths to define the scope. After compilation it reads the original BEAM and compares both spans in full. The report keeps compiler errors, source rejections and unsupported inputs separate. A chunk summary helps diagnose a mismatch.

## Inputs

- `$otp` is a read-only Windows OTP 29.1.1 installation including source files, headers and BEAM files. A companion source for assembly input provides abstract code.
- `$publicKey` holds generated ASN.1 inputs from the pinned public_key build. `$headers` contains the supplemental OTP source files used by include lookup and documentation. Keep both directories separate from the installation and from the output. [Input hashes](../../../docs/validation/part-2593-compiler-passes/corpus/inputs.json) identify the measured inputs.
- `$work` is a new output directory. Use the [12 controls](../../../docs/validation/part-2593-compiler-passes/corpus/original12.txt), the [78-path comparison](../../../docs/validation/part-2593-compiler-passes/corpus/pr150.txt), or the complete list below. The manifest is one path per line relative to the installation. Use a fresh directory for every measurement.

## Run at the repository root

```powershell
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:ERLANG_BEAM_CORPUS_SAVE_ALL = '1'
$env:ERLANG_BEAM_CORPUS_PROGRESS = '1'
$env:ERLANG_BEAM_CORPUS_TIMINGS = '1'
New-Item -ItemType Directory -Path $work -ErrorAction Stop | Out-Null
$project = 'tools/Validation/Erlang.BeamCorpus'
$scope = 'docs/validation/part-2593-compiler-passes/corpus'
dotnet build $project -c Release -m:1
if ($LASTEXITCODE) { throw 'Corpus build failed' }
dotnet exec --fx-version 10.0.11 "$project/bin/Release/net10.0/Erlang.BeamCorpus.dll" `
    $otp "$work/report.json" $publicKey $headers --modules-file "$scope/all.txt" --jobs 3
if ($LASTEXITCODE) { throw 'Inspect the corpus report' }
py -3 "$scope/verify.py" $otp "$work/report.json.generated"
if ($LASTEXITCODE) { throw 'Independent comparison failed' }
```

The independent verifier requires exactly the 1,366 release paths. Use it only with the complete list. It checks reference hashes, rejects shared files, and reports exact `Code` and whole-image equality separately. Each invocation compiles its inputs afresh. Output files and the progress journal only record results.

## Build settings

[Release profiles](OtpWindowsReleaseProfiles.cs) describe the application build, including version macros, source identities, prebuild exclusions, include order and flags. [ASN.1 source generation](OtpAsn1Source.cs) writes missing BER input under a private directory next to the report. The BER generator supports the exercised schema constructs. Keep generator coverage separate from language and VM coverage. A new Erlang module can also use the compiler directly with its own options.

## GitHub Actions

[Windows OTP BEAM SHA-256](../../../.github/workflows/beam-sha256.yml) runs alongside the other workflows. Four independent jobs use longest-first scheduling by recorded compiler time, balancing the least loaded queue first. Each runner uses three workers. The schedule cannot change membership. Each job publishes its exact queue, reference and candidate hashes, progress and timings.

For an uncached local run use PowerShell 7 on Windows with the pinned .NET SDK, Python launcher, official installation and Git objects for OTP-29.1.1. Run ./tools/Validation/Erlang.BeamCorpus/Test-Release.ps1 -Installation $otp -OtpRepository ../otp -Work $work with a new output directory. Use -Shard 1 through -Shard 4 to reproduce one job. Omitting the parameter selects all 1,366 files.
