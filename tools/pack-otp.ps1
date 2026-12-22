[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OtpRoot,
    [Parameter(Mandatory,ParameterSetName='Prepared')][string]$PreparedRoot,
    [Parameter(Mandatory,ParameterSetName='Source')][string]$OtpRepository,
    [Parameter(Mandatory)][string]$Feed,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("erlang-otp-" + [Guid]::NewGuid())),
    [ValidateRange(1,64)][int]$Jobs = 4
)
$ErrorActionPreference = 'Stop'
$OtpRoot = (Resolve-Path $OtpRoot).Path
if ($PreparedRoot) { $PreparedRoot = (Resolve-Path $PreparedRoot).Path }
if ($OtpRepository) { $OtpRepository = (Resolve-Path $OtpRepository).Path }
$Feed = (Resolve-Path $Feed).Path
$Work = [IO.Path]::GetFullPath($Work)
if ((Get-Content "$OtpRoot/releases/29/OTP_VERSION" -Raw).Trim() -ne '29.2.1') { throw 'Expected OTP 29.2.1' }
if (!(Test-Path "$Feed/Erlang.Net.Runtime.Clr.0.1.0.nupkg")) { throw 'Pack the base feed first' }
$flags = 'ERLANG_CORPUS_CSHARP','ERLANG_CORPUS_OTP_PACKAGES','ERLANG_BEAM_CORPUS_PROGRESS'
$previous = @{}
foreach ($key in $flags) { $previous[$key] = [Environment]::GetEnvironmentVariable($key) }
Push-Location "$PSScriptRoot/.."
try {
    New-Item -ItemType Directory $Work | Out-Null
    Write-Host "Corpus output $Work"
    $corpus = 'tools/Validation/Erlang.BeamCorpus'
    $sdk = 'tools/Build/Erlang.Otp.Sdk'
    py -3 -B "$corpus/verify-release.py" before $OtpRoot $Work 0
    if ($LASTEXITCODE) { throw 'OTP input verification failed' }
    if ($OtpRepository) {
        & "$corpus/Prepare-ReleaseInputs.ps1" -Installation $OtpRoot -OtpRepository $OtpRepository -Work $Work
        $PreparedRoot = $Work
    }
    foreach ($project in $corpus,$sdk) {
        dotnet build $project -c Release -m:1 -v:q
        if ($LASTEXITCODE) { throw "Build failed for $project" }
    }
    foreach ($key in $flags) { [Environment]::SetEnvironmentVariable($key, '1') }
    dotnet "$corpus/bin/Release/net10.0/Erlang.BeamCorpus.dll" $OtpRoot "$Work/report.json" `
        "$PreparedRoot/public-key" "$PreparedRoot/headers" --modules-file "$Work/queue.txt" --jobs $Jobs
    if ($LASTEXITCODE) { throw 'OTP CLR generation failed' }
    py -3 -B "$corpus/verify-managed.py" $Work
    if ($LASTEXITCODE) { throw 'Invalid CLR corpus' }
    dotnet "$sdk/bin/Release/net10.0/Erlang.Otp.Sdk.dll" pack . "$Work/report.json" $Feed $OtpRoot
    if ($LASTEXITCODE) { throw 'OTP packing failed' }
}
finally {
    foreach ($key in $flags) { [Environment]::SetEnvironmentVariable($key, $previous[$key]) }
    Pop-Location
}
