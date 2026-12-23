param(
    [string]$Oracle,
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$work = Join-Path $root "artifacts/sdk-validation/$([Guid]::NewGuid().ToString('N'))"
$feed = Join-Path $work 'feed'
$previousCache = $env:NUGET_PACKAGES
function Invoke-SdkDotnet {
    & dotnet @args
    if ($LASTEXITCODE) { throw "dotnet $args failed ($LASTEXITCODE)" }
}
function Assert-Execution([string]$folder, [string]$backend) {
    $files = Get-ChildItem $folder -File -Recurse
    $unexpected = $files | Where-Object Name -match '^(Erlang\.(Compiler|Tool|Net\.Sdk|BeamBuild)|Microsoft\.(CodeAnalysis|Build))|\.(erl|cs)$'
    if ($unexpected) { throw "Build assets in publish: $unexpected" }
    $result = & dotnet "$folder/Orders.dll" "--erlang-backend=$backend" customer
    if ($LASTEXITCODE -or "$result" -ne '42') { throw "Failed $folder / $backend : $result" }
    Write-Host "PASS $folder / $backend -> $result"
}
Push-Location $root
try {
    New-Item -Type Directory -Path $feed | Out-Null
    Write-Host "SDK workspace $work"
    if (!$NoBuild) {
        foreach ($project in 'Erlang.Net.Sdk','Erlang.Net.Templates','Erlang.Net') {
            Invoke-SdkDotnet build "src/Integration/$project" -c Release '-m:1'
        }
    }
    foreach ($project in @(
        'Runtime/Erlang.Terms', 'Runtime/Erlang.Serialization', 'Runtime/Erlang.Beam.Format', 'Runtime/Erlang.Runtime.Core',
        'Otp/Managed/Erlang.Otp.Stdlib', 'Otp/Managed/Erlang.Otp.Kernel',
        'Runtime/Erlang.Runtime.Beam', 'Runtime/Erlang.Runtime', 'Otp/Managed/Erlang.Otp.Behaviours',
        'Runtime/Erlang.Runtime.Clr', 'Integration/Erlang.Net.Sdk',
        'Compiler/Erlang.Compiler', 'Integration/Erlang.CSharp.MSBuild',
        'Integration/Erlang.Net', 'Integration/Erlang.Net.Templates'
    )) {
        Invoke-SdkDotnet pack "src/$project" --no-build -c Release -o $feed '-m:1' '-v:q'
    }
    Invoke-SdkDotnet pack tools/Build/Erlang.Tool --no-build -c Release -o $feed '-m:1' '-v:q'
    foreach ($sample in 'SdkPricing','SdkOrders') {
        New-Item -Type Directory "$work/$sample" | Out-Null
        Copy-Item "examples/$sample/src" "$work/$sample" -Recurse
        Copy-Item "examples/$sample/*.erlproj" "$work/$sample"
    }
    Set-Location $work
    $env:NUGET_PACKAGES = Join-Path $work 'cache'
    '<configuration><packageSources><clear/><add key="local" value="feed"/></packageSources></configuration>' |
        Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    $app = 'SdkOrders/Orders.erlproj'
    $lib = 'SdkPricing/Pricing.erlproj'
    foreach ($mode in 'Clr','Beam','Both') {
        Invoke-SdkDotnet publish $app -c Release '-m:1' "-p:ErlangBackend=$mode" -o $mode '-v:q'
        if ((Test-Path "$mode/Erlang.Runtime.Beam.dll") -ne ($mode -ne 'Clr')) {
            throw "Unexpected BEAM dependency in $mode"
        }
        if ((Test-Path "$mode/Erlang.Runtime.Clr.dll") -ne ($mode -ne 'Beam')) {
            throw "Unexpected CLR dependency in $mode"
        }
        if ($mode -ne 'Beam') { Assert-Execution $mode clr }
        if ($mode -ne 'Clr') { Assert-Execution $mode beam }
    }
    Invoke-SdkDotnet pack $lib -c Release -o $feed '-m:1' '-v:q'
    Invoke-SdkDotnet publish $app -c Release '-m:1' '-p:Installed=true' '-p:ErlangHost=Both' -o installed '-v:q'
    Assert-Execution installed clr
    Assert-Execution installed beam
    Invoke-SdkDotnet publish $app -c Release '-m:1' '-p:Installed=true' '-p:ErlangHost=Otp' -o original '-v:q'
    $images = @(Get-ChildItem original -Recurse -File | ForEach-Object Name | Sort-Object)
    if (($images -join ',') -ne 'orders.beam,pricing.beam') { throw "Unexpected OTP export: $images" }
    New-Item -Type Directory Inspect | Out-Null
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Erlang.Net.Beam.Format" Version="[0.1.0]" />
  </ItemGroup>
</Project>
'@ | Set-Content Inspect/Inspect.csproj
    @'
using Erlang;

var bytes = File.ReadAllBytes(args.Single());
var image = BeamFile.Read(bytes);
if (image.Module != "orders" || !image.Exports.Contains(new BeamFunctionSignature("main", 1))
    || !image.Imports.Contains(new BeamFunctionImport("pricing", "total", 2)))
    throw new InvalidDataException("Unexpected BEAM declarations.");
try
{
    BeamFile.Read(bytes.AsMemory(0, 4));
    throw new InvalidOperationException("Truncated BEAM accepted.");
}
catch (InvalidDataException)
{
    Console.WriteLine("PASS standalone BEAM format");
}
'@ | Set-Content Inspect/Program.cs
    Invoke-SdkDotnet publish Inspect/Inspect.csproj -c Release '-m:1' -o format '-v:q'
    if (Get-ChildItem format -Filter 'Erlang.Runtime*.dll') { throw 'Runtime leaked into format consumer' }
    Invoke-SdkDotnet format/Inspect.dll original/ebin/orders.beam
    if ($Oracle) {
        $value = & $Oracle +S 2 -noshell -pa original/ebin -eval 'io:format("~p~n",[orders:main(["abc"])]), halt().'
        if ($LASTEXITCODE -or "$value" -ne '42') { throw "ERTS returned $value" }
        Write-Host "PASS OTP export -> $value"
    }
    foreach ($mode in 'Clr','Beam') {
        $other = if ($mode -eq 'Clr') { 'Beam' } else { 'Clr' }
        $mixed = (Get-Content $app -Raw).Replace('</Project>', "<PropertyGroup><AssemblyName>Orders</AssemblyName></PropertyGroup><ItemGroup><ErlangSource Update='src/orders.erl' Backend='$other'/></ItemGroup></Project>")
        $mixed | Set-Content SdkOrders/Mixed.erlproj
        Invoke-SdkDotnet publish SdkOrders/Mixed.erlproj -c Release '-m:1' "-p:ErlangBackend=$mode" -o "mixed-$mode" '-v:q'
        Assert-Execution "mixed-$mode" $other.ToLowerInvariant()
    }
    $splitFeed = Join-Path $work 'split-feed'
    New-Item -Type Directory $splitFeed | Out-Null
    Copy-Item "$feed/Erlang*.nupkg","$feed/Erlang*.snupkg" $splitFeed
    '<configuration><packageSources><clear/><add key="split" value="split-feed"/></packageSources></configuration>' |
        Set-Content NuGet.Config
    $env:NUGET_PACKAGES = Join-Path $work 'split-cache'
    Invoke-SdkDotnet pack $lib -c Release '-m:1' '-p:ErlangPackageLayout=Split' -o $splitFeed '-v:q'
    Invoke-SdkDotnet run --project "$root/tools/Validation/Erlang.PackageSymbols" -c Release -- $feed $splitFeed
    Invoke-SdkDotnet publish $app -c Release '-m:1' '-p:Installed=true' '-p:ErlangHost=Both' -o split '-v:q'
    Assert-Execution split clr
    Assert-Execution split beam
    if (!(Test-Path split/otp/ebin/pricing.beam)) { throw 'Missing split library OTP image' }
    foreach ($variant in 'Clr','Beam') {
        $single = (Get-Content $app -Raw).Replace('Include="Example.Pricing"', "Include=`"Example.Pricing.$variant`"")
        $single.Replace('</Project>', '<PropertyGroup><AssemblyName>Orders</AssemblyName></PropertyGroup></Project>') |
            Set-Content SdkOrders/Single.erlproj
        foreach ($caller in 'Clr','Beam') {
            $folder = "single-$caller-$variant"
            Invoke-SdkDotnet publish SdkOrders/Single.erlproj -c Release '-m:1' '-p:Installed=true' "-p:ErlangBackend=$caller" -o $folder '-v:q'
            foreach ($engine in 'Clr','Beam') {
                if ((Test-Path "$folder/Erlang.Runtime.$engine.dll") -ne ($engine -in @($variant,$caller))) {
                    throw "Unexpected $engine dependency in $folder"
                }
            }
            Assert-Execution $folder $caller.ToLowerInvariant()
        }
    }
    $negative = & dotnet publish $app -c Release '-m:1' '-p:ErlangBackend=Clr' '-p:ErlangHost=Otp' -o invalid '-v:q' 2>&1
    if (!$LASTEXITCODE -or "$negative" -notmatch 'OTP export requires a BEAM image') { throw "Expected missing BEAM failure: $negative" }
    Write-Host 'PASS missing BEAM rejected'
}
finally {
    $env:NUGET_PACKAGES = $previousCache
    Pop-Location
}
