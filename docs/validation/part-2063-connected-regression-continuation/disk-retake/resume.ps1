param([Parameter(Mandatory=$true)][string]$validationRoot)
$ErrorActionPreference='Stop'
$Part='All'
$SkipPackage=$false
$toolsRoot=Join-Path $validationRoot 'tools'
Set-Location $validationRoot
[Environment]::CurrentDirectory=$validationRoot
    function Invoke-DotNet {
        param([string[]]$Arguments)
        & dotnet @Arguments
        if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $($Arguments -join ' ')" }
    }
if ($true) {
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library Security
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library Transport
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library Network
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library Management
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library Megaco
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library TestAnalysis
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library Platform
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/validate-otp-library-package.ps1' -Feed 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages' -Library Gui
        $consumerRoot = 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/package-consumer'
        New-Item -ItemType Directory -Path $consumerRoot -Force | Out-Null
        @'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><PackageReference Include="Erlang.Net.CSharp" Version="0.1.0" /><ErlangSource Include="arithmetic.erl;map_source.erl;platform_demo.erl" /></ItemGroup></Project>
'@ | Set-Content (Join-Path $consumerRoot 'Consumer.csproj')
        Copy-Item -LiteralPath (Get-ChildItem -LiteralPath examples/HelloHybrid -Filter '*.cs' -File).FullName -Destination $consumerRoot
        Copy-Item -LiteralPath examples/HelloHybrid/arithmetic.erl -Destination $consumerRoot
        Copy-Item -LiteralPath examples/HelloHybrid/map_source.erl -Destination $consumerRoot
        Copy-Item -LiteralPath examples/HelloHybrid/platform_demo.erl -Destination $consumerRoot
        $feedPath = [System.Security.SecurityElement]::Escape('D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages')
        $consumerHash = (Get-FileHash 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages/Erlang.Net.CSharp.0.1.0.nupkg' -Algorithm SHA256).Hash.Substring(0, 16)
        $toolHash = (Get-FileHash 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages/Erlang.Net.Tool.0.1.0.nupkg' -Algorithm SHA256).Hash.Substring(0, 16)
        $cachePath = "packages-$consumerHash-$toolHash"
        "<configuration><packageSources><clear/><add key=`"local`" value=`"$feedPath`"/></packageSources><config><add key=`"globalPackagesFolder`" value=`"$cachePath`"/></config></configuration>" | Set-Content (Join-Path $consumerRoot 'NuGet.Config')
        Invoke-DotNet @('restore', (Join-Path $consumerRoot 'Consumer.csproj'), '--configfile', (Join-Path $consumerRoot 'NuGet.Config'), '--force')
        Invoke-DotNet @('build', (Join-Path $consumerRoot 'Consumer.csproj'), '-m:1', '--no-restore', '--nologo')
        $packageOutput = & dotnet run --project (Join-Path $consumerRoot 'Consumer.csproj') --no-build
        if ($LASTEXITCODE -ne 0 -or (($packageOutput -join "`n").Trim() -ne 'Hello World')) { throw 'PackageReference consumer output mismatch' }
        if (Test-Path -LiteralPath 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool/erlang.exe') { Invoke-DotNet @('tool', 'uninstall', 'Erlang.Net.Tool', '--tool-path', 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool') }
        Invoke-DotNet @('tool', 'install', 'Erlang.Net.Tool', '--version', '0.1.0', '--tool-path', 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool', '--configfile', (Join-Path $consumerRoot 'NuGet.Config'))
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool/erlang.exe' compile examples/HelloHybrid/arithmetic.erl 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/tool-arithmetic.g.cs'
        if ($LASTEXITCODE -ne 0) { throw 'Packaged CLI failed' }
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool/erlang.exe' compile examples/HelloHybrid/map_source.erl 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/tool-map_source.g.cs'
        if ($LASTEXITCODE -ne 0) { throw 'Packaged CLI map compilation failed' }
    }
    if ($Part -in @('Runtime', 'RuntimeEvidence') -and -not $SkipPackage) {
        # Package the CLI beside the complete runtime report, so readiness
        # consumes that report without waiting for another runner.
        Invoke-DotNet @('pack', 'tools/Build/Erlang.Tool', '-c', 'Debug', '-o', 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages', '-m:1', '--nologo')
        $feedPath = [System.Security.SecurityElement]::Escape('D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages')
        $toolHash = (Get-FileHash 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/packages/Erlang.Net.Tool.0.1.0.nupkg' -Algorithm SHA256).Hash.Substring(0, 16)
        $toolConfig = Join-Path $validationRoot 'artifacts/runtime-tool.NuGet.Config'
        "<configuration><packageSources><clear/><add key=`"local`" value=`"$feedPath`"/></packageSources><config><add key=`"globalPackagesFolder`" value=`"runtime-tool-cache-$toolHash`"/></config></configuration>" | Set-Content $toolConfig
        if (Test-Path -LiteralPath 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool/erlang.exe') { Invoke-DotNet @('tool', 'uninstall', 'Erlang.Net.Tool', '--tool-path', 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool') }
        Invoke-DotNet @('tool', 'install', 'Erlang.Net.Tool', '--version', '0.1.0', '--tool-path', 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool', '--configfile', $toolConfig)
    }
    if ($Part -in @('All', 'Runtime', 'RuntimeEvidence') -and -not $SkipPackage) {
        & 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/local-tool/erlang.exe' readiness docs artifacts/tests.json 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/parity-inputs-20261118/source-pass-connected-gate-2057/recovered/disk-retake/tool-readiness'
        if ($LASTEXITCODE -ne 0) { throw 'Packaged CLI readiness failed' }
    }
