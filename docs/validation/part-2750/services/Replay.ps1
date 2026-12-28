#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName='Linked')]
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][string]$Work,
    [Parameter(Mandatory,ParameterSetName='Linked')][string]$Release,
    [Parameter(Mandatory,ParameterSetName='Linked')][string]$OtpRoot,
    [Parameter(ParameterSetName='Linked')][string]$OtpCheckout,
    [Parameter(Mandatory,ParameterSetName='Stripped')][string]$Stripped,
    [string]$DotNet = (Get-Command dotnet -CommandType Application).Source
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $IsWindows) { throw 'The recorded OTP authority and file contracts require Windows.' }
$linked = $PSCmdlet.ParameterSetName -eq 'Linked'
$Root = (Resolve-Path -LiteralPath $Root).Path
$DotNet = (Resolve-Path -LiteralPath $DotNet).Path
$source = if ($linked) { (Resolve-Path -LiteralPath $Release).Path } else { (Resolve-Path -LiteralPath $Stripped).Path }
$Work = [IO.Path]::GetFullPath($Work, $PWD.Path)
$parent = Get-Item -LiteralPath (Split-Path -Parent $Work)
if ((Test-Path -LiteralPath $Work) -or $parent.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
    throw 'Use a new work directory below an existing local directory.'
}
[void][IO.Directory]::CreateDirectory($Work)
Write-Host "Service evidence in $Work"

function New-ServiceFolder([string]$Name) {
    $path = Join-Path $Work $Name
    if (Test-Path -LiteralPath $path) { throw "Directory already present $path" }
    return [IO.Directory]::CreateDirectory($path).FullName
}

function Get-ServiceHash([string]$File, [switch]$Text) {
    if (-not $Text) { return (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash.ToLowerInvariant() }
    # Normalize CRLF without decoding or discarding non-ASCII bytes.
    $bytes = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($File)).Replace([string][char]13 + [char]10, [string][char]10)
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::Latin1.GetBytes($bytes))).ToLowerInvariant()
}

function Assert-ServiceInput([string]$File, [string]$Expected, [switch]$Text) {
    if ((Get-ServiceHash $File -Text:$Text) -ne $Expected) { throw "Different SHA-256 for $File" }
}

function Compare-ServicePacket([string]$File, [string]$Name) {
    Assert-ServiceInput $File $pins.packets[$Name]
    $expected = [IO.File]::ReadAllBytes("$tests/Resources/Beam/$Name")
    if (-not [Linq.Enumerable]::SequenceEqual($expected, [IO.File]::ReadAllBytes($File))) {
        throw "Fixture bytes differ for $Name"
    }
}

function Invoke-ServiceProcess {
    param([string]$Name, [string]$Program, [string[]]$Arguments, [string]$Folder, [int]$Seconds, [switch]$Isolate)
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Program
    $info.CreateNoWindow = $true
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $Folder
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    foreach ($key in @('ERL_LIBS','ERL_FLAGS','ERL_AFLAGS','ERL_ZFLAGS','ERL_ROOTDIR','ERLANG_HOME','WSLENV',
                       'DOTNET_STARTUP_HOOKS','DOTNET_ADDITIONAL_DEPS','DOTNET_SHARED_STORE')) {
        [void]$info.Environment.Remove($key)
    }
    $info.Environment['TEMP'] = $temporary
    $info.Environment['TMP'] = $temporary
    $info.Environment['ERL_CRASH_DUMP'] = "$Work/$Name.dmp"
    $info.Environment['DOTNET_ROOT'] = Split-Path -Parent $DotNet
    $info.Environment['DOTNET_PROCESSOR_COUNT'] = '1'
    $info.Environment['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    $info.Environment['DOTNET_NOLOGO'] = '1'
    $info.Environment['DOTNET_CLI_USE_MSBUILD_SERVER'] = '0'
    $info.Environment['MSBUILDDISABLENODEREUSE'] = '1'
    if ($Isolate) { $info.Environment['PATH'] = '' }
    $process = [Diagnostics.Process]::Start($info)
    try {
        $output = $process.StandardOutput.ReadToEndAsync()
        $errors = $process.StandardError.ReadToEndAsync()
        $done = $process.WaitForExit(1000 * $Seconds)
        if (-not $done) {
            $process.Kill($true)
            $process.WaitForExit()
        }
        $stdout = $output.GetAwaiter().GetResult()
        $stderr = $errors.GetAwaiter().GetResult()
        [IO.File]::WriteAllText("$Work/$Name.out", $stdout)
        [IO.File]::WriteAllText("$Work/$Name.err", $stderr)
        if (-not $done) { throw "$Name exceeded $Seconds seconds" }
        if ($process.ExitCode -ne 0) {
            throw "$Name failed with exit code $($process.ExitCode). See $Work/$Name.out and $Work/$Name.err"
        }
        Write-Host $stdout.TrimEnd()
    } finally {
        $process.Dispose()
    }
}

$temporary = New-ServiceFolder 'tmp'
$tests = "$Root/tests/Erlang.Tests"
$runner = New-ServiceFolder 'runner'
$runtime = New-ServiceFolder 'runner/runtime'
$fixtures = New-ServiceFolder 'fixtures'
$pins = Get-Content -LiteralPath "$PSScriptRoot/Pins.json" -Raw | ConvertFrom-Json -AsHashtable
$receipt = [ordered]@{
    mode = $PSCmdlet.ParameterSetName
    inputs = @{}
    fixtures = $pins.packets
    routes = @{}
    controller = Get-ServiceHash "$tests/Otp/Kernel/Safe/SafeSupervisorContract.Controller.cs"
    pins = Get-ServiceHash "$PSScriptRoot/Pins.json" -Text
}
$assemblies = @('Erlang.Runtime','Erlang.Otp.Kernel','Erlang.Otp.Stdlib','Erlang.Terms','Erlang.Serialization','Erlang.Beam.Format')
if ($linked) {
    $assemblies += 'Erlang.Runtime.Beam'
} else {
    $files = Get-ChildItem -LiteralPath $source -File -Recurse
    $dlls = @($files | Where-Object Extension -EQ '.dll')
    if (($files | Where-Object Extension -EQ '.beam') -or $dlls.Count -ne 6) {
        throw 'Expected a directory with just the six Erlang runtime and support DLLs and no BEAM images.'
    }
}
foreach ($assembly in $assemblies) {
    $name = "$assembly.dll"
    $receipt.inputs[$name] = Get-ServiceHash "$source/$name"
    Copy-Item -LiteralPath "$source/$name" -Destination $runtime
    Assert-ServiceInput "$runtime/$name" $receipt.inputs[$name]
}
foreach ($name in $pins.packets.Keys) {
    $file = "$tests/Resources/Beam/$name"
    Assert-ServiceInput $file $pins.packets[$name]
    Copy-Item -LiteralPath $file -Destination $fixtures
}
foreach ($file in @('Replay.csproj','Replay.cs','InitReplay.cs')) {
    Copy-Item -LiteralPath "$PSScriptRoot/$file" -Destination $runner
}
Invoke-ServiceProcess 'sdk' $DotNet @('--version') $Root 30
if ((Get-Content -LiteralPath "$Work/sdk.out" -Raw).Trim() -ne '10.0.400') { throw 'Expected SDK 10.0.400' }

$images = '-'
if ($linked) {
    $OtpRoot = (Resolve-Path -LiteralPath $OtpRoot).Path
    if ((Get-Content -LiteralPath "$OtpRoot/releases/29/OTP_VERSION" -Raw).Trim() -ne $pins.otp) { throw 'Expected OTP 29.2.1' }
    $receipt.otp = $pins.otp
    $receipt.source = $pins.commit
    if ($OtpCheckout) {
        $checkout = (Resolve-Path -LiteralPath $OtpCheckout).Path
        $tag = git -C $checkout rev-parse 'OTP-29.2.1^{commit}'
        if ($LASTEXITCODE -ne 0 -or $tag -ne $pins.commit) { throw 'Unexpected OTP-29.2.1 commit' }
        $receipt.verifiedTag = $tag
    }
    foreach ($key in $pins.platform.Keys) { Assert-ServiceInput "$OtpRoot/$key" $pins.platform[$key] }
    foreach ($key in $pins.scripts.Keys) { Assert-ServiceInput "$Root/$key" $pins.scripts[$key] -Text }
    $foundation = "$Root/src/Otp/Original/Foundation"
    $kernel = "$foundation/Erlang.Otp.Kernel.Beam/Otp"
    $stdlib = "$foundation/Erlang.Otp.Stdlib.Beam/Otp"
    $erts = "$foundation/Erlang.Otp.Erts.Beam/Otp"
    $images = "$kernel/ebin"
    foreach ($key in $pins.sources.Keys) {
        $file = $key.Replace('lib/kernel/', "$kernel/").Replace('lib/stdlib/src/', "$stdlib/").Replace('erts/preloaded/', "$erts/")
        Assert-ServiceInput $file $pins.sources[$key] -Text
    }
    foreach ($key in $pins.images.Keys) {
        $path = if ($key -eq 'init') { "$erts/ebin" } else { $images }
        $version = if ($key -eq 'init') { 'erts-17.1.4' } else { 'kernel-11.0.6' }
        Assert-ServiceInput "$path/$key.beam" $pins.images[$key]
        Assert-ServiceInput "$OtpRoot/lib/$version/ebin/$key.beam" $pins.images[$key]
    }
    Assert-ServiceInput "$tests/Fixtures/StandardBootOriginal412/init.beam" $pins.images.init
    foreach ($header in @('file.hrl','logger.hrl')) {
        Assert-ServiceInput "$OtpRoot/lib/kernel-11.0.6/include/$header" $pins.sources["lib/kernel/include/$header"] -Text
    }
    $tools = "$Root/tools/Validation"
    $captures = @(
        @('disk_reader_contract', "$tools/Erlang.DiskLogCompatibility/capture_reader.escript"),
        @('disk_service_contract', "$tools/Erlang.DiskLogCompatibility/capture_service.escript"),
        @('kernel_safe_environment', "$tools/Erlang.ApplicationEnvironmentCompatibility/capture_safe.escript", 'environment'),
        @('kernel_safe_controller', "$tools/Erlang.ApplicationEnvironmentCompatibility/capture_safe.escript", 'controller'),
        @('kernel_safe_owners', "$tools/Erlang.ApplicationEnvironmentCompatibility/capture_safe.escript", 'owners'),
        @('init_embedded_arguments', "$tools/Erlang.InitArgumentsCompatibility/capture.escript")
    )
    foreach ($row in $captures) {
        $name = $row[0]
        $folder = New-ServiceFolder "otp/$name"
        Invoke-ServiceProcess "otp-$name" "$OtpRoot/bin/escript.exe" $row[1..($row.Count-1)] $folder 30
        Compare-ServicePacket "$folder/$name.etf" "$name.etf"
    }
}

$offlineSource = New-ServiceFolder 'packages'
$build = @('build', "$runner/Replay.csproj", '-c', 'Release', '--artifacts-path', "$Work/build", '-m:1',
           "-p:RestoreSources=$offlineSource",
           '-p:UseSharedCompilation=false', '-p:NuGetAudit=false', '-p:ImportDirectoryBuildProps=false',
           '-p:ImportDirectoryBuildTargets=false', "-p:TestsRoot=$tests", "-p:Linked=$linked")
Invoke-ServiceProcess 'build' $DotNet $build $Root 720
$folder = "$Work/build/bin/Replay/release"
$program = "$folder/Replay.dll"
$receipt.runner = Get-ServiceHash $program
foreach ($name in $receipt.inputs.Keys) { Assert-ServiceInput "$folder/$name" $receipt.inputs[$name] }
$routes = if ($linked) { 'Managed','Beam' } else { 'Stripped' }
foreach ($route in $routes) {
    $output = New-ServiceFolder $route
    Invoke-ServiceProcess $route $DotNet @($program, $route, $fixtures, $images) $output 720 -Isolate:(-not $linked)
    $packets = @('disk_reader_contract','disk_service_contract','kernel_safe_owners')
    if ($route -ne 'Beam') { $packets += @('kernel_safe_environment','kernel_safe_controller') }
    foreach ($name in $packets) { Compare-ServicePacket "$output/$name.etf" "$name.etf" }
    $receipt.routes[$route] = $packets
}
$receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$Work/result.json" -Encoding utf8NoBOM
Write-Host "Passed all $($PSCmdlet.ParameterSetName) service checks."
