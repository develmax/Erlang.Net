param([Parameter(Mandatory)][ValidateSet('parent','candidate')][string]$Mode)
$ErrorActionPreference='Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='0'
$p=Split-Path $PSScriptRoot
$ref='D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/library376-official-compiler/installed'
$provider="$PWD/artifacts/parity-managed-parse-transform-2063/expanded-provider/bin/Release/net10.0/Erlang.ExpandedCompilerPasses.dll"
$bin=if($Mode -eq 'parent'){"$p/ets-integer-release-2076/tool-bin"}else{"$PSScriptRoot/tool-bin"}
$env:DOTNET_gcServer='1'
$env:DOTNET_GCHeapCount='2'
$env:ERLANG_BEAM_CORPUS_SAVE_ALL='1'
$env:ERLANG_BEAM_CORPUS_PROGRESS='1'
$env:ERLANG_BEAM_CORPUS_TIMINGS='1'
$run=Join-Path $PSScriptRoot "$Mode-corrected"
if(Test-Path -LiteralPath $run){throw 'Fresh output required'}
New-Item -ItemType Directory -Path "$run/tmp" -Force | Out-Null
$env:TEMP="$run/tmp"
$env:TMP=$env:TEMP
$before=Get-Date
& "$p/sdk/dotnet.exe" "$bin/Erlang.BeamCorpus.dll" $ref "$run/report.json" "$p/public-key-generated" "$p/pinned-inputs-full" --modules-file "$PSScriptRoot/corrected-modules.txt" --jobs 1 --pass-provider $provider 1> "$run/stdout.log" 2> "$run/stderr.log"
$e=$LASTEXITCODE
@{Exit=$e;Start=$before.ToString('o');Seconds=((Get-Date)-$before).TotalSeconds;Compiler=(Get-FileHash "$bin/Erlang.Compiler.dll").Hash;Provider=(Get-FileHash $provider).Hash} | ConvertTo-Json | Set-Content "$run/receipt.json"
exit $e
