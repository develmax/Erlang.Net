$ErrorActionPreference='Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='0'
$p='D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118'
$validationRoot='C:/Users/Maksim/.codex/worktrees/beam-release-parity/Erlang.Net'
$toolsRoot=Join-Path $validationRoot 'tools'
$env:DOTNET_ROOT="$p/sdk"
$env:DOTNET_ROOT_X64="$p/sdk"
$env:Path="$p/sdk;C:/Users/Maksim/AppData/Local/Programs/Python/Python312;$($env:Path)"
$env:TEMP="$PSScriptRoot/tmp"
$env:TMP=$env:TEMP
Remove-Item Env:ERL_FLAGS -ErrorAction SilentlyContinue
$Part='All'
$SkipPackage=$false
$gate=Split-Path $PSScriptRoot
$recoveredReport="$gate/full-managed-recovered.json"
$start=Get-Content "$gate/started.json" -Raw | ConvertFrom-Json
$raw=Get-Content "$gate/receipt.json" -Raw | ConvertFrom-Json
$proof=Get-Content "$gate/managed-recovery-proof.json" -Raw | ConvertFrom-Json
if ($start.Revision -cne $raw.Revision -or $raw.Exit -ne 1 -or $proof.FinalSource -cne $start.Revision -or
    (git -C $validationRoot rev-parse HEAD) -cne $start.Revision) {throw 'The original gate did not stop on the frozen recovered package'}
if ((Get-Content "$gate/stderr.log" -Raw) -notmatch 'dotnet failed: exec --fx-version 10\.0\.11 tests/Erlang\.Tests/bin/Debug/net10\.0/Erlang\.Tests\.dll') {
    throw 'The original gate did not stop at the exact managed-test boundary'
}
if (-not [Console]::IsInputRedirected) {throw 'Suffix process lacks redirected standard input'}
function Invoke-DotNet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $($Arguments -join ' ')" }
}
$began=Get-Date
$exitCode=0
Push-Location $validationRoot
try {
    $firstSuffix=Get-Content "$gate/suffix/receipt.json" -Raw | ConvertFrom-Json
    $catalog=Get-Content "$PSScriptRoot/native-recovery-inputs.json" -Raw | ConvertFrom-Json
    if ($firstSuffix.Exit -ne 1 -or (Get-FileHash "$gate/suffix/receipt.json").Hash -cne $catalog.OriginalSuffixReceiptSha256 -or
        (Get-Content "$gate/suffix/stderr.log" -Raw) -notmatch 'Fresh repository artifact output required' -or
        [IO.Path]::GetFullPath('.') -cne $validationRoot.Replace('/','\') -or
        (Get-FileHash $catalog.Manifest).Hash -cne $catalog.ManifestSha256) {
        throw 'The exact native continuation prerequisites did not match'
    }
    & (Join-Path $toolsRoot 'validate-async-microstates.ps1') -Admission "$validationRoot/artifacts/library376-official-compiler/official-admission.json" -PackageManifest $catalog.Manifest -Configuration Release -Output "$validationRoot/artifacts/async-microstates"
    if ($Part -in @('Catalog', 'Packages') -and -not $SkipPackage) {
        # NuGet evaluates the preprocessor file glob before the pack build.
        Invoke-DotNet @('build', 'src/Integration/Erlang.CSharp.MSBuild', '-c', 'Debug', '-m:1', '--nologo')
    }
    if ($Part -eq 'Catalog' -and -not $SkipPackage) {
        Invoke-DotNet @('pack', 'src/Integration/Erlang.CSharp.MSBuild', '-c', 'Debug', '-o', 'artifacts/packages', '-m:1', '--nologo')
        & (Join-Path $toolsRoot 'validate-otp-catalog-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages')
    }
    if ($Part -in @('All', 'Runtime', 'RuntimeEvidence')) {
        Invoke-DotNet @('run', '--project', 'tools/Build/Erlang.Tool', '--no-build', '--', 'readiness', 'docs', $recoveredReport, 'artifacts/readiness')
    }
    if ($Part -in @('All', 'Tooling')) {
        $missingOracle = Join-Path $validationRoot 'artifacts/nonexistent-oracle/erl'
        if (Test-Path -LiteralPath $missingOracle) { throw 'Negative oracle fixture must not exist' }
        $oracleFailureOutput = & dotnet run --project tools/Validation/Erlang.Differential --no-build -- $missingOracle artifacts/oracle-unavailable.json 2>&1
        if ($LASTEXITCODE -ne 2) { throw 'Unavailable oracle did not return infrastructure exit code 2' }
        $oracleFailureOutput | Set-Content artifacts/oracle-unavailable.log
        $oracleFailure = Get-Content artifacts/oracle-unavailable.json -Raw | ConvertFrom-Json
        if ($oracleFailure.Complete -or $oracleFailure.VersionVerified -or $oracleFailure.Executed -ne 0 -or -not $oracleFailure.InfrastructureError) { throw 'Unavailable oracle evidence is incomplete or incorrectly marked successful' }
        $validationOutput = & dotnet run --project examples/HelloHybrid --no-build
        if ($LASTEXITCODE -ne 0 -or (($validationOutput -join "`n").Trim() -ne 'Hello World')) { throw 'Hybrid example output mismatch' }
        $generatedFiles = @(Get-ChildItem examples/HelloHybrid/obj/Debug/net10.0/erlang -Recurse -Filter '*.g.cs')
        if ($generatedFiles.Count -lt 2) { throw 'Generated sources missing' }
        $stamps = @{}
        foreach ($file in $generatedFiles) { $stamps[$file.FullName] = $file.LastWriteTimeUtc.Ticks }
        Invoke-DotNet @('build', 'examples/HelloHybrid', '-m:1', '--nologo')
        foreach ($file in $generatedFiles) { if ((Get-Item -LiteralPath $file.FullName).LastWriteTimeUtc.Ticks -ne $stamps[$file.FullName]) { throw "Incremental build rewrote $($file.Name)" } }
        $negativeOutput = & dotnet build examples/HelloHybrid -m:1 --nologo -p:ErlangPreprocessEnabled=false 2>&1
        $negativeExit = $LASTEXITCODE
        $negativeOutput | Set-Content artifacts/preprocessing-disabled.log
        if ($negativeExit -eq 0) { throw 'Build unexpectedly succeeded without preprocessing' }
        Invoke-DotNet @('clean', 'examples/HelloHybrid', '-m:1', '--nologo', '-v:quiet')
        Invoke-DotNet @('build', 'examples/HelloHybrid', '-m:1', '--nologo')
        $rebuiltOutput = & dotnet run --project examples/HelloHybrid --no-build
        if ($LASTEXITCODE -ne 0 -or (($rebuiltOutput -join "`n").Trim() -ne 'Hello World')) { throw 'Clean/rebuild output mismatch' }
    }
    if ($Part -in @('All', 'Packages') -and -not $SkipPackage) {
        Invoke-DotNet @('pack', 'src/Integration/Erlang.CSharp.MSBuild', '-c', 'Debug', '-o', 'artifacts/packages', '-m:1', '--nologo')
        if ($Part -eq 'All') {
            & (Join-Path $toolsRoot 'validate-otp-catalog-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages')
        }
        Invoke-DotNet @('pack', 'tools/Build/Erlang.Tool', '-c', 'Debug', '-o', 'artifacts/packages', '-m:1', '--nologo')
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages')
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Kernel
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Boot
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Syntax
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Compiler
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Tools
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Documentation
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Mnesia
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Asn1
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Security
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Transport
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Network
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Management
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Megaco
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library TestAnalysis
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Platform
        & (Join-Path $toolsRoot 'validate-otp-library-package.ps1') -Feed (Join-Path $validationRoot 'artifacts/packages') -Library Gui
        $consumerRoot = Join-Path $validationRoot 'artifacts/package-consumer'
        New-Item -ItemType Directory -Path $consumerRoot -Force | Out-Null
        @'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><PackageReference Include="Erlang.Net.CSharp" Version="0.1.0" /><ErlangSource Include="arithmetic.erl;map_source.erl;platform_demo.erl" /></ItemGroup></Project>
'@ | Set-Content (Join-Path $consumerRoot 'Consumer.csproj')
        Copy-Item -LiteralPath (Get-ChildItem -LiteralPath examples/HelloHybrid -Filter '*.cs' -File).FullName -Destination $consumerRoot
        Copy-Item -LiteralPath examples/HelloHybrid/arithmetic.erl -Destination $consumerRoot
        Copy-Item -LiteralPath examples/HelloHybrid/map_source.erl -Destination $consumerRoot
        Copy-Item -LiteralPath examples/HelloHybrid/platform_demo.erl -Destination $consumerRoot
        $feedPath = [System.Security.SecurityElement]::Escape((Join-Path $validationRoot 'artifacts/packages'))
        $consumerHash = (Get-FileHash artifacts/packages/Erlang.Net.CSharp.0.1.0.nupkg -Algorithm SHA256).Hash.Substring(0, 16)
        $toolHash = (Get-FileHash artifacts/packages/Erlang.Net.Tool.0.1.0.nupkg -Algorithm SHA256).Hash.Substring(0, 16)
        $cachePath = "packages-$consumerHash-$toolHash"
        "<configuration><packageSources><clear/><add key=`"local`" value=`"$feedPath`"/></packageSources><config><add key=`"globalPackagesFolder`" value=`"$cachePath`"/></config></configuration>" | Set-Content (Join-Path $consumerRoot 'NuGet.Config')
        Invoke-DotNet @('restore', (Join-Path $consumerRoot 'Consumer.csproj'), '--configfile', (Join-Path $consumerRoot 'NuGet.Config'), '--force')
        Invoke-DotNet @('build', (Join-Path $consumerRoot 'Consumer.csproj'), '-m:1', '--no-restore', '--nologo')
        $packageOutput = & dotnet run --project (Join-Path $consumerRoot 'Consumer.csproj') --no-build
        if ($LASTEXITCODE -ne 0 -or (($packageOutput -join "`n").Trim() -ne 'Hello World')) { throw 'PackageReference consumer output mismatch' }
        if (Test-Path -LiteralPath artifacts/local-tool/erlang.exe) { Invoke-DotNet @('tool', 'uninstall', 'Erlang.Net.Tool', '--tool-path', 'artifacts/local-tool') }
        Invoke-DotNet @('tool', 'install', 'Erlang.Net.Tool', '--version', '0.1.0', '--tool-path', 'artifacts/local-tool', '--configfile', (Join-Path $consumerRoot 'NuGet.Config'))
        & artifacts/local-tool/erlang.exe compile examples/HelloHybrid/arithmetic.erl artifacts/tool-arithmetic.g.cs
        if ($LASTEXITCODE -ne 0) { throw 'Packaged CLI failed' }
        & artifacts/local-tool/erlang.exe compile examples/HelloHybrid/map_source.erl artifacts/tool-map_source.g.cs
        if ($LASTEXITCODE -ne 0) { throw 'Packaged CLI map compilation failed' }
    }
    if ($Part -in @('Runtime', 'RuntimeEvidence') -and -not $SkipPackage) {
        # Package the CLI beside the complete runtime report, so readiness
        # consumes that report without waiting for another runner.
        Invoke-DotNet @('pack', 'tools/Build/Erlang.Tool', '-c', 'Debug', '-o', 'artifacts/packages', '-m:1', '--nologo')
        $feedPath = [System.Security.SecurityElement]::Escape((Join-Path $validationRoot 'artifacts/packages'))
        $toolHash = (Get-FileHash artifacts/packages/Erlang.Net.Tool.0.1.0.nupkg -Algorithm SHA256).Hash.Substring(0, 16)
        $toolConfig = Join-Path $validationRoot 'artifacts/runtime-tool.NuGet.Config'
        "<configuration><packageSources><clear/><add key=`"local`" value=`"$feedPath`"/></packageSources><config><add key=`"globalPackagesFolder`" value=`"runtime-tool-cache-$toolHash`"/></config></configuration>" | Set-Content $toolConfig
        if (Test-Path -LiteralPath artifacts/local-tool/erlang.exe) { Invoke-DotNet @('tool', 'uninstall', 'Erlang.Net.Tool', '--tool-path', 'artifacts/local-tool') }
        Invoke-DotNet @('tool', 'install', 'Erlang.Net.Tool', '--version', '0.1.0', '--tool-path', 'artifacts/local-tool', '--configfile', $toolConfig)
    }
    if ($Part -in @('All', 'Runtime', 'RuntimeEvidence') -and -not $SkipPackage) {
        & artifacts/local-tool/erlang.exe readiness docs $recoveredReport artifacts/tool-readiness
        if ($LASTEXITCODE -ne 0) { throw 'Packaged CLI readiness failed' }
    }

} catch {
    $exitCode=1
    [Console]::Error.WriteLine($_.ToString())
} finally {
    Pop-Location
    @{Started=$began.ToString('o');Elapsed=((Get-Date)-$began).TotalSeconds;Exit=$exitCode;Revision=$start.Revision;OriginalExit=$raw.Exit;ManagedCoverage=$proof.Coverage;OriginalFailures=$proof.OriginalFailed;RecoveredReportSha256=(Get-FileHash $recoveredReport).Hash} |
        ConvertTo-Json | Set-Content "$PSScriptRoot/receipt.json"
}
exit $exitCode


