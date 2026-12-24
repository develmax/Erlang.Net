param(
    [string]$Ide = "$env:ProgramFiles/Microsoft Visual Studio/18/Community/Common7/IDE",
    [string]$Code = "$env:LOCALAPPDATA/Programs/Microsoft VS Code/Code.exe"
)
$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/../.."
$previousReport = $env:ERLANG_IDE_REPORT
try {
    $work = New-Item -ItemType Directory "artifacts/inline-hosts-$([guid]::NewGuid())"
    Write-Host "Logs in $work"
    $env:ERLANG_IDE_REPORT = "$work/result.txt"
    $codeArgs = @(
        "--user-data-dir=$work/data", "--extensions-dir=$work/extensions",
        "--extensionDevelopmentPath=$PWD/artifacts/vscode/stage/extension",
        "--extensionTestsPath=$PSScriptRoot/vscode.js",
        '--skip-welcome', '--skip-release-notes', '--disable-crash-reporter',
        '--disable-telemetry', '--verbose', "$PWD/examples/InlineErlang"
    )
    $project = (Resolve-Path 'examples/InlineErlang/InlineErlang.csproj').Path
    $vsArgs = @($project, '/Build', 'Debug', '/RootSuffix', 'ErlangInline2701',
        '/Out', (Join-Path $work 'build.log'), '/Log', (Join-Path $work 'ActivityLog.xml'))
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
            if (!$process.WaitForExit(180000)) { throw "Timeout for PID $($process.Id)" }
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
