[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ReferenceRun,
    [Parameter(Mandatory)] [string]$Output,
    [string]$OracleBin,
    [string]$DotNet = 'dotnet',
    [ValidateSet('All','Capture','Replay','Report')] [string]$Step = 'All',
    [ValidateSet('compiler','types')] [string[]]$ModuleProfile = @('compiler','types'),
    [ValidateSet('Managed','Beam','Isolated')] [string[]]$Mode = @('Managed','Beam','Isolated'),
    [ValidateSet('wire','canonical','changed')] [string[]]$Encoding = @('wire','canonical','changed')
)

# Each phase can be repeated independently with the same reference directory.
# A complete report always checks both profiles, all modes and both controls.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$reference = (Resolve-Path -LiteralPath $ReferenceRun).ProviderPath
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$manifest = 'tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json'
$tool = 'tools/Validation/Erlang.DirectOtpCompatibility'
$runner = 'bin/Erlang.DirectOtpCompatibility/release/Erlang.DirectOtpCompatibility.dll'
$profiles = @('compiler','types')
$modes = @('Managed','Beam','Isolated')
$encodings = @('wire','canonical','changed')
$basis = @{
    compiler = @{ stem = 'Compiler'; entries = 83; calls = 3297; exceptions = 631; modules = 2; refused = 8 }
    types = @{ stem = 'Types'; entries = 28; calls = 3924; exceptions = 267; modules = 1; refused = 5 }
}

function Get-TransportFile([string]$Name,[string]$Kind) {
    $suffix = if ($Kind -eq 'canonical') { '' } else { "-$Kind" }
    return "$destination/$Name$suffix.etf"
}

function Get-TransportDigest([string]$File) {
    return (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash
}

function Write-TransportDocument([string]$File,$Value) {
    $json = ConvertTo-Json -InputObject $Value -Depth 15
    [IO.File]::WriteAllText($File,$json.ReplaceLineEndings([string][char]10) + [char]10)
}

function Get-TransportInputs {
    $hashes = [ordered]@{ manifest = Get-TransportDigest $manifest }
    foreach ($name in $profiles) {
        foreach ($kind in $encodings) {
            $file = Get-TransportFile $name $kind
            $hashes["$name-$kind"] = Get-TransportDigest $file
        }
        if ($hashes["$name-canonical"] -cne (Get-TransportDigest "$reference/$name.etf")) {
            throw "Original OTP payload changed for $name"
        }
    }
    return $hashes
}

function Invoke-TransportRun([string]$Name,[string]$Owner,[string]$Kind) {
    $base = if ($Owner -eq 'Isolated') { 'stripped' } else { 'ordinary' }
    $dll = "$reference/$base/$runner"
    $log = "$destination/$Name-$Owner-$Kind"
    $wire = Get-TransportFile $Name $Kind
    $parameters = @($dll,'--vm-capture',$wire,"--$Name-ambient","$reference/$Name.etf",$Owner)
    if ($Owner -eq 'Beam') { $parameters += '.' }
    $environment = @{}
    try {
        if ($Owner -eq 'Isolated') {
            foreach ($entry in Get-ChildItem Env:) {
                if ($entry.Name -eq 'PATH' -or $entry.Name.StartsWith('ERL')) {
                    $environment[$entry.Name] = $entry.Value
                    [Environment]::SetEnvironmentVariable($entry.Name,$null,'Process')
                }
            }
        }
        & $sdk @parameters > "$log.json" 2> "$log.err"
        $code = $LASTEXITCODE
    }
    finally {
        foreach ($key in $environment.Keys) {
            [Environment]::SetEnvironmentVariable($key,$environment[$key],'Process')
        }
    }
    [IO.File]::WriteAllText("$log.exit",[string]$code)
    $record = Read-TransportRun $Name $Owner $Kind
    if ($Kind -eq 'changed') { Write-Host "$Name $Owner refused changed payload" }
    else { Write-Host "$Name $Owner $Kind $($record.passed)/$($record.total)" }
}

function Get-TransportCatalog($Observation) {
    foreach ($row in $Observation.entries) {
        "$($row.module):$($row.function)/$($row.arity) $($row.total) $($row.exceptions)"
    }
    foreach ($owner in $Observation.owners) {
        ConvertTo-Json -InputObject $owner -Depth 8 -Compress
    }
}

function Read-TransportRun([string]$Name,[string]$Owner,[string]$Kind) {
    $log = "$destination/$Name-$Owner-$Kind"
    $code = [int][IO.File]::ReadAllText("$log.exit")
    $file = Get-TransportFile $Name $Kind
    $record = [ordered]@{ profile = $Name; mode = $Owner; encoding = $Kind; exit = $code }
    if ($Kind -eq 'changed') {
        $message = [IO.File]::ReadAllText("$log.err").Trim()
        if ($code -ne 2 -or $message -cne 'Transported ETF terms differ from the original capture' -or
            (Get-Item -LiteralPath "$log.json").Length -ne 0) { throw "Reordered input accepted at $log" }
        $record.reason = $message
        return $record
    }

    if ((Get-Item -LiteralPath "$log.err").Length -ne 0) { throw "Unexpected diagnostic at $log" }
    $payload = Get-Content -Raw -LiteralPath "$log.json" | ConvertFrom-Json
    if ($payload.receivedSha256 -cne (Get-TransportDigest $file) -or
        $payload.receivedBytes -ne (Get-Item -LiteralPath $file).Length) { throw "Wrong input at $log" }
    $result = $payload.observations
    $plan = $basis[$Name]
    $old = Get-Content -Raw -LiteralPath "$reference/$($plan.stem)-$Owner.json" | ConvertFrom-Json
    $strict = $Owner -ne 'Beam'
    $selected = if ($strict) { $plan.modules } else { 0 }
    $refused = if ($strict) { $plan.refused } else { 0 }
    $missing = $plan.calls - $result.passed
    $expectedExit = if ($missing) { 1 } else { 0 }
    if ($old.passed -ne $plan.calls -or $result.total -ne $plan.calls -or $result.mode -cne $Owner -or
        $null -ne $result.graphAtomOrder -or $null -ne $result.typeAtomOrder -or
        $result.ManagedOnly -ne $strict -or $result.moduleCount -ne $plan.modules -or
        $result.individuallySelected -ne $selected -or $result.refused -ne $refused -or
        $result.entries.Count -ne $plan.entries -or $result.exceptions -ne $plan.exceptions -or
        $result.traces -ne $plan.exceptions -or $result.results -ne $result.passed -or
        $result.failures.Count -ne $missing -or $code -ne $expectedExit -or
        (Compare-Object @(Get-TransportCatalog $old) @(Get-TransportCatalog $result))) {
        throw "Owner, API coverage, term or exception invariant failed at $log"
    }
    if ($missing -and ($Kind -ne 'canonical' -or $Name -ne 'compiler' -or $missing -gt 45 -or
        @($result.failures | Where-Object Module -ne 'graph').Count)) {
        throw "Unexpected result at $log"
    }
    foreach ($key in 'total','passed','results','exceptions','traces','ManagedOnly','refused') {
        $record[$key] = $result.$key
    }
    $record.entries = $result.entries.Count
    $record.rawSha256 = Get-TransportDigest "$log.json"
    return $record
}

if ($Step -in 'All','Capture') {
    if (!$OracleBin) { throw 'Provide the matching OTP oracle bin directory for capture' }
    if (Test-Path -LiteralPath $destination) { throw "Capture requires a fresh output directory at $destination" }
    [void][IO.Directory]::CreateDirectory($destination)
    $escript = (Get-Command (Join-Path $OracleBin 'escript') -CommandType Application | Select-Object -First 1).Source
    & $escript "$tool/capture.escript" . $destination --map-transport
    if ($LASTEXITCODE) { throw 'Direct OTP map transport capture failed' }
    Write-TransportDocument "$destination/inputs.json" (Get-TransportInputs)
}
$inputs = Get-TransportInputs
$stored = Get-Content -Raw -LiteralPath "$destination/inputs.json" | ConvertFrom-Json -AsHashtable
foreach ($key in $inputs.Keys) {
    if ($stored[$key] -cne $inputs[$key]) { throw "Changed input $key" }
}
if ($Step -in 'All','Replay') {
    $sdk = (Get-Command $DotNet -CommandType Application | Select-Object -First 1).Source
    foreach ($name in $ModuleProfile) {
        foreach ($owner in $Mode) {
            foreach ($kind in $Encoding) { Invoke-TransportRun $name $owner $kind }
        }
    }
}
if ($Step -in 'All','Report') {
    $records = @(
        foreach ($name in $profiles) {
            foreach ($owner in $modes) {
                foreach ($kind in $encodings) { Read-TransportRun $name $owner $kind }
            }
        }
    )
    if ($records.Count -ne 18) { throw 'Incomplete map transport report' }
    $document = [ordered]@{ otp = '29.2.1'; erts = '17.1.4'; inputs = $inputs; observations = $records }
    Write-TransportDocument "$destination/map-transport-results.json" $document
}

# The last control deliberately returns 2. Propagate success only after
# Read-TransportRun validated that rejection and every requested result.
exit 0
