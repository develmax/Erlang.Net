#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OtpCheckout,
    [Parameter(Mandatory)][string]$OracleBin,
    [string]$DotNet = 'dotnet',
    [string]$NoOriginalTargets = 'docs/validation/part-2745/managed/NoOriginal.targets',
    [string]$Output = ('artifacts/direct-otp-' + [Guid]::NewGuid().ToString('N')),
    [switch]$WithTests,
    [switch]$ObserveAtomOrder,
    [switch]$GeneratorTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$tag = 'OTP-29.2.1'
$commit = '6c3c93a67d57d665c2fe204fcf587cb22eaf328f'
$tool = 'tools/Validation/Erlang.DirectOtpCompatibility'
$generator = 'tools/Compiler/Erlang.CompilerPasses'
$source = 'tools/Compiler/Erlang.CompilerPasses/DirectOtp'
$runner = 'bin/Erlang.DirectOtpCompatibility/release/Erlang.DirectOtpCompatibility.dll'
$targets = (Resolve-Path -LiteralPath $NoOriginalTargets).ProviderPath
$otp = (Resolve-Path -LiteralPath $OtpCheckout).ProviderPath
$oracle = (Resolve-Path -LiteralPath $OracleBin).ProviderPath
$escript = (Get-Command (Join-Path $oracle 'escript') -CommandType Application).Source
$sdk = (Get-Command $DotNet -CommandType Application | Select-Object -First 1).Source
$run = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $run) { throw "Use a fresh output directory. Already exists at $run" }
[IO.Directory]::CreateDirectory($run) | Out-Null
$common = @('-m:1','-c','Release','-p:UseSharedCompilation=false','-p:NuGetAudit=false')
$actual = git -C $otp rev-parse "$tag^{commit}"
if ($LASTEXITCODE -or $actual -ne $commit) { throw "Expected $tag at $commit" }

function Invoke-DirectReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,"$run/direct-otp.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    if ($Mode -eq 'Connected') { $parameters += "$run/consumer.etf" }
    $file = "$run/$Mode.json"
    & $sdk @parameters > $file 2> "$run/$Mode.err"
    if ($LASTEXITCODE) { throw "Failed $Mode. See $file and $run/$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 28 } else { 0 }
    $connected = $Mode -eq 'Connected'
    $cases = if ($connected) { 73 } else { 3536 }
    $errors = if ($connected) { 30 } else { 1067 }
    $fixtures = if ($connected) { 3 } else { 0 }
    if ($result.total -ne $cases -or $result.exceptions -ne $errors -or $result.consumers.Count -ne $fixtures -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 28 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 43 -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or
        $result.traces -ne $result.exceptions -or $result.failures.Count) {
        throw "Result, coverage or selected owner changed. See $file"
    }
    Write-Host "$Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-LinkedReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--linked',"$run/linked.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Linked-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Linked-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed linked $Mode. See $file and $run/Linked-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 25 } else { 0 }
    $refused = if ($strict) { 27 } else { 0 }
    if ($result.total -ne 681 -or $result.exceptions -ne 378 -or $result.traces -ne 378 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 25 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 69 -or
        $result.kinds.request -ne 70 -or $result.kinds.duplicate -ne 27 -or $result.kinds.lifecycle -ne 17 -or
        $result.kinds.direct -ne 567 -or $result.refused -ne $refused -or
        $result.passed -ne $result.total -or $result.failures.Count) {
        throw "Linked result, coverage or owner changed. See $file"
    }
    Write-Host "Linked $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-ControlReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--control',"$run/control.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Control-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Control-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed control $Mode. See $file and $run/Control-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 4 } else { 0 }
    $refused = if ($strict) { 3 } else { 0 }
    if ($result.total -ne 6810 -or $result.exceptions -ne 141 -or $result.traces -ne 141 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 4 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 19 -or
        $result.kinds.report -ne 570 -or $result.kinds.duplicate -ne 3 -or $result.kinds.lifecycle -ne 3 -or
        $result.kinds.direct -ne 6234 -or $result.refused -ne $refused -or
        $result.passed -ne $result.total -or $result.failures.Count) {
        throw "Control result, coverage or owner changed. See $file"
    }
    Write-Host "Control $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-ServiceReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--service',"$run/service.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Service-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Service-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed service $Mode. See $file and $run/Service-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 13 } else { 0 }
    $refused = if ($strict) { 30 } else { 0 }
    if ($result.total -ne 5141 -or $result.exceptions -ne 2079 -or $result.traces -ne 2079 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 13 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 81 -or
        $result.kinds.exchange -ne 47 -or $result.kinds.request -ne 47 -or $result.kinds.config -ne 867 -or $result.kinds.ordered -ne 3 -or
        $result.kinds.alarms -ne 28 -or $result.kinds.transport -ne 3 -or $result.kinds.lifecycle -ne 8 -or
        $result.kinds.duplicate -ne 10 -or $result.kinds.direct -ne 4128 -or $result.refused -ne $refused -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or $result.failures.Count) {
        throw "Service result, coverage or owner changed. See $file"
    }
    Write-Host "Service $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-ServerReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--server',"$run/server.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Server-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Server-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed server $Mode. See $file and $run/Server-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 12 } else { 0 }
    $refused = if ($strict) { 33 } else { 0 }
    if ($result.total -ne 4360 -or $result.exceptions -ne 2594 -or $result.traces -ne 2594 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 12 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 57 -or
        $result.kinds.exchange -ne 69 -or $result.kinds.request -ne 24 -or $result.kinds.cache -ne 29 -or
        $result.kinds.rollback -ne 6 -or $result.kinds.environment -ne 12 -or $result.kinds.debugger -ne 42 -or
        $result.kinds.dtls -ne 12 -or $result.kinds.lifecycle -ne 3 -or $result.kinds.watcher -ne 5 -or
        $result.kinds.worker -ne 4 -or $result.kinds.unique -ne 1 -or $result.kinds.tcp_init -ne 1 -or
        $result.kinds.duplicate -ne 8 -or $result.kinds.direct -ne 4144 -or $result.refused -ne $refused -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or $result.failures.Count) {
        throw "Server result, coverage or owner changed. See $file"
    }
    Write-Host "Server $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-ManagerReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--manager',"$run/manager.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Manager-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Manager-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed manager $Mode. See $file and $run/Manager-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 14 } else { 0 }
    $refused = if ($strict) { 17 } else { 0 }
    if ($result.total -ne 1238 -or $result.exceptions -ne 454 -or $result.traces -ne 454 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 14 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 47 -or
        $result.kinds.counters -ne 20 -or $result.kinds.dictionary -ne 16 -or $result.kinds.services -ne 1 -or
        $result.kinds.rollback -ne 2 -or $result.kinds.environment -ne 6 -or $result.kinds.missing_counter -ne 2 -or
        $result.kinds.lifecycle -ne 2 -or $result.kinds.duplicate -ne 4 -or
        $result.kinds.direct -ne 1185 -or $result.refused -ne $refused -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or $result.failures.Count) {
        throw "Manager result, coverage or owner changed. See $file"
    }
    Write-Host "Manager $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-LibraryReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--library',"$run/library.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Library-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Library-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed library $Mode. See $file and $run/Library-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 11 } else { 0 }
    $refused = if ($strict) { 27 } else { 0 }
    if ($result.total -ne 6257 -or $result.exceptions -ne 420 -or $result.traces -ne 420 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 11 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 38 -or
        $result.kinds.listener -ne 8 -or $result.kinds.environment -ne 10 -or $result.kinds.request -ne 5 -or
        $result.kinds.lifecycle -ne 1 -or $result.kinds.duplicate -ne 2 -or
        $result.kinds.direct -ne 6231 -or $result.refused -ne $refused -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or $result.failures.Count) {
        throw "Library result, coverage or owner changed. See $file"
    }
    Write-Host "Library $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-CompilerReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--compiler',"$run/compiler.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Compiler-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Compiler-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed compiler $Mode. See $file and $run/Compiler-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 2 } else { 0 }
    $refused = if ($strict) { 8 } else { 0 }
    if (($result.graphAtomOrder -join ',') -cne 'c,b,a,d,e' -or
        $result.total -ne 3297 -or $result.exceptions -ne 631 -or $result.traces -ne 631 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 2 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 83 -or
        $result.kinds.direct -ne 3283 -or $result.kinds.graph_fold -ne 14 -or $result.refused -ne $refused -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or $result.failures.Count) {
        throw "Compiler result, coverage or owner changed. See $file"
    }
    Write-Host "Compiler $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
    if ($ObserveAtomOrder) {
        # Independent observation in a fresh process. Keep the executable's
        # non-zero comparison result and every mismatched term in a separate
        # report. These calls never contribute to the controlled pass count.
        $PSNativeCommandUseErrorActionPreference = $false
        $parameters[1] = '--compiler-ambient'
        $other = "$run/Compiler-Ambient-$Mode.json"
        & $sdk @parameters > $other 2> "$run/Compiler-Ambient-$Mode.err"
        $exit = $LASTEXITCODE
        if ($exit -notin 0,1) { throw "Could not observe $Mode. See $other" }
        $raw = Get-Content -LiteralPath $other -Raw | ConvertFrom-Json
        if ($null -ne $raw.graphAtomOrder -or $raw.mode -ne $Mode -or $raw.ManagedOnly -ne $strict -or
            $raw.total -ne $result.total -or $raw.entries.Count -ne $result.entries.Count -or
            $raw.exceptions -ne $result.exceptions -or $raw.traces -ne $result.traces -or
            $raw.results -ne $raw.passed -or $raw.failures.Count + $raw.passed -ne $raw.total -or
            ($exit -eq 0) -ne ($raw.passed -eq $raw.total) -or
            @($raw.failures | Where-Object { $_.Module -cne 'graph' }).Count) {
            throw "Unexpected ambient result outside graph output order. See $other"
        }
        Write-Host "Ambient observation $Mode exit $exit, exact $($raw.passed)/$($raw.total). See $other"
    }
}

function Test-AsnTemplate {
    param([string]$Expected)
    $files = [ordered]@{
        'prepare_templates.erl' = '37B851BD3FDB44849A034F1B4677ED7EEF6A0930FC6092F51779692CC06BB0DA'
        'asn1ct_eval_ext.funcs' = '00F318357C173FA8E00A7667286EEF09B1B1204803536B7507E00924FE89B00C'
        'asn1rtt_ext.erl' = '8C3CE48BE7A94B22DDB4A7AED0A288571094679AF9A3EA51F7F15938DAECC679'
    }
    $directory = [IO.Directory]::CreateDirectory("$run/asn-template").FullName
    Push-Location $directory
    try {
        foreach ($file in $files.Keys) {
            git -C $otp show "${tag}:lib/asn1/src/$file" > $file
            if ($LASTEXITCODE -or (Get-FileHash $file).Hash -ne $files[$file]) { throw "Unexpected template $file" }
        }
        & (Join-Path $oracle 'erlc') prepare_templates.erl
        if ($LASTEXITCODE) { throw 'Template compiler failed' }
        & (Join-Path $oracle 'erl') -pa . -noshell -noinput -run prepare_templates gen_asn1ct_eval asn1ct_eval_ext.funcs
        if ($LASTEXITCODE -or (Get-FileHash asn1ct_eval_ext.erl).Hash -ne $Expected) {
            throw 'ASN.1 template output differs from pinned release'
        }
    } finally {
        Pop-Location
    }
}

function Invoke-MonitorReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--monitor',"$run/monitor.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/Monitor-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Monitor-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed monitor $Mode. See $file and $run/Monitor-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $owner = if ($strict) { 'Managed' } else { 'Beam' }
    if ($result.total -ne 54 -or $result.passed -ne $result.total -or $result.sequences -ne 29 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.backend -ne $owner -or
        $result.module -ne 'net_kernel' -or $result.function -ne 'monitor_nodes' -or $result.arity -ne 1) {
        throw "Node monitor result, coverage or owner changed. See $file"
    }
    Write-Host "Node monitor $Mode $($result.passed)/$($result.total), sequences $($result.sequences)"
}

function Invoke-ListReplay {
    param([string]$Mode, [string]$Assembly, [ValidateSet('Keys','Prefix','Tails')][string]$Group)
    $name = $Group.ToLowerInvariant()
    $total,$exceptions,$entries = switch ($Group) {
        'Keys' { 2464,1780,4 }
        'Prefix' { 441,239,1 }
        'Tails' { 616,508,2 }
    }
    $parameters = @($Assembly,"--$name","$run/$name.etf",$Mode)
    if ($Mode -eq 'Beam') { $parameters += '.' }
    $file = "$run/$Group-$Mode.json"
    & $sdk @parameters > $file 2> "$run/$Group-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed $Group $Mode. See $file and $run/$Group-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $owner = if ($strict) { 'Managed' } else { 'Beam' }
    if ($result.total -ne $total -or $result.exceptions -ne $exceptions -or $result.traces -ne $exceptions -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.backend -ne $owner -or
        $result.entries.Count -ne $entries -or $result.passed -ne $result.total -or
        $result.results -ne $result.total -or $result.failures.Count) {
        throw "List $Group result, coverage or owner changed. See $file"
    }
    Write-Host "List $Group $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

function Invoke-TraversalReplay {
    param([string]$Mode, [string]$Assembly)
    $parameters = @($Assembly,'--traversal',"$run/traversal.etf",$Mode)
    if ($Mode -in 'Beam','OriginalLists') { $parameters += '.' }
    if ($Mode -eq 'Connected') { $parameters += "$run/traversal-consumer.etf" }
    $file = "$run/Traversal-$Mode.json"
    & $sdk @parameters > $file 2> "$run/Traversal-$Mode.err"
    if ($LASTEXITCODE) { throw "Failed traversal $Mode. See $file and $run/Traversal-$Mode.err" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $strict = $Mode -in 'Managed','Isolated'
    $selected = if ($strict) { 4 } else { 0 }
    $cases = if ($Mode -eq 'Connected') { 15 } else { 1472 }
    $errors = if ($Mode -eq 'Connected') { 5 } else { 677 }
    if ($result.total -ne $cases -or $result.exceptions -ne $errors -or $result.consumers.Count -ne 0 -or
        $result.mode -ne $Mode -or $result.ManagedOnly -ne $strict -or $result.moduleCount -ne 4 -or
        $result.individuallySelected -ne $selected -or $result.entries.Count -ne 10 -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or
        $result.traces -ne $result.exceptions -or $result.failures.Count) {
        throw "Traversal result, coverage or selected owner changed. See $file"
    }
    Write-Host "Traversal $Mode $($result.passed)/$($result.total), exceptions $($result.traces)/$($result.exceptions)"
}

$variables = 'PATH','ERL_LIBS','ERL_FLAGS','ERL_AFLAGS','ERL_ZFLAGS','ERL_ROOTDIR','ERLANG_HOME',
    'DOTNET_ROOT','DOTNET_PROCESSOR_COUNT','DOTNET_CLI_TELEMETRY_OPTOUT'
$saved = @{}
foreach ($name in $variables) { $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
try {
    foreach ($name in $variables) {
        if ($name.StartsWith('ERL')) { [Environment]::SetEnvironmentVariable($name, $null, 'Process') }
    }
    $env:DOTNET_ROOT = [IO.Path]::GetDirectoryName($sdk)
    $env:DOTNET_PROCESSOR_COUNT = '2'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:PATH = $oracle + [IO.Path]::PathSeparator + $env:DOTNET_ROOT + [IO.Path]::PathSeparator + $env:PATH
    $env:ERL_FLAGS = '+S 2:2 +SDcpu 1 +SDio 1'
    $version = & $sdk --version
    if ($LASTEXITCODE -or $version -ne '10.0.400') { throw 'Expected SDK 10.0.400' }
    $plan = Get-Content -Raw "$source/inputs.json" | ConvertFrom-Json
    if ($plan.Otp -ne '29.2.1' -or $plan.Commit -ne $commit -or $plan.Modules.Count -ne 28) {
        throw 'Unexpected OTP source manifest'
    }
    $linked = Get-Content -Raw "$source/linked-inputs.json" | ConvertFrom-Json
    if ($linked.Otp -ne $plan.Otp -or $linked.Commit -ne $commit -or $linked.Modules.Count -ne 25) {
        throw 'Unexpected linked source manifest'
    }
    $traversal = Get-Content -Raw "$source/traversal-inputs.json" | ConvertFrom-Json
    if ($traversal.Otp -ne $plan.Otp -or $traversal.Commit -ne $commit -or $traversal.Modules.Count -ne 4) {
        throw 'Unexpected traversal source manifest'
    }
    $control = Get-Content -Raw "$source/control-inputs.json" | ConvertFrom-Json
    if ($control.Otp -ne $plan.Otp -or $control.Commit -ne $commit -or $control.Modules.Count -ne 4) {
        throw 'Unexpected control source manifest'
    }
    $service = Get-Content -Raw "$source/service-inputs.json" | ConvertFrom-Json
    if ($service.Otp -ne $plan.Otp -or $service.Commit -ne $commit -or $service.Modules.Count -ne 13) {
        throw 'Unexpected service source manifest'
    }
    $server = Get-Content -Raw "$source/server-inputs.json" | ConvertFrom-Json
    if ($server.Otp -ne $plan.Otp -or $server.Commit -ne $commit -or $server.Modules.Count -ne 12) {
        throw 'Unexpected server source manifest'
    }
    $manager = Get-Content -Raw "$source/manager-inputs.json" | ConvertFrom-Json
    if ($manager.Otp -ne $plan.Otp -or $manager.Commit -ne $commit -or $manager.Modules.Count -ne 14) {
        throw 'Unexpected manager source manifest'
    }
    $library = Get-Content -Raw "$source/library-inputs.json" | ConvertFrom-Json
    if ($library.Otp -ne $plan.Otp -or $library.Commit -ne $commit -or $library.Modules.Count -ne 11) {
        throw 'Unexpected library source manifest'
    }
    $compiler = Get-Content -Raw "$source/compiler-inputs.json" | ConvertFrom-Json
    if ($compiler.Otp -ne $plan.Otp -or $compiler.Commit -ne $commit -or $compiler.Modules.Count -ne 2) {
        throw 'Unexpected compiler utility source manifest'
    }
    $inputs = @()
    foreach ($module in @($plan.Modules) + @($linked.Modules) + @($traversal.Modules) + @($control.Modules) + @($service.Modules) + @($server.Modules) + @($manager.Modules) + @($library.Modules) + @($compiler.Modules)) {
        if ($module.Module -in 'beam_opcodes','asn1ct_eval_ext') {
            if ($module.Module -eq 'asn1ct_eval_ext') { Test-AsnTemplate $module.Sha256 }
            $releaseSource = Join-Path (Split-Path $oracle) $module.Origin
            if ((Get-FileHash $releaseSource).Hash -ne $module.Sha256) { throw "Release source changed for $($module.Module)" }
        } else {
            $inputs += $module
        }
        $inputs += @($module.Headers)
    }
    $inputs += [pscustomobject]@{Origin='lib/stdlib/src/erl_internal.erl';Source='src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/erl_internal.erl'}
    $inputs += [pscustomobject]@{Origin='lib/stdlib/src/erl_expand_records.erl';Source='src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/erl_expand_records.erl'}
    $inputs += [pscustomobject]@{Origin='lib/stdlib/src/lists.erl';Source='src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/lists.erl'}
    $inputs += [pscustomobject]@{Origin='lib/stdlib/src/supervisor.erl';Source='src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/supervisor.erl'}
    $inputs += [pscustomobject]@{Origin='lib/kernel/src/net_kernel.erl';Source='src/Otp/Original/Foundation/Erlang.Otp.Kernel.Beam/Otp/src/net_kernel.erl'}
    $paths = @($inputs.Origin | Sort-Object -Unique)
    if ($paths.Count -ne 137) { throw "Unexpected number of upstream sources and headers" }
    $pins = @{}
    git -C $otp ls-tree -r $tag -- @paths | ForEach-Object {
        if ($_ -match 'blob ([a-f0-9]{40})\t(.+)') { $pins[$Matches[2]] = $Matches[1] }
    }
    if ($LASTEXITCODE -or $pins.Count -ne $paths.Count) { throw "Missing files at $tag" }
    $local = @($inputs.Source | git hash-object --no-filters --stdin-paths)
    if ($LASTEXITCODE -or $local.Count -ne $inputs.Count) { throw 'Cannot verify vendored files' }
    for ($i = 0; $i -lt $inputs.Count; $i++) {
        if ($pins[$inputs[$i].Origin] -ne $local[$i]) { throw "Vendored input mismatch at $($inputs[$i].Origin)" }
    }

    & $sdk build $generator @common --artifacts-path "$run/ordinary" > "$run/generator.log"
    if ($LASTEXITCODE) { throw "Generator build failed. See $run/generator.log" }
    $program = "$run/ordinary/bin/Erlang.CompilerPasses/release/Erlang.CompilerPasses.dll"
    & $sdk $program --check-direct-otp .
    if ($LASTEXITCODE) { throw 'Checked-in C# differs from generation' }
    & $sdk $program --direct-otp . "$run/stage"
    if ($LASTEXITCODE) { throw 'Regeneration failed' }
    $stage = Get-Content -Raw "$run/stage/$source/manifest.json" | ConvertFrom-Json
    if ($stage.Format -ne 9 -or $stage.Outputs.Count -ne 116 -or $stage.TraversalModuleCount -ne 4 -or
        $stage.CompilerModuleCount -ne 2 -or $stage.CompilerFunctionCount -ne 83 -or $stage.CompilerHelperCount -ne 80 -or
        $stage.LibraryModuleCount -ne 11 -or $stage.LibraryFunctionCount -ne 38 -or $stage.LibraryHelperCount -ne 92 -or
        $stage.ManagerModuleCount -ne 14 -or $stage.ManagerFunctionCount -ne 47 -or $stage.ManagerHelperCount -ne 13 -or
        $stage.ServerModuleCount -ne 12 -or $stage.ServerFunctionCount -ne 57 -or $stage.ServerHelperCount -ne 30 -or
        $stage.ServiceModuleCount -ne 13 -or $stage.ServiceFunctionCount -ne 81 -or $stage.ServiceHelperCount -ne 15 -or
        $stage.ControlModuleCount -ne 4 -or $stage.ControlFunctionCount -ne 19 -or $stage.ControlHelperCount -ne 11 -or
        $stage.TraversalFunctionCount -ne 10 -or $stage.TraversalHelperCount -ne 14) {
        throw 'Unexpected graph or output count'
    }
    & "$PSScriptRoot/Verify-Previous.ps1" -Root . -Output "$run/previous-111.json"
    foreach ($file in $stage.Outputs) {
        if ((Get-FileHash $file.Path).Hash -ne $file.Sha256 -or
            (Get-FileHash (Join-Path "$run/stage" $file.Path)).Hash -ne $file.Sha256) {
            throw "Non-deterministic C# for $($file.Path)"
        }
    }
    if ((Get-FileHash "$run/stage/$source/manifest.json").Hash -ne (Get-FileHash "$source/manifest.json").Hash) {
        throw 'Regenerated manifest differs'
    }
    & $sdk $program --test-direct-otp . > "$run/rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/rejections.txt") -ne 21) {
        throw 'Negative generator control failed'
    }

    & $sdk $program --test-linked-otp . > "$run/linked-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/linked-rejections.txt") -ne 17) {
        throw 'Negative linked generator control failed'
    }
    & $sdk $program --test-traversal-otp . > "$run/traversal-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/traversal-rejections.txt") -ne 25) {
        throw 'Negative traversal generator control failed'
    }
    & $sdk $program --test-control-otp . > "$run/control-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/control-rejections.txt") -ne 27) {
        throw 'Negative control generator case failed'
    }
    & $sdk $program --test-service-otp . > "$run/service-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/service-rejections.txt") -ne 32) {
        throw 'Negative service generator case failed'
    }
    & $sdk $program --test-manager-otp . > "$run/manager-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/manager-rejections.txt") -ne 30) {
        throw 'Negative manager generator case failed'
    }
    & $sdk $program --test-compiler-otp . > "$run/compiler-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/compiler-rejections.txt") -ne 39) {
        throw 'Negative compiler generator case failed'
    }
    & $sdk $program --test-library-otp . > "$run/library-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/library-rejections.txt") -ne 48) {
        throw 'Negative library generator case failed'
    }
    & $sdk $program --test-server-otp . > "$run/server-rejections.txt"
    if ($LASTEXITCODE -or [int](Get-Content -Raw "$run/server-rejections.txt") -ne 36) {
        throw 'Negative server generator case failed'
    }
    git -C $otp show "${tag}:lib/compiler/test/beam_debug_info_SUITE.erl" > "$run/beam_debug_info_SUITE.erl"
    if ($LASTEXITCODE) { throw 'Missing compiler suite source' }
    & $escript "$tool/capture.escript" . $run
    if ($LASTEXITCODE) { throw 'Oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --linked
    if ($LASTEXITCODE) { throw 'Linked oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --traversal
    if ($LASTEXITCODE) { throw 'Traversal oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --control
    if ($LASTEXITCODE) { throw 'Control oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --service
    if ($LASTEXITCODE) { throw 'Service oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --manager
    if ($LASTEXITCODE) { throw 'Manager oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --compiler
    if ($LASTEXITCODE) { throw 'Compiler oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --library
    if ($LASTEXITCODE) { throw 'Library oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --server
    if ($LASTEXITCODE) { throw 'Server oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --monitor
    if ($LASTEXITCODE) { throw 'Monitor oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --prefix
    if ($LASTEXITCODE) { throw 'List prefix oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --tails
    if ($LASTEXITCODE) { throw 'List tail oracle capture failed' }
    & $escript "$tool/capture.escript" . $run --keys
    if ($LASTEXITCODE) { throw 'List key oracle capture failed' }
    & $sdk build $tool @common --artifacts-path "$run/ordinary" > "$run/ordinary.log"
    if ($LASTEXITCODE) { throw "Replay build failed. See $run/ordinary.log" }
    & $sdk "$run/ordinary/$runner" --admission "$run/beam_debug_info_SUITE.beam" > "$run/admission.json"
    if ($LASTEXITCODE) { throw "Full suite admission probe failed. See $run/admission.json" }
    $admission = Get-Content -Raw "$run/admission.json" | ConvertFrom-Json
    if ($admission.imageSha256 -ne (Get-FileHash "$run/beam_debug_info_SUITE.beam").Hash) {
        throw 'Incorrect suite image in admission report'
    }
    if ($admission.status -ne 'prepared') {
        throw "Complete debug suite must prepare successfully. See $run/admission.json"
    }
    foreach ($mode in 'Managed','Beam','Connected') {
        Invoke-DirectReplay $mode "$run/ordinary/$runner"
    }

    foreach ($mode in 'Managed','Beam') {
        Invoke-LinkedReplay $mode "$run/ordinary/$runner"
        Invoke-ControlReplay $mode "$run/ordinary/$runner"
        Invoke-ServiceReplay $mode "$run/ordinary/$runner"
        Invoke-ServerReplay $mode "$run/ordinary/$runner"
        Invoke-ManagerReplay $mode "$run/ordinary/$runner"
        Invoke-LibraryReplay $mode "$run/ordinary/$runner"
        Invoke-CompilerReplay $mode "$run/ordinary/$runner"
        Invoke-MonitorReplay $mode "$run/ordinary/$runner"
        Invoke-ListReplay $mode "$run/ordinary/$runner" Keys
        Invoke-ListReplay $mode "$run/ordinary/$runner" Prefix
        Invoke-ListReplay $mode "$run/ordinary/$runner" Tails
    }
    foreach ($mode in 'Managed','Beam','Connected','OriginalLists') {
        Invoke-TraversalReplay $mode "$run/ordinary/$runner"
    }
    & $sdk "$run/ordinary/$runner" --linked-admission "$run/linked-admission.etf" > "$run/linked-admission.json"
    if ($LASTEXITCODE) { throw "Linked import probe failed. See $run/linked-admission.json" }
    & $sdk build $tool @common --artifacts-path "$run/stripped" -p:DirectOtpManagedOnly=true "-p:CustomAfterMicrosoftCommonTargets=$targets" > "$run/stripped.log"
    if ($LASTEXITCODE) { throw "Isolated build failed. See $run/stripped.log" }
    $dir = Split-Path "$run/stripped/$runner"
    if ((Test-Path "$dir/Erlang.Runtime.Beam.dll") -or (Get-ChildItem $dir -Filter '*.beam' -Recurse)) {
        throw 'BEAM interpreter or image present'
    }
    $files = Get-ChildItem $dir -Filter '*.dll' -Recurse
    foreach ($file in $files) {
        # The Windows host copies its native variadic ABI bridge next to the managed assemblies.
        if ($file.Name -eq 'Erlang.Nif.WindowsVariadic.dll') {
            $native = 'src/Runtime/Erlang.Runtime.Core/runtimes/win-x64/native/Erlang.Nif.WindowsVariadic.dll'
            if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash $native).Hash) { throw 'Unexpected NIF bridge' }
            continue
        }
        $assembly = [Reflection.Assembly]::LoadFile($file.FullName)
        if ($assembly.GetManifestResourceNames() -match 'PinnedOtp|\.beam$') {
            throw "Pinned resource found in $($file.Name)"
        }
    }
    $files.Name | Sort-Object | Set-Content "$run/isolated-assemblies.txt"
    if ($WithTests -or $GeneratorTests) {
        $tests = (Resolve-Path -LiteralPath 'tests/Erlang.Tests').ProviderPath
        & $sdk build $tests @common --artifacts-path "$run/ordinary" > "$run/host.log"
        if ($LASTEXITCODE) { throw "Host build failed. See $run/host.log" }
        $parameters = @('--report',"$run/host.json")
        $names = @('GenContractNames','DirectOtpTestNames','LinkedOtpTestNames','TraversalOtpTestNames','ControlOtpTestNames','ServiceOtpTestNames','ServerOtpTestNames','ManagerOtpTestNames','LibraryOtpTestNames','CompilerOtpTestNames')
        $expected = 85
        if ($WithTests) {
            $names += @('LibraryCollectionsNames','ManagedSetsTestNames','ManagedDictTestNames','ManagedGbTreesTestNames','ManagedGbSetsTestNames','ManagedArrayTestNames','ManagedSofsTestNames','ManagedCerlTestNames','ManagedCerlTreesTestNames','ManagedCerlClausesTestNames','BeamTrimmedExceptionNames')
            $expected += 43
        }
        foreach ($name in $names) {
            $body = [IO.File]::ReadAllText("$tests/Compiler/Integration/$name.cs")
            foreach ($match in [regex]::Matches($body, '"(runtime/[^"]+)"')) {
                $parameters += @('--case',$match.Groups[1].Value)
            }
        }
        & $sdk "$run/ordinary/bin/Erlang.Tests/release/Erlang.Tests.dll" @parameters > "$run/host-tests.log"
        if ($LASTEXITCODE) { throw "Host cases failed. See $run/host-tests.log" }
        $report = Get-Content "$run/host.json" -Raw | ConvertFrom-Json
        if ($report.SelectedCount -ne $expected -or $report.Passed -ne $expected) { throw 'Host case count changed' }
    }
    foreach ($name in $variables) {
        if ($name -eq 'PATH' -or $name.StartsWith('ERL')) {
            [Environment]::SetEnvironmentVariable($name, $null, 'Process')
        }
    }
    Invoke-DirectReplay Isolated "$run/stripped/$runner"
    Invoke-LinkedReplay Isolated "$run/stripped/$runner"
    Invoke-TraversalReplay Isolated "$run/stripped/$runner"
    Invoke-ControlReplay Isolated "$run/stripped/$runner"
    Invoke-ServiceReplay Isolated "$run/stripped/$runner"
    Invoke-ServerReplay Isolated "$run/stripped/$runner"
    Invoke-ManagerReplay Isolated "$run/stripped/$runner"
    Invoke-LibraryReplay Isolated "$run/stripped/$runner"
    Invoke-CompilerReplay Isolated "$run/stripped/$runner"
    Invoke-MonitorReplay Isolated "$run/stripped/$runner"
    Invoke-ListReplay Isolated "$run/stripped/$runner" Keys
    Invoke-ListReplay Isolated "$run/stripped/$runner" Prefix
    Invoke-ListReplay Isolated "$run/stripped/$runner" Tails
} finally {
    foreach ($name in $saved.Keys) {
        [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process')
    }
}
& $escript (Join-Path $PSScriptRoot 'report.escript') $run
if ($LASTEXITCODE) { throw "Could not aggregate reports in $run" }
Write-Host "Reports in $run"
