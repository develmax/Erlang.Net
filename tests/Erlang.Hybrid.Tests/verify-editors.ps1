param(
    [string]$Ide = "$env:ProgramFiles/Microsoft Visual Studio/18/Community/Common7/IDE",
    [string]$Code = "$env:LOCALAPPDATA/Programs/Microsoft VS Code/Code.exe",
    [switch]$Interactive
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
        return
    }
    $env:ERLANG_IDE_REPORT = "$work/result.txt"
    # Trust only the disposable test fixture. Never open the checkout with trust disabled.
    $fixture = New-Item -ItemType Directory "$work/fixture"
    $source = Copy-Item 'examples/InlineErlang/Program.cs' $fixture.FullName -PassThru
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
            if ($test.Name -eq 'Code' -and !(Select-String $env:ERLANG_IDE_REPORT -Pattern 'PASS scoped rename preview' -Quiet)) {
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
