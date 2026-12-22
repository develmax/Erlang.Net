param(
    [Parameter(Mandatory)][string]$Stage,
    [Parameter(Mandatory)][string]$OtpHome,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$stageRoot = (Resolve-Path -LiteralPath $Stage).Path
$homeRoot = (Resolve-Path -LiteralPath $OtpHome).Path
$report = Get-Content -LiteralPath "$stageRoot/report.json" -Raw | ConvertFrom-Json
$major = $report.tag.Substring(4).Split('.')[0]
$version = (Get-Content -LiteralPath "$homeRoot/releases/$major/OTP_VERSION" -Raw).Trim()
if (!$report.compilerBuilt -or "OTP-$version" -cne $report.tag) { throw 'Wrong oracle or incomplete build' }
if (Test-Path -LiteralPath $Output) { throw 'Use a fresh output directory' }
$root = (New-Item -ItemType Directory -Path $Output).FullName
New-Item -ItemType Directory -Path "$root/reference","$root/candidate" | Out-Null
$cli = "$stageRoot/candidate/tools/Build/Erlang.Tool/bin/Debug/net10.0/Erlang.Tool.dll"
$fields = (1..255 | ForEach-Object { "f$_" }) -join ','
$cases = [ordered]@{
    probe = 'value(X) -> {ok, X + 1}.'
    map = 'value(Map) -> #{ K => V + 1 || K := V <- Map, is_integer(V) }.'
    try = 'value(X) -> try 42 div X of Y -> {ok,Y} catch error:badarith -> zero end.'
    record = "-record(item, {$fields}).`nvalue(X) -> (#item{f255=X})#item.f255."
}
$results = foreach ($case in $cases.Keys) {
    $name = "otp_update_$case"
    $path = "$root/$name.erl"
    "-module($name).`n-export([value/1]).`n$($cases[$case])`n" | Set-Content -LiteralPath $path -NoNewline -Encoding utf8NoBOM
    & "$homeRoot/bin/erlc" +deterministic -o "$root/reference" $path | Out-Host
    if ($LASTEXITCODE) { throw "erlc failed for $name" }
    dotnet $cli compile-beam $path "$root/candidate/$name.beam" | Out-Host
    if ($LASTEXITCODE) { throw "Erlang.Net failed for $name" }
    $expected = (Get-FileHash -LiteralPath "$root/reference/$name.beam").Hash
    $actual = (Get-FileHash -LiteralPath "$root/candidate/$name.beam").Hash
    [pscustomobject]@{ Module = $name; Reference = $expected; Candidate = $actual; Equal = $actual -ceq $expected }
}
$results | ConvertTo-Json | Set-Content -LiteralPath "$root/comparison.json"
$results | Format-Table Module,Equal
if ($results.Equal -contains $false) { throw 'BEAM differences recorded in comparison.json' }
Push-Location -LiteralPath "$root/candidate"
try {
    & "$homeRoot/bin/erl" +S 2:2 -noshell -eval '{ok,42}=otp_update_probe:value(41), #{a:=2}=otp_update_map:value(#{a=>1,b=>z}), zero=otp_update_try:value(0), 255=otp_update_record:value(255), halt().'
    if ($LASTEXITCODE) { throw 'Execution on reference OTP failed' }
}
finally {
    Pop-Location
}
Write-Output "PASS: $($cases.Count) deterministic images executed on OTP $version."
