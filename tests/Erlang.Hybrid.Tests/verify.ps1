$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
Push-Location "$PSScriptRoot/../.."
try {
    foreach ($project in 'examples/InlineErlang', 'examples/InlineProcesses', 'tests/Erlang.Hybrid.Tests', 'tests/Erlang.Hybrid.Roslyn.Tests', 'examples/HybridBasics') {
        dotnet build $project -m:1 -v:q
        if ($LASTEXITCODE) { throw "Build failed for $project" }
        dotnet run --project $project --no-build
        if ($LASTEXITCODE) { throw "Run failed for $project" }
    }
    dotnet run --project examples/InlineProcesses --no-build -- verify
    if ($LASTEXITCODE) { throw 'Runtime debugger verification failed' }
    dotnet msbuild examples/HybridBasics/HybridBasics.csproj -t:VerifyFailures -m:1 -v:q
    if ($LASTEXITCODE) { throw 'Hybrid prerequisite checks failed' }
    dotnet msbuild examples/InlineProcesses/InlineProcesses.csproj -t:VerifyFailures -m:1 -v:minimal
    if ($LASTEXITCODE) { throw 'Inline process checks failed' }
    node "$PSScriptRoot/editor.js"
    if ($LASTEXITCODE) { throw 'Editor verification failed' }

    $tool = 'src/Integration/Erlang.Hybrid/bin/Debug/net10.0/Erlang.Hybrid.dll'
    $work = New-Item -ItemType Directory -Path "$PSScriptRoot/obj/probe-$([guid]::NewGuid())"
    foreach ($probe in @(
        @{ Code='var x = erl { @missing };'; Error='(1,15): error ERLI002' },
        @{ Code='var x = erl { @x + _x };'; Error='error ERLI005' },
        @{ Code='var x = erl { 1 + 2 '; Error='(1,9): error ERLI001' },
        @{ Code='var x = erl { unknown:call() };'; Error='error ERLI003' }
    )) {
        $probe.Code | Set-Content "$work/input.cs"
        "E|$work/input.cs|$work/output.cs" | Set-Content "$work/manifest"
        if ($IsWindows) {
            $env:ERLANG_PROBE = $work.FullName
            cmd.exe /d /v:off /c 'dotnet src/Integration/Erlang.Hybrid/bin/Debug/net10.0/Erlang.Hybrid.dll "%ERLANG_PROBE%\manifest" 2> "%ERLANG_PROBE%\diagnostic.log"'
        }
        else {
            dotnet $tool "$work/manifest" 2> "$work/diagnostic.log"
        }
        if (!$LASTEXITCODE -or !(Select-String -Path "$work/diagnostic.log" -SimpleMatch $probe.Error -Quiet)) {
            throw "Expected $($probe.Error) for $($probe.Code)"
        }
    }
    Write-Host 'PASS malformed input and unresolved capture diagnostics'
}
finally {
    Pop-Location
}
