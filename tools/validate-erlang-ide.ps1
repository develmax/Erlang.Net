param(
    [Parameter(Mandatory)][string]$Feed,
    [string]$PackageProject,
    [string]$PolymorphicProject,
    [string]$CodeExe = (Join-Path $env:LOCALAPPDATA 'Programs/Microsoft VS Code/Code.exe'),
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("erlang ide " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
$previousCache = $env:NUGET_PACKAGES
$previousReport = $env:ERLANG_IDE_REPORT
$previousPoly = $env:ERLANG_POLY_PROJECT
$previousPackage = $env:ERLANG_PLT_PROJECT
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    $env:ERLANG_POLY_PROJECT = if ($PolymorphicProject) { (Resolve-Path $PolymorphicProject).Path } else { $null }
    $env:ERLANG_PLT_PROJECT = if ($PackageProject) { (Resolve-Path $PackageProject).Path } else { $null }
    $env:ERLANG_IDE_REPORT = Join-Path $Work 'session.txt'
    $app = Join-Path $Work 'sample'
    $sample = "$PSScriptRoot/../examples/SdkDebug"
    New-Item -ItemType Directory "$app/src" | Out-Null
    Copy-Item "$sample/src/demo.erl","$sample/src/price.erl" "$app/src"
    Copy-Item "$sample/DebugDemo.erlproj" $app
    "<configuration><packageSources><clear/><add key='sdk' value='$Feed'/></packageSources></configuration>" | Set-Content "$app/NuGet.Config"
    '<Project />' | Set-Content "$app/Directory.Build.props"
    '<Project />' | Set-Content "$app/Directory.Build.targets"
    dotnet msbuild "$PSScriptRoot/../src/Integration/Erlang.Net.VSCode/Pack.proj" "-p:Destination=$Work/package" -v:q
    if ($LASTEXITCODE) { throw 'VSIX build failed' }
    $cli = Join-Path (Split-Path $CodeExe) 'bin/code.cmd'
    & $cli --user-data-dir "$Work/install" --extensions-dir "$Work/extensions" --install-extension "$Work/package/erlang-net-0.1.0.vsix"
    if ($LASTEXITCODE) { throw 'VSIX installation failed' }
    $extension = (Get-Item "$Work/extensions/erlang-net.erlang-net-0.1.0").FullName
    # Only open this script's new synthetic fixture in a disposable extension-test profile.
    $options = @("--user-data-dir=$Work/test", "--extensions-dir=$Work/empty",
        "--extensionDevelopmentPath=$extension", "--extensionTestsPath=$PSScriptRoot/validate-erlang-vscode.js",
        '--disable-workspace-trust', '--disable-updates', '--skip-welcome', '--skip-release-notes', $app)
    $process = Start-Process -FilePath $CodeExe -ArgumentList ($options | ForEach-Object { '"' + $_ + '"' }) -PassThru -WindowStyle Hidden -RedirectStandardOutput "$Work/stdout.log" -RedirectStandardError "$Work/stderr.log"
    if (!$process.WaitForExit(240000)) {
        $process.Kill($true)
        throw "VS Code tests timed out in $Work"
    }
    $lines = @(Get-Content $env:ERLANG_IDE_REPORT | Where-Object { $_.StartsWith('PASS ') })
    $lines
    if ($process.ExitCode -ne 0 -or $lines.Count -ne (15 + [int][bool]$PackageProject + [int][bool]$PolymorphicProject)) { throw "VS Code checks failed in $Work" }
} finally {
    $env:NUGET_PACKAGES = $previousCache
    $env:ERLANG_IDE_REPORT = $previousReport
    $env:ERLANG_POLY_PROJECT = $previousPoly
    $env:ERLANG_PLT_PROJECT = $previousPackage
}
