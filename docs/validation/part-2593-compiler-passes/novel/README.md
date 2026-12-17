# Ordinary compiler controls outside the distribution

These seven modules were written after the compiler was built. The [consumer](Program.cs.txt) used only the release compiler assemblies and its source directories. It refused to start with a reference directory present. The input filenames do not occur in the set of 1,366 release paths. [Compiler receipt](client.json) and [reference receipt](reference.json) record the ordering.

| Module | Condition |
| --- | --- |
| [amber_relay](sources/amber_relay.erl) | A private function receives a list of character codes from `atom_to_list/1`. |
| [cobalt_delta](sources/cobalt_delta.erl) | Export makes the caller set open. Check `215.0` and `90.5`. |
| [tarn_sill](sources/tarn_sill.erl) | A second caller introduces floating-point values into a private function. |
| [copper_thicket](sources/copper_thicket.erl) | Five closures including an external capture are passed through a list to a fold. |
| [harbor_ridge](sources/harbor_ridge.erl) | Guarded branches share a continuation. Live data survives a remote call and an exception. |
| [quartz_cove](sources/quartz_cove.erl) | A bound binary length, a map update and two negative cases. |
| [mint_portage](sources/mint_portage.erl) | Resolve [first](first/common.hrl) before [second](second/common.hrl) for the same header name. |

The [result](summary.json) records 7/7 file outputs and 6/6 string outputs equal to deterministic OTP 29.1.1 binaries. The file API accepts the header search path. The [reference script](reference.eval) compiled each source with `binary`, `deterministic` and both include directories, then loaded and ran `probe/0` on both images. The seven files cover 37 decoded functions and 6,320 bytes. No compiler options or build profile were supplied to the candidate beyond source, location and the ordered include path.

## Reproduce in an empty scratch directory

Copy the three input directories, `Program.cs.txt` and `reference.eval` here. Use the release build of Erlang.BeamCorpus from the same commit. Set `$bin` to its output directory, `$sdkRoot` to the dotnet installation containing SDK 10.0.400 and `$otp` to the pinned Windows installation. Keep the installation out of the working directory.

```powershell
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
Copy-Item -Recurse -LiteralPath $bin -Destination tool
Copy-Item -LiteralPath Program.cs.txt -Destination Program.cs
New-Item -ItemType Directory -Path 'by-file', 'by-text' | Out-Null
$refs = Get-ChildItem "$sdkRoot/packs/Microsoft.NETCore.App.Ref/10.0.11/ref/net10.0/*.dll" |
    ForEach-Object { '/r:"' + $_.FullName + '"' }
$refs | Set-Content -Encoding utf8NoBOM refs.rsp
& "$sdkRoot/dotnet.exe" "$sdkRoot/sdk/10.0.400/Roslyn/bincore/csc.dll" /nologo /nostdlib+ /target:exe /optimize+ /deterministic /langversion:latest /out:tool/SourceChecks.dll '@refs.rsp' /r:tool/Erlang.Compiler.dll /r:tool/Erlang.Runtime.dll Program.cs
if ($LASTEXITCODE) { throw 'Consumer build failed' }
& "$sdkRoot/dotnet.exe" exec --fx-version 10.0.11 --runtimeconfig tool/Erlang.BeamCorpus.runtimeconfig.json --depsfile tool/Erlang.BeamCorpus.deps.json tool/SourceChecks.dll
if ($LASTEXITCODE) { throw 'Compilation failed' }
New-Item -ItemType Directory -Path reference | Out-Null
& "$otp/bin/erl.exe" +S 1:1 +A 1 -noshell -noinput -eval (Get-Content reference.eval -Raw)
if ($LASTEXITCODE) { throw 'Reference compilation or execution failed' }
foreach ($directory in 'by-file', 'by-text') {
    $files = Get-ChildItem "$directory/*.beam"
    $expectedCount = if ($directory -eq 'by-file') { 7 } else { 6 }
    if ($files.Count -ne $expectedCount) { throw "Incomplete selection in $directory" }
    foreach ($file in $files) {
        $left = [IO.File]::ReadAllBytes($file.FullName)
        $right = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath "reference/$($file.Name)"))
        if (![Linq.Enumerable]::SequenceEqual[byte]($left, $right)) { throw $file.Name }
    }
}
```

The first build of the consumer used a wildcard that included a native Windows library and failed with [CS0009](first-build.log) before invoking the compiler. The corrected command references only two managed application assemblies and the framework reference pack. Native libraries remain available for execution.
