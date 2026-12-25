param(
    [string]$Ide = "$env:ProgramFiles/Microsoft Visual Studio/18/Community/Common7/IDE",
    [string]$Code = "$env:LOCALAPPDATA/Programs/Microsoft VS Code/Code.exe",
    [switch]$Interactive,
    [switch]$StageVsExtension
)
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/../.."
$previousReport = $env:ERLANG_IDE_REPORT
try {
    $work = New-Item -ItemType Directory "artifacts/inline-hosts-$([guid]::NewGuid())"
    Write-Host "Logs in $work"
    # Passing a csproj lets devenv pick up the entire repository solution.
    # Use the tool built by verify.ps1 and build only the consumer here.
    $solution = Join-Path $work 'InlineErlang.slnx'
    [IO.File]::WriteAllText($solution, '<Solution><Project Path="../../examples/InlineErlang/InlineErlang.csproj" /></Solution>')
    if ($StageVsExtension) {
        if (!$Interactive) { throw 'Use -StageVsExtension with -Interactive.' }
        # Only deploy into the dedicated test hive, never the default VS profile.
        $profiles = @(Get-ChildItem "$env:LOCALAPPDATA\Microsoft\VisualStudio" -Directory -Filter '18.0_*ErlangInlineUI')
        if ($profiles.Count -ne 1) { throw 'Start -Interactive once to create a unique VS 18 ErlangInlineUI profile, then close it.' }
        $extensions = Join-Path $profiles[0].FullName 'Extensions'
        $destination = Join-Path $extensions 'Erlang.Net.InlineTest'
        $package = (Resolve-Path 'artifacts/vs2026/package').Path
        if (!(Test-Path "$package/Erlang.Net.VisualStudio.dll")) { throw 'Build the VSIX first.' }
        $null = New-Item -ItemType Directory -Force $destination
        Copy-Item "$package/*" $destination -Recurse -Force
        # Discovery of an unpacked VSIX alone does not enable its MEF assets.
        # Use the VS installation's private registry tool only for this test suffix.
        [xml]$manifest = Get-Content (Join-Path $package 'extension.vsixmanifest') -Raw
        $identity = $manifest.PackageManifest.Metadata.Identity
        if ($identity.Id -ne 'Erlang.Net.VisualStudio.42f7a964-05e4-42eb-a31f-81b93c5c5361' -or !$identity.Version) {
            throw 'Expected the Erlang.Net VSIX identity.'
        }
        $registration = "$($identity.Id),$($identity.Version)"
        $key = 'ExtensionManager\EnabledExtensions'
        $reg = Join-Path $Ide 'VsRegEdit.exe'
        $install = (Resolve-Path "$Ide/../..").Path
        & $reg set $install ErlangInlineUI HKCU $key $registration string ($destination + '\')
        if ($LASTEXITCODE) { throw 'Could not enable Erlang.Net in the test profile. Close its Visual Studio window first.' }
        & $reg read $install ErlangInlineUI HKCU $key $registration string
        if ($LASTEXITCODE) { throw 'Could not verify the test extension registration.' }
        $stamp = Join-Path $extensions 'extensions.configurationchanged'
        if (Test-Path $stamp) { (Get-Item $stamp).LastWriteTime = Get-Date }
        else { $null = New-Item -ItemType File $stamp }
        # A profile that was already used may retain a catalog without the new MEF exports.
        $cache = Join-Path $profiles[0].FullName 'ComponentModelCache'
        if (Test-Path $cache) {
            Rename-Item -LiteralPath $cache -NewName "ComponentModelCache.before-inline-$([guid]::NewGuid())"
        }
        $refresh = Start-Process "$Ide/devenv.com" -ArgumentList @(
            '/RootSuffix', 'ErlangInlineUI', '/UpdateConfiguration', '/Log', ('"' + $work + '\UpdateConfiguration.xml"')
        ) -PassThru -WindowStyle Hidden
        if (!$refresh.WaitForExit(120000) -or $refresh.ExitCode) { throw 'Unable to refresh the experimental Visual Studio profile.' }
        Write-Host "Staged Visual Studio extension in $destination"
    }
    if ($Interactive) {
        # Leave the windows open for manual checks. Keep workspace trust prompts enabled.
        $sample = (Resolve-Path 'examples/InlineErlang').Path
        $uiArgs = @(
            "--user-data-dir=$work/data", "--extensions-dir=$work/extensions",
            "--extensionDevelopmentPath=$PWD/artifacts/vscode/stage/extension",
            '--skip-welcome', '--skip-release-notes', '--new-window', $sample, "$sample\Program.cs"
        ) | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }
        Start-Process $Code -ArgumentList $uiArgs -WindowStyle Normal
        Start-Process "$Ide/devenv.exe" -ArgumentList @(
            ('"' + $solution + '"'), '/RootSuffix', 'ErlangInlineUI', '/Log', ('"' + $work + '\ActivityLog.xml"')
        ) -WindowStyle Normal
        Write-Host 'Interactive windows requested. No automated assertions run in this mode.'
        if ($StageVsExtension) {
            $catalog = Join-Path $cache 'Microsoft.VisualStudio.Default.catalogs'
            for ($i = 0; $i -lt 60; $i++) {
                Start-Sleep 1
                if (!(Test-Path $catalog)) { continue }
                try { $entries = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($catalog)) }
                catch [IO.IOException] { continue }
                if ($entries.Contains('Erlang.Net.VisualStudio')) {
                    Write-Host 'PASS Visual Studio discovered the Erlang.Net editor component'
                    return
                }
            }
            throw 'Erlang.Net was not found in the test profile MEF catalog. Check Manage Extensions and ActivityLog.xml.'
        }
        return
    }
    node "$PSScriptRoot/mixed-server.js" write "$work/mixed.in"
    if ($LASTEXITCODE) { throw 'Creating mixed language requests failed.' }
    $server = Start-Process dotnet -ArgumentList 'artifacts/vscode/stage/extension/server/Erlang.LanguageServer.dll' `
        -WindowStyle Hidden -PassThru -RedirectStandardInput "$work/mixed.in" -RedirectStandardOutput "$work/mixed.out"
    if (!$server.WaitForExit(60000) -or $server.ExitCode) { throw 'Mixed language server failed.' }
    node "$PSScriptRoot/mixed-server.js" read "$work/mixed.out"
    if ($LASTEXITCODE) { throw 'Mixed language server assertions failed.' }
    $env:ERLANG_IDE_REPORT = "$work/result.txt"
    # Trust only the disposable test fixture. Never open the checkout with trust disabled.
    $fixture = New-Item -ItemType Directory "$work/fixture"
    $source = Copy-Item 'examples/InlineErlang/Program.cs' $fixture.FullName -PassThru
    Copy-Item 'examples/InlineErlang/Order.cs' $fixture.FullName
    Copy-Item 'examples/InlineErlang/Calculator.cs' $fixture.FullName
    $digest = (Get-FileHash $source.FullName -Algorithm SHA256).Hash
    $map = Get-ChildItem 'examples/InlineErlang/obj/Debug/net10.0/inline/*/Program.g.cs.map.json' |
        ForEach-Object { Get-Content $_.FullName -Raw | ConvertFrom-Json } |
        Where-Object { $_.digest -eq $digest } | Select-Object -First 1
    if (!$map) { throw 'Build examples/InlineErlang in Debug to refresh the binding map.' }
    $map.source = $source.FullName
    $bindings = New-Item -ItemType Directory "$fixture/obj/Debug/net10.0/inline/test"
    [IO.File]::WriteAllText("$bindings/Program.g.cs.map.json", ($map | ConvertTo-Json -Depth 6 -Compress))
    $codeArgs = @(
        "--user-data-dir=$work/data", "--extensions-dir=$work/extensions",
        "--extensionDevelopmentPath=$PWD/artifacts/vscode/stage/extension",
        "--extensionTestsPath=$PSScriptRoot/vscode.js",
        '--skip-welcome', '--skip-release-notes', '--disable-crash-reporter',
        '--disable-telemetry', '--verbose', '--disable-workspace-trust', $fixture.FullName
    )
    $vsArgs = @($solution, '/Rebuild', 'Debug', '/RootSuffix', 'ErlangInline2701',
        '/Out', (Join-Path $work 'build.log'), '/Log', (Join-Path $work 'ActivityLog.xml'))
    Write-Host 'Running headless checks. Use -Interactive to open both editors instead.'
    $failures = @()
    foreach ($test in @(
        @{ Name='Code'; Exe=$Code; Arguments=$codeArgs },
        @{ Name='VS'; Exe="$Ide/devenv.com"; Arguments=$vsArgs }
    )) {
        try {
            # devenv treats quoted switches as file names. Quote only paths containing spaces.
            $arguments = $test.Arguments | ForEach-Object {
                if ($_ -match '\s') { '"' + $_ + '"' } else { $_ }
            }
            Write-Host "$($test.Name) $($arguments -join ' ')"
            $process = Start-Process $test.Exe -ArgumentList $arguments -PassThru -WindowStyle Hidden `
                -RedirectStandardOutput "$work/$($test.Name).log" -RedirectStandardError "$work/$($test.Name).err"
            if (!$process.WaitForExit(300000)) { throw "Timeout for PID $($process.Id)" }
            if ($process.ExitCode) { throw "Exit code $($process.ExitCode)" }
            if ($test.Name -eq 'Code' -and !(Select-String $env:ERLANG_IDE_REPORT -Pattern 'PASS C# attribute range tokens' -Quiet)) {
                throw 'Missing extension host assertions'
            }
            if ($test.Name -eq 'VS' -and !(Test-Path "$work/build.log")) { throw 'Missing devenv build log' }
            Write-Host "PASS $($test.Name)"
        } catch { $failures += "$($test.Name) $_" }
    }
    if ($failures) { throw ($failures -join [Environment]::NewLine) }
}
finally {
    $env:ERLANG_IDE_REPORT = $previousReport
    Pop-Location
}
