[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Tool,
    [Parameter(Mandatory)][string]$Work,
    [Parameter(Mandatory)][string]$OtpGit,
    [Parameter(Mandatory)][string]$Output,
    [ValidateRange(1,64)][int]$Jobs = 2,
    [switch]$Control
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$OtpGit = (Resolve-Path $OtpGit).Path
$Tool = (Resolve-Path $Tool).Path
$Work = (Resolve-Path $Work).Path
$Output = [IO.Path]::GetFullPath($Output)
$repo = "$Work/repo"
$provider = "$repo/artifacts/library376-official-compiler"
$installation = "$provider/installed"
$path = 'tools/Validation/Erlang.BeamCorpus'
$audit = "$PSScriptRoot/../../Validation/Erlang.OtpUpdateAudit"
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
$failed = [Collections.Generic.List[string]]::new()
function Invoke-Required([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE) { throw "Failed $Command $Arguments" }
}
function Invoke-Gate([string]$Name, [string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE) { $failed.Add($Name) }
}
function Build-Driver([string]$Tree) {
    Push-Location $Output
    try { Invoke-Required dotnet @('build', "$Tree/$path", '-c', 'Release', '-m:1') }
    finally { Pop-Location }
}
function Invoke-Compilation([string]$Tree, [string]$Name, [string]$List, [bool]$Managed) {
    $dir = "$Output/$Name"
    New-Item -ItemType Directory $dir | Out-Null
    Copy-Item $List "$dir/queue.txt"
    Copy-Item "$Work/admission/reference-sha256.json" $dir
    $env:ERLANG_CORPUS_CSHARP = if ($Managed) { '1' } else { '0' }
    & dotnet "$Tree/$path/bin/Release/net10.0/Erlang.BeamCorpus.dll" $installation "$dir/report.json" "$Work/public-key" "$Work/headers" --modules-file "$dir/queue.txt" --jobs $Jobs
    if ($LASTEXITCODE -gt 1 -or !(Test-Path "$dir/report.json")) { throw "Compilation aborted $Name" }
}
function Compare-Images([string]$Name) {
    Invoke-Gate "$Name images" py @('-3','-B',"$repo/$path/verify-release.py",'after',$installation,"$Output/$Name",'0')
    Invoke-Gate "$Name comparison" dotnet @($Tool,'compare',$Work,"$Output/$Name","$Output/managed","$Output/$Name-results")
}

Push-Location $root
$variables = @('ERLANG_CORPUS_CSHARP','ERLANG_BEAM_CORPUS_PROGRESS','ERLANG_BEAM_CORPUS_SAVE_ALL','ERLANG_BEAM_CORPUS_TIMINGS')
$previous = @{}
foreach ($key in $variables) { $previous[$key] = [Environment]::GetEnvironmentVariable($key) }
try {
    Invoke-Required dotnet @($Tool,'queues',$Work,$Output)
    Invoke-Required dotnet @($Tool,'refresh',$Work)
    $env:ERLANG_BEAM_CORPUS_PROGRESS = '1'
    $env:ERLANG_BEAM_CORPUS_SAVE_ALL = '1'
    $env:ERLANG_BEAM_CORPUS_TIMINGS = '1'
    foreach ($pass in 1..3) {
        Build-Driver $repo
        Invoke-Compilation $repo "boot-$pass" "$Output/boot.txt" $false
        Invoke-Required dotnet @($Tool,'boot',$Work,$installation,"$Output/boot-$pass")
        if ((Get-Content "$Work/boot.json" -Raw | ConvertFrom-Json).stable) { break }
        if ($pass -eq 3) { throw 'Boot atoms did not stabilize' }
    }

    Invoke-Required dotnet @($Tool,'contracts',$Work,$OtpGit)
    Push-Location $Output
    try {
        Invoke-Required dotnet @('build',$audit,"-p:CandidateRoot=$repo",'-c','Release','-m:1')
        Invoke-Required "$installation/bin/escript.exe" @("$audit/comparison-cases.escript","$Output/comparisons.etf")
        $arity = Get-Content "$Output/comparisons.etf.arity" -Raw
        Invoke-Gate 'startup boundaries' dotnet @("$audit/bin/Release/net10.0/Erlang.OtpUpdateAudit.dll",'--check-startup',"$Output/comparisons.etf")
        Invoke-Gate 'cmp_term signature' dotnet @("$audit/bin/Release/net10.0/Erlang.OtpUpdateAudit.dll",'--check-pin',"$repo/src/Otp/Original/Foundation/Erlang.Otp.Erts.Beam/Otp/ebin/erts_internal.beam",$arity)
        Invoke-Required "$installation/bin/escript.exe" @("$audit/behavior.escript","$Output/behavior.etf")
        Invoke-Gate 'Managed audit' dotnet @("$audit/bin/Release/net10.0/Erlang.OtpUpdateAudit.dll","$provider/official-admission.json","$Output/runtime.json","$Output/comparisons.etf","$Output/behavior.etf")
        Invoke-Gate 'samples' "$installation/bin/escript.exe" @("$audit/verify.escript","$Output/runtime.json","$Output/runtime-summary.json")
        $observed = Get-Content "$Output/runtime-summary.json" -Raw | ConvertFrom-Json -AsHashtable
        if ($observed.failures.Count -or $observed.absent.Count) { $failed.Add('Managed startup') }
        if ($observed.modules.Values | Where-Object { $_.missing.Count -or $_.extra.Count }) { $failed.Add('Managed exports') }
        Invoke-Required "$installation/bin/escript.exe" @("$audit/fixtures.escript","$repo/tests/Erlang.Tests/Resources/Beam","$Output/fixtures")
        if ((Get-Content "$Output/fixtures/fixtures.json" -Raw | ConvertFrom-Json).counts.review) { $failed.Add('fixtures') }
        Invoke-Required "$installation/bin/escript.exe" @("$audit/fixtures.escript",$repo,"$Output/observers","$Work/contracts.json")
        if ((Get-Content "$Output/observers/fixtures.json" -Raw | ConvertFrom-Json).counts.review) { $failed.Add('observers') }
        Invoke-Required pwsh @('-NoProfile','-File',"$audit/test-dets.ps1",'-Repo',$repo,'-Installation',$installation,'-Output',"$Output/dets")
    } finally { Pop-Location }

    Invoke-Compilation $repo managed "$Work/admission/queue.txt" $true
    Invoke-Gate 'Roslyn' py @('-3','-B',"$repo/$path/verify-managed.py","$Output/managed")
    Invoke-Gate 'initialization' dotnet @("$repo/$path/bin/Release/net10.0/Erlang.BeamCorpus.dll",'--load-managed',"$Output/managed")
    Invoke-Gate 'execution' py @('-3','-B',"$repo/$path/verify-loading.py","$Output/managed",$installation)
    Invoke-Compilation $repo target "$Work/admission/queue.txt" $false
    Compare-Images target
    if ($Control) {
        $head = (Get-Content "$Work/prepared.json" -Raw | ConvertFrom-Json).head
        $base = "$Output/control"
        Invoke-Required git @('archive','--format=zip',"--output=$Output/base.zip",$head,'--','src',$path,'Directory.Build.props','licenses')
        Expand-Archive "$Output/base.zip" $base
        Copy-Item "$repo/$path/Program.cs" "$base/$path/" -Force
        Copy-Item "$repo/$path/Inputs/recipes/*" "$base/$path/Inputs/recipes/" -Force -Recurse
        Build-Driver $base
        Invoke-Compilation $base prebuilt "$Output/prebuilt.txt" $false
        Invoke-Required dotnet @($Tool,'profiles',$Work,"$Output/target","$Output/prebuilt","$Output/profiles")
        Compare-Images profiles
        if ((Get-Item "$Output/schemas.txt").Length) {
            Invoke-Compilation $repo schemas "$Output/schemas.txt" $false
            Invoke-Required dotnet @($Tool,'profiles',$Work,"$Output/target","$Output/prebuilt","$Output/regenerated","$Output/schemas")
            Compare-Images regenerated
        }
    }
    ConvertTo-Json -InputObject $failed | Set-Content "$Output/failures.json"
    if ($failed.Count) { throw "Review required $($failed -join ', ')" }
} finally {
    foreach ($key in $variables) { [Environment]::SetEnvironmentVariable($key,$previous[$key]) }
    Pop-Location
}
