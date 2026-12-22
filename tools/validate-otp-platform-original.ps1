param(
    [Parameter(Mandatory)][string]$ManagedDirectory,
    [string]$Admission = 'artifacts/library376-official-compiler/official-admission.json',
    [string]$Output = 'artifacts/otp-platform-original'
)
. "$PSScriptRoot/project-layout.ps1"
$ErrorActionPreference = 'Stop'
$profile = Get-Content -LiteralPath $Admission -Raw | ConvertFrom-Json
if ($profile.SourceCommit -cne '6c3c93a67d57d665c2fe204fcf587cb22eaf328f' -or -not $profile.EveryExtractedFileMatchesArchive) { throw 'Unadmitted original OTP provider' }
if ((Get-FileHash -LiteralPath $profile.ExecutionManifestPath -Algorithm SHA256).Hash -cne $profile.ExecutionManifestSha256) { throw 'Original provider inventory changed' }
$files = Get-Content -LiteralPath $profile.ExecutionManifestPath -Raw | ConvertFrom-Json
$selected = @($files | Where-Object { $_.Path -eq 'bin/erl.exe' -or $_.Path -match '^erts-[^/]+/bin/(erl.exe|beam.smp.dll)$' -or $_.Path -match '^lib/(os_mon-2.12.2/ebin/[^/]+|odbc-2.17.3/ebin/[^/]+|stdlib-8.1.3/ebin/(lists|io_lib|io|unicode_util))\.beam$' })
if ($selected.Count -ne 18) { throw 'Original Platform execution bindings are incomplete' }
foreach ($file in $selected) {
    if ((Get-FileHash -LiteralPath (Join-Path $profile.InstalledOtpRoot $file.Path) -Algorithm SHA256).Hash -cne $file.Sha256) { throw "Original execution file changed: $($file.Path)" }
}
$packagedFiles = 0
foreach ($library in @('OsMon', 'Odbc')) {
    $directory = (Resolve-OriginalLibraryDirectory $library)
    $provenance = Get-Content -LiteralPath "$directory/provenance.json" -Raw | ConvertFrom-Json
    # The runner rebuilds its inventory JSON; ordering/serialization is not release identity.
    # Bind the same immutable archive and verify every packaged file below.
    if ($provenance.SourceCommit -cne $profile.SourceCommit -or $provenance.ArchiveSha256 -cne $profile.ArchiveSha256 -or $provenance.ReleaseTag -cne $profile.ReleaseTag) { throw 'Packaged library provider differs' }
    foreach ($file in $provenance.Files) {
        $relative = "lib/$($provenance.Application)-$($provenance.Version)/$($file.Path)"
        $binding = @($files | Where-Object Path -CEQ $relative)
        if ($binding.Count -ne 1 -or $binding[0].Sha256 -cne $file.Sha256 -or (Get-FileHash -LiteralPath "$directory/Otp/$($file.Path)" -Algorithm SHA256).Hash -cne $file.Sha256) { throw "Packaged original file differs: $relative" }
        $packagedFiles++
    }
}
if ($packagedFiles -ne 35) { throw 'Incomplete Platform file inventory' }
$fixtureDirectory = (Resolve-Path 'tests/Erlang.Otp.Platform.Library.Tests/Fixtures').Path
$fixture = Get-Content -LiteralPath (Join-Path $fixtureDirectory 'fixture.json') -Raw | ConvertFrom-Json
if ($fixture.SourceCommit -cne $profile.SourceCommit -or $fixture.Outcomes -ne 875) { throw 'Observer provenance differs' }
if ($fixture.Serialization -cne 'term_to_binary/2 with deterministic option; whole term') { throw 'Original observer serialization contract differs' }
foreach ($include in $fixture.CompilerIncludes) {
    if ((Get-FileHash -LiteralPath (Resolve-OriginalFixturePath $include.Path) -Algorithm SHA256).Hash -cne $include.Sha256) { throw 'Original observer include differs' }
}
if ($fixture.CompilerBindings.Count -ne 3) { throw 'Observer compiler bindings are incomplete' }
foreach ($binding in $fixture.CompilerBindings) {
    $admitted = @($files | Where-Object Path -CEQ $binding.Path)
    if ($admitted.Count -ne 1 -or $admitted[0].Sha256 -cne $binding.Sha256 -or (Get-FileHash -LiteralPath (Join-Path $profile.InstalledOtpRoot $binding.Path) -Algorithm SHA256).Hash -cne $binding.Sha256) { throw 'Observer compiler provider differs' }
}
foreach ($file in $fixture.Files.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath (Join-Path $fixtureDirectory $file.Name) -Algorithm SHA256).Hash -cne $file.Value) { throw "Observer file changed: $($file.Name)" }
}
New-Item -ItemType Directory -Path $Output -Force | Out-Null
$originalPath = [IO.Path]::GetFullPath((Join-Path $Output 'original-values.etf'))
$pathBase64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($originalPath))
$evaluation = 'P=self(),spawn(otp_platform476_observer,worker,[P]),receive {finished,R}->ok=file:write_file(base64:decode("' + $pathBase64 + '"),term_to_binary(R,[deterministic])),io:format("~w~n",[R]),halt() after 30000->halt(2) end.'
$start = [Diagnostics.ProcessStartInfo]::new((Join-Path $profile.InstalledOtpRoot 'bin/erl.exe'))
$start.UseShellExecute = $false
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
foreach ($argument in @('+S','1','-noshell','-noinput','-pa',$fixtureDirectory,'-eval',$evaluation)) { $start.ArgumentList.Add($argument) }
$process = [Diagnostics.Process]::Start($start)
try {
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(45000)) { $process.Kill($true); $process.WaitForExit(); throw 'Original Platform observer timed out' }
    [IO.File]::WriteAllText((Join-Path $Output 'stdout.txt'), $stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $Output 'stderr.txt'), $stderr.GetAwaiter().GetResult())
    if ($process.ExitCode -ne 0) { throw 'Original Platform observer failed' }
    $originalHash = (Get-FileHash -LiteralPath $originalPath -Algorithm SHA256).Hash
    $managedHash = (Get-FileHash -LiteralPath (Join-Path $ManagedDirectory 'managed-values.etf') -Algorithm SHA256).Hash
    if ($originalHash -cne $fixture.Files.'original-values.etf' -or $managedHash -cne $originalHash) { throw 'Whole Platform outcomes/stacks differ from original OTP' }

    # Preserve the original-only identity-bearing stacks separately. They are not managed passes.
    $identityPath = [IO.Path]::GetFullPath((Join-Path $Output 'identity-reference-original.etf'))
    $identityBase64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($identityPath))
    $identityEvaluation = 'P=self(),spawn(fun()->P!{finished,otp_platform476_observer:identity_reference()} end),receive {finished,R}->true=(length(R)=:=9),true=lists:all(fun({_,{caught,error,function_clause,[{lists,dropwhile_1,[F,_],_}|_]}})->is_function(F,1);(_)->false end,R),ok=file:write_file(base64:decode("' + $identityBase64 + '"),term_to_binary(R,[deterministic])),halt() after 30000->halt(2) end.'
    & (Join-Path $profile.InstalledOtpRoot 'bin/erl.exe') '+S' '1' '-noshell' '-noinput' '-pa' $fixtureDirectory '-eval' $identityEvaluation
    if ($LASTEXITCODE -ne 0) { throw 'Original identity-reference collection failed' }
    @{ OriginalOnly = $true; ManagedAcceptance = $false; Outcomes = 9; RawEtfSha256 = (Get-FileHash -LiteralPath $identityPath -Algorithm SHA256).Hash; Boundary = $fixture.IdentityBoundary } | ConvertTo-Json | Set-Content (Join-Path $Output 'identity-reference.json')
    $legacyFixture = Join-Path $fixtureDirectory 'ApplyLegacy477'
    $legacyManifest = Get-Content -LiteralPath (Join-Path $legacyFixture 'fixture.json') -Raw | ConvertFrom-Json
    if ($legacyManifest.Outcomes -ne 875 -or -not $legacyManifest.OriginalObserverUnchangedFrom476) { throw 'Legacy observer contract differs' }
    foreach ($file in $legacyManifest.Files.PSObject.Properties) {
        if ((Get-FileHash -LiteralPath (Join-Path $legacyFixture $file.Name) -Algorithm SHA256).Hash -cne $file.Value) { throw 'Legacy observer hash differs' }
    }
    $legacyOutput = Join-Path $Output 'legacy'
    New-Item -ItemType Directory -Path $legacyOutput -Force | Out-Null
    $legacyPath = [IO.Path]::GetFullPath((Join-Path $legacyOutput 'original-values.etf'))
    $legacyBase64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($legacyPath))
    $legacyEvaluation = $evaluation.Replace($pathBase64, $legacyBase64)
    $start.ArgumentList[5] = $legacyFixture
    $start.ArgumentList[7] = $legacyEvaluation
    $legacyProcess = [Diagnostics.Process]::Start($start)
    try {
        $legacyStdout = $legacyProcess.StandardOutput.ReadToEndAsync()
        $legacyStderr = $legacyProcess.StandardError.ReadToEndAsync()
        if (-not $legacyProcess.WaitForExit(45000)) { $legacyProcess.Kill($true); $legacyProcess.WaitForExit(); throw 'Legacy original observer timed out' }
        [IO.File]::WriteAllText((Join-Path $legacyOutput 'stdout.txt'), $legacyStdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $legacyOutput 'stderr.txt'), $legacyStderr.GetAwaiter().GetResult())
        if ($legacyProcess.ExitCode -ne 0) { throw 'Legacy original observer failed' }
    } finally { $legacyProcess.Dispose() }
    $legacyHash = (Get-FileHash -LiteralPath $legacyPath -Algorithm SHA256).Hash
    if ($legacyHash -cne $legacyManifest.Files.'original-values.etf' -or $legacyHash -cne (Get-FileHash -LiteralPath (Join-Path $ManagedDirectory 'legacy/managed-values.etf') -Algorithm SHA256).Hash) { throw 'Unchanged anonymous worker still differs from original OTP' }
    @{ Passed = $true; Outcomes = 875; RawEtfSha256 = $legacyHash; ObserverUnchangedFrom476 = $true; Comparison = 'Whole deterministic raw ETF; no projection, frame removal or identity mapping' } | ConvertTo-Json | Set-Content (Join-Path $legacyOutput 'completion.json')
    @{ Passed = $true; Outcomes = 875; PackagedOriginalFiles = $packagedFiles; RawEtfSha256 = $originalHash; SourceCommit = $profile.SourceCommit; ExecutionBindings = $selected; Serialization = 'term_to_binary/2 deterministic'; Comparison = 'Whole deterministic raw ETF; no projection, frame removal or identity mapping' } | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $Output 'completion.json')
} finally { $process.Dispose() }
