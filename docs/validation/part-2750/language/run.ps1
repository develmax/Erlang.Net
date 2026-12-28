#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OtpCheckout,
    [Parameter(Mandatory)][string]$OracleBin,
    [string]$DotNet = 'dotnet',
    [string]$Output = ('artifacts/otp-language-' + [Guid]::NewGuid().ToString('N')),
    [string]$Ordinary,
    [string]$Isolated
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$tag = 'OTP-29.2.1'
$origin = '6c3c93a67d57d665c2fe204fcf587cb22eaf328f'
$tool = 'tools/Validation/Erlang.DirectOtpCompatibility'
$runner = 'bin/Erlang.DirectOtpCompatibility/release/Erlang.DirectOtpCompatibility.dll'
$targets = (Resolve-Path -LiteralPath 'docs/validation/part-2745/managed/NoOriginal.targets').ProviderPath
$oracle = (Resolve-Path -LiteralPath $OracleBin).ProviderPath
$otp = (Resolve-Path -LiteralPath $OtpCheckout).ProviderPath
$sdk = (Get-Command $DotNet -CommandType Application | Select-Object -First 1).Source
$escript = (Get-Command (Join-Path $oracle 'escript') -CommandType Application | Select-Object -First 1).Source
$root = (Resolve-Path -LiteralPath '.').ProviderPath
$run = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $run) { throw "Choose a fresh directory for $Output" }
[IO.Directory]::CreateDirectory($run) | Out-Null
$plan = Get-Content -LiteralPath "$tool/language-inputs.json" -Raw | ConvertFrom-Json
$commit = git -C $otp rev-parse "$tag^{commit}"
if ($LASTEXITCODE -or $commit -ne $origin -or $plan.Commit -ne $origin) { throw 'Wrong OTP revision' }
foreach ($module in ($plan.Modules + $plan.SupportingImages)) {
    $path = $module.Origin
    $reference = git -C $otp rev-parse "$tag^{}:$path"
    if ($LASTEXITCODE) { throw $path }
    $actual = git hash-object --no-filters -- $module.Source
    if ($LASTEXITCODE -or $actual -ne $reference) { throw "Different source for $path" }
}
$digests = @{
    release = 'F5B85B7D16770A0242EBB1784CF78EF91162D5FF0B086BA5E9C896E7121DAC49'
    test_features = 'B9FC2797093704456BEEF13D279EA203C982921AC5B023410CB782448157EEA6'
}

function Build-LanguageReplay {
    param([string]$Name, [string[]]$Flags)
    $destination = Join-Path $run $Name
    $common = @('-m:1','-c','Release','-p:UseSharedCompilation=false','-p:NuGetAudit=false')
    & $sdk build $tool @common --artifacts-path $destination @Flags > "$run/$Name.log" 2>&1
    if ($LASTEXITCODE) { throw "See $run/$Name.log" }

    return (Resolve-Path -LiteralPath "$destination/$runner").ProviderPath
}

function Confirm-IsolatedOutput {
    param([string]$Assembly)
    $folder = Split-Path -Parent $Assembly
    $files = Get-ChildItem -LiteralPath $folder -File -Recurse
    foreach ($file in $files) {
        if ($file.Extension -eq '.beam' -or $file.Name -in 'Erlang.Runtime.Beam.dll','Erlang.Runtime.Clr.dll','Erlang.Compiler.dll') {
            throw "Unexpected dependency $($file.FullName)"
        }
        if ($file.Extension -ne '.dll') { continue }
        if ($file.Name -eq 'Erlang.Nif.WindowsVariadic.dll') {
            $bridge = 'src/Runtime/Erlang.Runtime.Core/runtimes/win-x64/native/Erlang.Nif.WindowsVariadic.dll'
            if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $bridge).Hash) {
                throw 'Unexpected native bridge'
            }
            continue
        }
        $assemblyObject = [Reflection.Assembly]::LoadFile($file.FullName)
        if ($assemblyObject.GetManifestResourceNames() -match 'PinnedOtp|\.beam$') { throw $file.FullName }
    }
    [IO.File]::WriteAllText("$run/isolated-files.txt",(($files.Name | Sort-Object) -join [char]10) + [char]10)
}

function Invoke-LanguageReplay {
    param([string]$Mode, [string]$Assembly, [string]$Context, [string]$Capture)
    $item = Join-Path $run $Context
    $file = "$item/language-$Mode.json"
    $parameters = @($Assembly,'--language',$Capture,$Mode)
    if ($Mode -eq 'Beam') { $parameters += $root }
    & $sdk @parameters > $file 2> "$file.err"
    if ($LASTEXITCODE) { throw "See $file and $file.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if ($result.Digest -ne $digests[$Context] -or $result.Profile -ne $Context -or
        $result.backend -ne $Mode -or $result.entries.Count -ne 53 -or
        $result.results -ne $result.observations -or $result.equal -ne $result.observations -or
        $result.traces -ne $result.exceptions -or $result.mismatches.Count -or
        $result.ManagedOnly -ne ($Mode -ne 'Beam')) { throw "Invalid differential $file" }
    if ($Mode -ne 'Beam' -and $result.rejections -ne 30) { throw "Missing startup controls in $file" }
    if ($result.workload.Workers -ne 4 -or $result.workload.Calls -ne 212 -or $result.workload.StateReads -ne 16) {
        throw "Missing worker or state checks in $file"
    }

    return [ordered]@{
        mode = $Mode
        profile = $Context
        digest = $result.Digest
        observations = $result.observations
        equal = $result.equal
        exceptions = $result.exceptions
        traces = $result.traces
        rejections = $result.rejections
        workload = $result.workload
    }
}

$old = @{}
foreach ($item in Get-ChildItem Env:) {
    if ($item.Name -eq 'PATH' -or $item.Name.StartsWith('ERL') -or $item.Name -eq 'OTP_TEST_FEATURES') {
        $old[$item.Name] = $item.Value
    }
}
try {
    if (!$Ordinary) { $Ordinary = Build-LanguageReplay 'ordinary' @() }
    if (!$Isolated) {
        $Isolated = Build-LanguageReplay 'isolated' @('-p:DirectOtpManagedOnly=true',"-p:CustomAfterMicrosoftCommonTargets=$targets")
    }
    Confirm-IsolatedOutput $Isolated
    $env:ERL_FLAGS = '+S 1:1 +SDcpu 1 +SDio 1'
    $env:ERL_CRASH_DUMP = "$run/erl_crash.dump"
    $results = @()
    foreach ($profile in @('release','test_features')) {
        $env:OTP_TEST_FEATURES = if ($profile -eq 'test_features') { 'true' } else { $null }
        $directory = [IO.Directory]::CreateDirectory("$run/$profile").FullName
        & $escript "$tool/capture.escript" $root $directory --language > "$directory/capture.log" 2>&1
        if ($LASTEXITCODE) { throw "See $directory/capture.log" }
        $capture = "$directory/language.etf"
        if ((Get-FileHash -LiteralPath $capture).Hash -ne $digests[$profile]) { throw $capture }
        foreach ($mode in @('Managed','Beam')) {
            $results += Invoke-LanguageReplay $mode $Ordinary $profile $capture
        }
    }
    foreach ($item in @(Get-ChildItem Env: | Where-Object { $_.Name -eq 'PATH' -or $_.Name.StartsWith('ERL') })) {
        [Environment]::SetEnvironmentVariable($item.Name,$null,'Process')
    }
    foreach ($profile in @('release','test_features')) {
        $env:OTP_TEST_FEATURES = if ($profile -eq 'test_features') { 'true' } else { $null }
        $results += Invoke-LanguageReplay 'Isolated' $Isolated $profile "$run/$profile/language.etf"
    }
    [IO.File]::WriteAllText("$run/results.json",($results | ConvertTo-Json -Depth 6).ReplaceLineEndings([string][char]10) + [char]10)
}
finally {
    foreach ($item in @(Get-ChildItem Env: | Where-Object {
        $_.Name -eq 'PATH' -or $_.Name.StartsWith('ERL') -or $_.Name -eq 'OTP_TEST_FEATURES'
    })) { [Environment]::SetEnvironmentVariable($item.Name,$null,'Process') }
    foreach ($entry in $old.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key,$entry.Value,'Process')
    }
}
Get-Content -LiteralPath "$run/results.json" -Raw
