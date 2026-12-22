param([Parameter(Mandatory)][string]$Feed,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("otp-graph-" + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$baseFeed = (Resolve-Path $Feed).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "Graph tests $Work"
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'producer'
    New-Item -ItemType Directory 'local' | Out-Null
    $escaped = [Security.SecurityElement]::Escape($baseFeed)
    "<configuration><packageSources><clear/><add key='sdk' value='$escaped'/><add key='user' value='local'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    function New-GraphProject($name, $items, $body, $kind = 'Library', $backend = 'Both', $module = $name) {
        New-Item -ItemType Directory "$name/src" | Out-Null
        @"
<Project Sdk="Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>$kind</OutputType>
    <PackageId>Demo.$name</PackageId>
    <ErlangEntryPoint>probe:main/0</ErlangEntryPoint>
    <ErlangFamily>Demo.$module</ErlangFamily>
    <ErlangBackend>$backend</ErlangBackend>
  </PropertyGroup>
  <ItemGroup>$items</ItemGroup>
</Project>
"@ | Set-Content "$name/$name.erlproj"
        "-module($module). -export([main/0]). main() -> $body." | Set-Content "$name/src/$module.erl"
        if ($kind -eq 'Library') {
            dotnet pack "$name/$name.erlproj" -c Release -o "$Work/local" -v:q
            if ($LASTEXITCODE) { throw "pack $name" }
            Write-Host "PASS pack $name"
        }
    }
    New-GraphProject leaf '<ErlangOtp Include="queue" Backend="Beam"/>' 'queue:len(queue:from_list([1,2,3]))'
    New-GraphProject middle '<PackageReference Include="Demo.leaf" Version="1.0.0"/>' 'leaf:main()'
    New-GraphProject other '<ErlangOtp Include="queue" Backend="Clr"/><PackageReference Include="Demo.leaf" Version="1.0.0"/>' 'leaf:main()'
    New-GraphProject choiceclr '' '41' Library Clr choice
    New-GraphProject choicebeam '' '42' Library Beam choice
    $env:NUGET_PACKAGES = Join-Path $Work 'consumer'
    $ref = '<PackageReference Include="Demo.middle" Version="1.0.0"/>'
    $diamond = $ref + '<PackageReference Include="Demo.other" Version="1.0.0"/>'
    New-GraphProject probe $ref 'middle:main()' Exe Clr
    function Test-GraphPublish($label, $expected, $mode = 'clr') {
        dotnet publish probe/probe.erlproj -c Release -o "$Work/$label" -v:q
        if ($LASTEXITCODE) { throw "publish $label" }
        $actual = (dotnet "$Work/$label/probe.dll" "--erlang-backend=$mode" 2>&1 | Out-String).Trim()
        if ($LASTEXITCODE -or $actual -ne $expected) { throw "$label got $actual" }
        Write-Host "PASS $label $actual"
    }
    function Read-GraphPlan {
        Get-Content 'probe/obj/Release/net10.0/otp/plan.json' -Raw | ConvertFrom-Json
    }
    Test-GraphPublish inherited 3
    $plan = Read-GraphPlan
    if ($plan.queue.RequestedBy -ne 'Demo.leaf/1.0.0' -or $plan.lists.Backend -ne 'Beam') { throw 'Missing inherited dependency' }
    New-Item -ItemType Directory 'csharp' | Out-Null
    @"
<Project Sdk="Microsoft.NET.Sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    $ref
    <ErlangOtp Include="lists" Backend="Clr" />
  </ItemGroup>
</Project>
"@ | Set-Content csharp/host.csproj
    @"
await using var runtime = await Erlang.Otp.OtpApplication.StartAsync();
foreach (var module in runtime.LibrarySelection.Modules)
    System.Console.WriteLine(module.Module + "/" + module.Backend);
"@ | Set-Content csharp/Program.cs
    dotnet restore csharp/host.csproj -v:q
    if ($LASTEXITCODE) { throw 'C# restore' }
    dotnet publish csharp/host.csproj -c Release --no-restore -o "$Work/csharp-out" -v:q
    if ($LASTEXITCODE) { throw 'C# publish' }
    $selected = (dotnet csharp-out/host.dll) -join ','
    if ($LASTEXITCODE -or $selected -ne 'lists/Clr,queue/Beam') { throw "C# startup $selected" }
    Write-Host "PASS C# inherited and overridden $selected"
    New-Item -ItemType Directory 'contracts','managedhost' | Out-Null
    @"
<Project Sdk="Microsoft.NET.Sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><PackageId>Demo.Contracts</PackageId></PropertyGroup>
  <ItemGroup><ErlangOtp Include="queue" Backend="Beam"/></ItemGroup>
</Project>
"@ | Set-Content contracts/contracts.csproj
    'public class Marker { }' | Set-Content contracts/Marker.cs
    dotnet pack contracts/contracts.csproj -c Release -o "$Work/local" -v:q
    if ($LASTEXITCODE) { throw 'C# library' }
    Copy-Item csharp/Program.cs managedhost/Program.cs
    foreach ($variant in 'Beam','Managed') {
        $localPin = if ($variant -eq 'Managed') { '<ErlangOtp Include="queue" Backend="Managed"/>' } else { '' }
        @"
<Project Sdk="Microsoft.NET.Sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageReference Include="Demo.Contracts" Version="1.0.0"/>$localPin</ItemGroup>
</Project>
"@ | Set-Content managedhost/host.csproj
        $publish = "$Work/contracts-$variant"
        dotnet publish managedhost/host.csproj -c Release -o $publish -v:q
        if ($LASTEXITCODE) { throw "C# host $variant" }
        $actual = (dotnet "$publish/host.dll") -join ','
        $expected = if ($variant -eq 'Managed') { 'queue/Managed' } else { 'lists/Beam,queue/Beam' }
        if ($LASTEXITCODE -or $actual -ne $expected -or (Test-Path "$publish/Erlang.Runtime.Clr.dll") -or
            (Test-Path "$publish/Erlang.Runtime.Beam.dll") -ne ($variant -eq 'Beam')) { throw "Unexpected engine $actual" }
        Write-Host "PASS C# package $variant engine inventory $actual"
    }
    $project = Get-Content 'probe/probe.erlproj' -Raw
    $project.Replace($ref, $diamond) | Set-Content 'probe/probe.erlproj'
    $log = dotnet restore probe/probe.erlproj -v:q 2>&1 | Out-String
    if (!$LASTEXITCODE -or !$log.Contains('Demo.leaf/1.0.0=Beam') -or !$log.Contains('Demo.other/1.0.0=Clr')) { throw "Missing conflict $log" }
    Write-Host 'PASS conflicting packages rejected'
    $pin = '<ErlangOtp Include="queue" Backend="Managed"/>'
    $project.Replace($ref, $diamond + $pin) | Set-Content 'probe/probe.erlproj'
    Test-GraphPublish overridden 3
    $plan = Read-GraphPlan
    if ($plan.queue.Backend -ne 'Managed' -or $plan.lists -or (Test-Path overridden/Erlang.Otp.Stdlib.Beam.dll) -or (Test-Path overridden/Erlang.Otp.Generated.queue.dll)) { throw 'Stale variant' }
    $inherited = Get-Content 'probe/obj/Release/net10.0/otp/inherited.json' -Raw | ConvertFrom-Json
    if ($inherited.Count -ne 2) { throw 'Unexpected diamond input count' }
    if (Get-ChildItem "$Work/overridden" -Recurse -File | Where-Object Name -match 'Erlang\.(Compiler|Otp\.Sdk|Net\.Sdk)\.dll|otp\.v1\.json|\.erl$') { throw 'Leaked build assets' }
    Write-Host 'PASS shared dependency counted once and publish assets verified'
    $choices = '<PackageReference Include="Demo.choiceclr" Version="1.0.0"/><PackageReference Include="Demo.choicebeam" Version="1.0.0"/>'
    foreach ($variant in 'Beam','Clr') {
        $choice = "<ErlangModuleOverride Include='choice' Backend='$variant'/>"
        $project.Replace($ref, $choices + $choice) | Set-Content 'probe/probe.erlproj'
        '-module(probe). -export([main/0]). main() -> choice:main().' | Set-Content 'probe/src/probe.erl'
        if ($variant -eq 'Beam') { Test-GraphPublish choiceBeam 42 clr }
        else { Test-GraphPublish choiceClr 41 beam }
        if ((Read-GraphPlan).queue) { throw 'Removed dependency survived' }
    }
    $project.Replace($ref, '<ErlangModuleOverride Include="probe" Backend="Beam"/>') | Set-Content 'probe/probe.erlproj'
    dotnet publish probe/probe.erlproj -c Release -o "$Work/invalid" -v:q
    if ($LASTEXITCODE) { throw 'publish invalid' }
    $log = dotnet invalid/probe.dll 2>&1 | Out-String
    if (!$LASTEXITCODE -or !$log.Contains('Unavailable Erlang module override: probe / Beam')) { throw "Unexpected fallback $log" }
    Write-Host 'PASS missing user variant rejected'
}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
