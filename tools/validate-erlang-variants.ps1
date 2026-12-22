param([Parameter(Mandatory)][string]$Feed,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("otp-variants-" + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$baseFeed = (Resolve-Path $Feed).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "Variant tests $Work"
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'producer'
    New-Item -ItemType Directory 'local','mathlib/src','orders/src','app/src' | Out-Null
    $escaped = [Security.SecurityElement]::Escape($baseFeed)
    "<configuration><packageSources><clear/><add key='sdk' value='$escaped'/><add key='user' value='local'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    '-module(price). -export([value/0]). value() -> 40.' | Set-Content mathlib/src/price.erl
    '-module(fee). -export([value/0]). value() -> 2.' | Set-Content mathlib/src/fee.erl
    '-module(orders). -export([value/0]). value() -> price:value() + fee:value().' | Set-Content orders/src/orders.erl
    '-module(app). -export([main/0]). main() -> {orders:value(),price:module_info(md5),fee:module_info(md5)}.' | Set-Content app/src/app.erl
    foreach ($name in 'mathlib','orders') {
        $items = if ($name -eq 'orders') { '<PackageReference Include="Sample.mathlib" Version="[1.2.3]"/>' } else { '' }
        @"
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup>
    <PackageId>Sample.$name</PackageId>
    <Version>1.2.3</Version>
    <ErlangBackend>Both</ErlangBackend>
    <ErlangPackageLayout>Split</ErlangPackageLayout>
  </PropertyGroup>
  <ItemGroup>$items</ItemGroup>
</Project>
"@ | Set-Content "$name/$name.erlproj"
        dotnet pack "$name/$name.erlproj" -c Release -o "$Work/local" -v:q
        if ($LASTEXITCODE) { throw "Pack $name" }
        $archive = [IO.Compression.ZipFile]::OpenRead("$Work/local/Sample.$name.1.2.3.nupkg")
        try {
            if (!$archive.GetEntry('erlang/net10.0/modules.v1.txt') -or ($archive.Entries.FullName -like '*.dll')) { throw "Invalid catalog $name" }
        }
        finally { $archive.Dispose() }
        Write-Host "PASS pack $name"
    }
    # NuGet forwards child-build properties to referenced projects. Ensure
    # that only orders is renamed and mathlib stays a catalog dependency.
    $project = Get-Content orders/orders.erlproj -Raw
    $project.Replace('<PackageReference Include="Sample.mathlib" Version="[1.2.3]"/>',
        '<ProjectReference Include="../mathlib/mathlib.erlproj"/>') | Set-Content orders/orders.erlproj
    dotnet pack orders/orders.erlproj -c Release -o "$Work/via-project" -v:q
    if ($LASTEXITCODE) { throw 'Pack through ProjectReference' }
    foreach ($suffix in '', '.Clr', '.Beam') {
        $id = "Sample.orders$suffix"
        $archive = [IO.Compression.ZipFile]::OpenRead("$Work/via-project/$id.1.2.3.nupkg")
        try {
            $reader = [IO.StreamReader]::new($archive.GetEntry("$id.nuspec").Open())
            try { [xml]$spec = $reader.ReadToEnd() }
            finally { $reader.Dispose() }
            $deps = @($spec.package.metadata.dependencies.group.dependency | Where-Object id -like 'Sample.*')
            if ($deps.Count -ne 1 -or $deps[0].id -ne 'Sample.mathlib' -or $deps[0].version -ne '1.2.3') {
                throw "Wrong ProjectReference dependency for $id"
            }
        }
        finally { $archive.Dispose() }
    }
    Write-Host 'PASS ProjectReference preserves catalog dependency in all three packages'
    $identities = @{}
    function Test-Delivery($label, $backend, $policy, $overrides, $orders, $mathlib, $sdk = 'Erlang.Net.Sdk/0.1.0') {
        $env:NUGET_PACKAGES = Join-Path $Work "cache-$label"
        @"
<Project Sdk="$sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <ErlangEntryPoint>app:main/0</ErlangEntryPoint>
    <ErlangBackend>$backend</ErlangBackend>
    <ErlangLibraryBackend>$policy</ErlangLibraryBackend>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Sample.orders" Version="[1.2.3]"/>
    $overrides
  </ItemGroup>
</Project>
"@ | Set-Content app/app.erlproj
        $dest = "$Work/out-$label"
        $options = @()
        if ($label -eq 'optimized') { $options += "-p:ErlangPublishBaseline=$Work/report-both/report.json" }
        dotnet publish app/app.erlproj -c Release -o $dest -v:q @options
        if ($LASTEXITCODE) { throw "Publish $label" }
        foreach ($family in 'orders','mathlib') {
            $expected = if ($family -eq 'orders') { $orders } else { $mathlib }
            foreach ($variant in 'Clr','Beam') {
                $id = "Sample.$family.$variant"
                $needed = $expected -in @($variant,'Both')
                if ((Test-Path "$env:NUGET_PACKAGES/$($id.ToLowerInvariant())/1.2.3") -ne $needed -or
                    (Test-Path "$dest/$id.dll") -ne $needed) { throw "$label wrong variant $id" }
            }
        }
        foreach ($engine in 'Clr','Beam') {
            $needed = $engine -in @($backend,$orders,$mathlib) -or 'Both' -in @($backend,$orders,$mathlib)
            if ((Test-Path "$dest/Erlang.Runtime.$engine.dll") -ne $needed) { throw "$label engine $engine" }
        }
        if (Get-ChildItem $dest -Recurse -File | Where-Object Name -match 'Erlang\.(Compiler|Otp\.Sdk|Net\.Sdk)\.dll|\.erl$|modules\.v1\.txt') { throw 'Build asset in publish' }
        $dir = 'app/obj/Release/net10.0/erlang-publish'
        $report = Get-Content "$dir/report.json" -Raw | ConvertFrom-Json
        if (!(Test-Path "$dir/report.md") -or (Test-Path "$dest/report.json") -or
            $report.Modules.Count -ne 4 -or $report.UninspectedCatalogs.Count -or
            ($report.Packages | Where-Object Id -eq Sample.mathlib).Parents -notcontains 'Sample.orders') {
            throw "$label incomplete report"
        }
        foreach ($engine in $report.Engines) {
            if ($engine.Published -ne (Test-Path "$dest/Erlang.Runtime.$($engine.Name).dll") -or
                ($engine.Published -and !$engine.Paths.Count)) { throw "$label engine paths" }
        }
        if ($label -in 'mixed','reverse') {
            $price = $report.Modules | Where-Object Name -eq price
            $fee = $report.Modules | Where-Object Name -eq fee
            $other = if ($backend -eq 'Clr') { 'Beam' } else { 'Clr' }
            if ($price.Selected -ne $other -or $fee.Selected -ne $backend -or
                $price.Reason -ne 'ErlangModuleOverride' -or $fee.Reason -ne 'ErlangLibraryBackend' -or
                !(($report.Engines | Where-Object Name -eq $other).Paths -like "Sample.mathlib.$other -> *")) {
                throw "$label wrong module selection or retention path"
            }
        }
        $bytes = (Get-ChildItem $dest -Recurse -File | Measure-Object Length -Sum).Sum
        if ($report.Optimization.PublishedBytes -ne $bytes) { throw "$label wrong publication size" }
        if ($label -in 'mixed','reverse') {
            $choice = $report.Optimization.Options | Where-Object Goal -eq "Remove $other"
            if ($choice.ChangedModules -notcontains 'price' -or $choice.EstimatedRemovedBytes -le 0 -or
                $choice.Packages -contains 'Erlang.Net.Runtime.Core') { throw "$label invalid estimate" }
        }
        Copy-Item $dir "$Work/report-$label" -Recurse
        $result = dotnet "$dest/app.dll"
        if ($LASTEXITCODE -or $result -notmatch '^\{42,(<<[^>]+>>),(<<[^>]+>>)\}$') { throw "$label failed $result" }
        $identities[$label] = @($Matches[1],$Matches[2])
        Write-Host "PASS $label orders=$orders mathlib=$mathlib result=$result"
    }
    Test-Delivery clr Clr '' '' Clr Clr
    Test-Delivery beam Beam '' '' Beam Beam
    Test-Delivery mixed Clr '' '<ErlangModuleOverride Include="price" Backend="Beam" />' Clr Both
    Test-Delivery reverse Beam '' '<ErlangModuleOverride Include="price" Backend="Clr" />' Beam Both
    Test-Delivery pinned Beam '' '<ErlangModuleOverride Include="price" Backend="Clr" /><ErlangModuleOverride Include="fee" Backend="Clr" />' Beam Clr
    Test-Delivery policy Clr Beam '' Beam Beam 'Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0'
    Test-Delivery both Both '' '' Both Both
    Test-Delivery optimized Clr Both '<ErlangModuleOverride Include="price" Backend="Clr"/><ErlangModuleOverride Include="fee" Backend="Clr"/><ErlangModuleOverride Include="orders" Backend="Clr"/>' Clr Clr
    $before = (Get-Content report-both/report.json -Raw | ConvertFrom-Json).Optimization
    $after = (Get-Content report-optimized/report.json -Raw | ConvertFrom-Json).Optimization
    $choice = $before.Options | Where-Object Goal -eq 'Remove Beam'
    $removed = $after.Comparison.RemovedFiles
    $delta = ($removed | ForEach-Object { (Get-Item "out-both/$_").Length } | Measure-Object -Sum).Sum
    if (!$choice.Files.Count -or (Compare-Object $choice.Files $removed) -or
        $choice.EstimatedRemovedBytes -ne $delta -or $after.Comparison.SavedBytes -ne ($before.PublishedBytes - $after.PublishedBytes) -or
        $after.Comparison.SavedBytes -le 0 -or ($before.Options | Where-Object Goal -eq 'Keep startup selections').Packages -notcontains 'Sample.orders.Beam') {
        throw 'Savings comparison failed'
    }
    Write-Host "PASS removed package bytes $delta measured net savings $($after.Comparison.SavedBytes)"
    if ($identities.clr[0] -eq $identities.beam[0] -or $identities.clr[1] -eq $identities.beam[1] -or
        $identities.mixed[0] -ne $identities.beam[0] -or $identities.mixed[1] -ne $identities.clr[1] -or
        $identities.reverse[0] -ne $identities.clr[0] -or $identities.reverse[1] -ne $identities.beam[1] -or
        $identities.pinned[0] -ne $identities.clr[0] -or $identities.pinned[1] -ne $identities.clr[1]) {
        throw 'Unexpected loaded module identity'
    }
    Write-Host 'PASS mixed module identities match independent executions'
    $diagnostic = dotnet restore app/app.erlproj -p:ErlangLibraryBackend=Invalid -v:q 2>&1 | Out-String
    if (!$LASTEXITCODE -or $diagnostic -notmatch 'ERLVAR001.*Invalid') { throw "Invalid policy accepted or wrong diagnostic $diagnostic" }
    Write-Host 'PASS invalid policy ERLVAR001'
    $env:NUGET_PACKAGES = Join-Path $Work 'cache-csharp'
    New-Item -ItemType Directory 'csharp' | Out-Null
    @"
<Project Sdk="Microsoft.NET.Sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ErlangLibraryBackend>Beam</ErlangLibraryBackend>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="Sample.orders" Version="[1.2.3]"/></ItemGroup>
</Project>
"@ | Set-Content csharp/host.csproj
    'System.Console.WriteLine("Ready");' | Set-Content csharp/Program.cs
    dotnet publish csharp/host.csproj -c Release -o "$Work/out-csharp" -v:q
    if ($LASTEXITCODE -or !(Test-Path out-csharp/Sample.mathlib.Beam.dll) -or !(Test-Path out-csharp/Sample.orders.Beam.dll) -or
        (Test-Path out-csharp/Erlang.Runtime.Clr.dll) -or (Get-ChildItem $env:NUGET_PACKAGES -Directory -Filter 'sample.*.clr')) {
        throw 'Unexpected C# delivery'
    }
    Write-Host 'PASS C# Beam-only package delivery'
}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
