param([Parameter(Mandatory)][string]$Feed,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("otp-switch-" + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$baseFeed = (Resolve-Path $Feed).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "Switch tests $Work"
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'producer'
    New-Item -ItemType Directory 'local' | Out-Null
    $escaped = [Security.SecurityElement]::Escape($baseFeed)
    "<configuration><packageSources><clear/><add key='sdk' value='$escaped'/><add key='user' value='local'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    foreach ($name in 'leaf','middle','app') {
        New-Item -ItemType Directory "$name/src" | Out-Null
    }
    @"
<Project Sdk="Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup><PackageId>Switch.Leaf</PackageId><ErlangBackend>Both</ErlangBackend></PropertyGroup>
  <ItemGroup><ErlangOtp Include="queue" Backend="Beam" /></ItemGroup>
</Project>
"@ | Set-Content leaf/leaf.erlproj
    '-module(leaf). -export([main/0]). main() -> queue:len(queue:from_list([1,2,3])).' | Set-Content leaf/src/leaf.erl
    @"
<Project Sdk="Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup><PackageId>Switch.Middle</PackageId></PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../leaf/leaf.erlproj" Condition="'`$(Mode)' == 'Local'" />
    <PackageReference Include="Switch.Leaf" Version="1.0.0" Condition="'`$(Mode)' != 'Local'" />
  </ItemGroup>
</Project>
"@ | Set-Content middle/middle.erlproj
    '-module(middle). -export([main/0]). main() -> leaf:main().' | Set-Content middle/src/middle.erl
    @"
<Project Sdk="Erlang.Net.Sdk/0.1.0;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup><OutputType>Exe</OutputType><ErlangEntryPoint>app:main/0</ErlangEntryPoint></PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../middle/middle.erlproj" Condition="'`$(Mode)' != 'Package'" />
    <PackageReference Include="Switch.Middle" Version="1.0.0" Condition="'`$(Mode)' == 'Package'" />
    <ErlangOtp Include="lists" Backend="Clr" />
    <ErlangModuleOverride Include="leaf" Backend="Beam" />
  </ItemGroup>
</Project>
"@ | Set-Content app/app.erlproj
    '-module(app). -export([main/0]). main() -> middle:main().' | Set-Content app/src/app.erl
    function Test-Switch($mode, $label) {
        $dest = "$Work/$label"
        dotnet publish app/app.erlproj -c Release -v:q "-p:Mode=$mode" -o $dest
        if ($LASTEXITCODE) { throw "Publish $label" }
        $result = dotnet "$dest/app.dll" --erlang-backend=clr
        if ($LASTEXITCODE -or $result -ne '3') { throw "Run $label $result" }
        $report = Get-Content 'app/obj/Release/net10.0/erlang-publish/report.json' -Raw | ConvertFrom-Json
        $middle = $report.Packages | Where-Object Id -eq Switch.Middle
        $kind = if ($mode -eq 'Package') { 'package' } else { 'project' }
        if ($middle.Kind -ne $kind -or $middle.Files -notcontains 'middle.dll' -or
            ($report.Modules | Where-Object Name -eq leaf).Selected -ne 'Beam' -or
            ($report.Modules | Where-Object Name -eq queue).Reason -ne 'Switch.Leaf/1.0.0') {
            throw "Incorrect publish report for $mode"
        }
        $dir = 'app/obj/Release/net10.0/otp'
        $plan = Get-Content "$dir/plan.json" -Raw | ConvertFrom-Json
        if ($plan.queue.Backend -ne 'Beam' -or $plan.lists.Backend -ne 'Clr' -or $plan.queue.RequestedBy -ne 'Switch.Leaf/1.0.0') { throw "Wrong plan $label $plan" }
        foreach ($file in 'plan.json','inherited.json','packages.txt') {
            if ($label -eq 'first') { Copy-Item "$dir/$file" "$Work/$file" }
            elseif ((Get-FileHash "$dir/$file").Hash -ne (Get-FileHash "$Work/$file").Hash) { throw "Different $file in $label" }
        }
        if (Compare-Object (Get-ChildItem "$Work/first/*.dll" -Name) (Get-ChildItem "$dest/*.dll" -Name)) { throw "Different DLL inventory in $label" }
        Write-Host "PASS $label $mode $result"
    }
    Test-Switch Local first
    foreach ($lib in 'leaf','middle') {
        dotnet pack "$lib/$lib.erlproj" -c Release -v:q -o "$Work/local"
        if ($LASTEXITCODE) { throw "Pack $lib" }
    }
    $env:NUGET_PACKAGES = Join-Path $Work 'consumer'
    dotnet pack middle/middle.erlproj -c Release -p:Mode=Local -o "$Work/packed-local" -v:q
    if ($LASTEXITCODE) { throw 'Pack with local reference' }
    function Read-MiddleDependencies($source) {
        $archive = [IO.Compression.ZipFile]::OpenRead("$Work/$source/Switch.Middle.1.0.0.nupkg")
        try {
            $reader = [IO.StreamReader]::new($archive.GetEntry('Switch.Middle.nuspec').Open())
            try { [xml]$spec = $reader.ReadToEnd() }
            finally { $reader.Dispose() }
            $spec.package.metadata.dependencies.group.dependency |
                ForEach-Object { "$($_.id) $($_.version)" } | Sort-Object
        }
        finally { $archive.Dispose() }
    }
    $deps = Read-MiddleDependencies local
    if ('Switch.Leaf 1.0.0' -notin $deps -or (Compare-Object $deps (Read-MiddleDependencies packed-local))) {
        throw 'Different NuGet dependencies when packing project and package references'
    }
    Write-Host 'PASS identical packed dependencies'
    Test-Switch Package second
    Test-Switch Mixed third
    Test-Switch Local fourth
    # Plain C# bridge deliberately has no OTP SDK. Only its referenced library declares OTP.
    foreach ($name in 'CSharp Leaf','bridge','host') {
        New-Item -ItemType Directory $name | Out-Null
    }
    @"
<Project Sdk="Microsoft.NET.Sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><PackageId>Switch.CSharp</PackageId></PropertyGroup>
  <ItemGroup>
    <ErlangOtp Include="queue" Backend="Beam" Condition="'`$(UseManaged)' != 'true'" />
    <ErlangOtp Include="queue" Backend="Managed" Condition="'`$(UseManaged)' == 'true'" />
  </ItemGroup>
</Project>
"@ | Set-Content 'CSharp Leaf/business.csproj'
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="../CSharp Leaf/business.csproj" /></ItemGroup>
</Project>
"@ | Set-Content bridge/bridge.csproj
    @"
<Project Sdk="Microsoft.NET.Sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../bridge/bridge.csproj" />
    <ProjectReference Include="../CSharp Leaf/business.csproj" Condition="'`$(Diamond)' == 'true'" />
    <PackageReference Include="Switch.Leaf" Version="1.0.0" Condition="'`$(Conflict)' == 'true'" />
    <ErlangOtp Include="queue" Backend="Clr" Condition="'`$(Pin)' == 'true'" />
  </ItemGroup>
</Project>
"@ | Set-Content host/host.csproj
    @"
await using var runtime = await Erlang.Otp.OtpApplication.StartAsync();
foreach (var module in runtime.LibrarySelection.Modules)
    System.Console.WriteLine(module.Module + "/" + module.Backend);
"@ | Set-Content host/Program.cs
    function Test-LocalHost($label, $expected, $options) {
        dotnet restore host/host.csproj -v:q @options
        if ($LASTEXITCODE) { throw "Restore $label" }
        dotnet publish host/host.csproj --no-restore -c Release -o "$Work/$label" -v:q @options
        if ($LASTEXITCODE) { throw "Publish $label" }
        $selected = (dotnet "$Work/$label/host.dll") -join ','
        if ($LASTEXITCODE -or $selected -ne $expected) { throw "Unexpected selection $label $selected" }
        Write-Host "PASS $label $selected"
    }
    Test-LocalHost indirect 'lists/Beam,queue/Beam' @()
    Test-LocalHost diamond 'queue/Managed' @('-p:UseManaged=true','-p:Diamond=true')
    $inherited = Get-Content host/obj/Release/net10.0/otp/inherited.json -Raw | ConvertFrom-Json
    if ($inherited.Count -ne 1 -or (Test-Path diamond/Erlang.Runtime.Beam.dll)) { throw 'Stale engine or duplicated local declaration' }
    $conflict = @('-p:UseManaged=true','-p:Conflict=true')
    $log = dotnet restore host/host.csproj -v:q @conflict 2>&1 | Out-String
    if (!$LASTEXITCODE -or !$log.Contains('Switch.CSharp/1.0.0=Managed') -or !$log.Contains('Switch.Leaf/1.0.0=Beam')) { throw "Missing conflict $log" }
    Write-Host 'PASS local/package conflict rejected'
    Test-LocalHost pinned 'lists/Clr,queue/Clr' ($conflict + '-p:Pin=true')
}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
