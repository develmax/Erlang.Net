param([string]$Variant,[string]$Bin,[string]$Scope=$null)
$ErrorActionPreference='Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='0'
$p='D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118'
$ref='D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/library376-official-compiler/installed'
$run=Join-Path $PSScriptRoot $Variant
if(Test-Path -LiteralPath $run){throw 'Fresh output required'}
New-Item -ItemType Directory -Path "$run/tmp" -Force | Out-Null
$env:TEMP="$run/tmp"
$env:TMP=$env:TEMP
$env:DOTNET_gcServer='0'
$env:DOTNET_GCHeapCount='1'
$env:ERLANG_BEAM_CORPUS_SAVE_ALL='1'
$env:ERLANG_BEAM_CORPUS_PROGRESS='1'
$env:ERLANG_BEAM_CORPUS_TIMINGS='1'
if(!$Scope){ $Scope="$PSScriptRoot/modules.txt" }
$begin=Get-Date
& "$p/sdk/dotnet.exe" "$Bin/Erlang.BeamCorpus.dll" $ref "$run/report.json" "$p/public-key-generated" "$p/pinned-inputs-full" --modules-file $Scope --jobs 2 1> "$run/stdout.log" 2> "$run/stderr.log"
$e=$LASTEXITCODE
@{Started=$begin.ToString('o');Seconds=((Get-Date)-$begin).TotalSeconds;Exit=$e;Compiler=(Get-FileHash "$Bin/Erlang.Compiler.dll").Hash;Scope=(Get-FileHash $Scope).Hash} | ConvertTo-Json | Set-Content "$run/receipt.json"
exit $e


