param([Parameter(Mandatory)][string]$Feed,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("sdk-layout-" + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = (Resolve-Path $Feed).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "Layout tests $Work"
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    New-Item -ItemType Directory app/src,app/include,lib/src,host/src,local,standalone | Out-Null
    $escaped = [Security.SecurityElement]::Escape($Feed)
    "<configuration><packageSources><clear/><add key='sdk' value='$escaped'/><add key='user' value='local'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    function Invoke-Check([string]$Label, [string[]]$Command, [string]$Expected = '') {
        $message = dotnet @Command 2>&1 | Out-String
        if ($Expected) {
            if (!$LASTEXITCODE -or !$message.Contains($Expected)) { throw "$Label expected $Expected $message" }
        } elseif ($LASTEXITCODE) { throw "$Label $message" }
    }
    function Test-Run([string]$Project, [string]$Backend, [string]$Expected, [string]$Entry = '') {
        $folder = "$Work/out-$Expected-$Backend-$([Guid]::NewGuid())"
        Invoke-Check $Expected @('publish', "$Project/$Project.erlproj", '-c','Release',"-p:ErlangBackend=$Backend","-p:ErlangEntryPoint=$Entry",'-o',$folder,'-v:q')
        if (Get-ChildItem $folder -Recurse -File | Where-Object Name -match 'Erlang\.(Build\.Tasks|Compiler|Net\.Sdk|Otp\.Sdk)\.dll|Microsoft\.Build.*\.dll') { throw 'Build tool in publish' }
        $modes = if ($Backend -eq 'Both') { 'clr','beam' } else { $Backend.ToLowerInvariant() }
        foreach ($mode in $modes) {
            $result = dotnet "$folder/$Project.dll" "--erlang-backend=$mode" x y
            if ($LASTEXITCODE -or $result -ne $Expected) { throw "$mode got $result expected $Expected" }
            Write-Host "PASS $Project $Backend/$mode -> $result"
        }
    }
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup></Project>' | Set-Content app/app.erlproj
    '-module(example). -export([main/0]). main() -> 10.' | Set-Content app/src/example.erl
    Test-Run app Clr 10
    Test-Run app Beam 10
    '-export([main/1]).' | Set-Content app/include/api.hrl
    '-module(cli). -include("api.hrl"). main([_,_]) -> 20.' | Set-Content app/src/cli.erl
    Test-Run app Both 20
    '-module(other). -export([main/1,start/0]). main(_) -> 30. start() -> 31.' | Set-Content app/src/other.erl
    Invoke-Check ambiguous @('build','app/app.erlproj','-v:q') 'cli:main/1, other:main/1'
    Write-Host 'PASS ambiguous main rejected with ordered candidates'
    Test-Run app Both 31 'other:start/0'
    '-module(other). -export([start/0]). start() -> main([]). main(_) -> 30.' | Set-Content app/src/other.erl
    '-module(cli). -export([f/0]). f() -> 0. % -export([main/1]).' | Set-Content app/src/cli.erl
    '-module(example). -export([f/0]). f() -> 0.' | Set-Content app/src/example.erl
    Invoke-Check missing @('build','app/app.erlproj','-v:q') 'No exported main/1 or main/0'
    Write-Host 'PASS private main and comment ignored'
    '-module(math). -export([value/0,main/1]). value() -> 42. main(_) -> wrong.' | Set-Content lib/src/math.erl
    '-module(start). -export([main/0]). main() -> math:value().' | Set-Content host/src/start.erl
    foreach ($pair in 'Single/Clr','Single/Beam','Unified/Both','Split/Both') {
        $layout,$backend = $pair.Split('/')
        $id = "Layout.$layout.$backend"
        "<Project Sdk='Erlang.Net.Sdk/0.1.0'><PropertyGroup><PackageId>$id</PackageId><AssemblyName>$id</AssemblyName><ErlangBackend>$backend</ErlangBackend><ErlangPackageLayout>$layout</ErlangPackageLayout></PropertyGroup></Project>" | Set-Content lib/lib.erlproj
        Invoke-Check $id @('pack','lib/lib.erlproj','-o',"$Work/local",'-v:q')
        $count = if ($layout -eq 'Split') { 3 } else { 1 }
        if (@(Get-ChildItem "local/$id.*.nupkg").Count -ne $count) { throw "Package count $id" }
        Write-Host "PASS pack $id $count"
        "<Project Sdk='Erlang.Net.Sdk/0.1.0'><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><PackageReference Include='$id' Version='[1.0.0]'/></ItemGroup></Project>" | Set-Content host/host.erlproj
        Test-Run host $backend 42
    }
    foreach ($bad in 'Single/Both','Unified/Clr','Split/Beam','Unknown/Clr') {
        $layout,$backend = $bad.Split('/')
        Invoke-Check $bad @('pack','lib/lib.erlproj',"-p:ErlangPackageLayout=$layout","-p:ErlangBackend=$backend",'-v:q') 'ERLPACK001'
        Write-Host "PASS rejected $bad"
    }
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Erlang.Build.Tasks" Version="[0.1.0]" PrivateAssets="all"/>
    <Source Include="a.erl" Backend="Clr"/>
    <Source Include="b.erl" Backend="Beam"/>
  </ItemGroup>
  <Target Name="Probe">
    <Erlang.Build.Tasks.ValidatePackageLayout Sources="`@(Source)">
      <Output TaskParameter="EffectiveLayout" PropertyName="Layout"/>
    </Erlang.Build.Tasks.ValidatePackageLayout>
    <Error Condition="'`$(Layout)' != 'Unified'" Text="Wrong layout" />
  </Target>
</Project>
"@ | Set-Content standalone/test.csproj
    Invoke-Check standalone @('msbuild','standalone/test.csproj','-restore','-t:Probe','-v:q')
    Write-Host 'PASS standalone task package and mixed layout'
    # Exercise one Unified assembly with different per-module backends.
    '-module(vat). -export([value/0]). value() -> 8.' | Set-Content lib/src/vat.erl
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><PackageId>Layout.Mixed</PackageId><ErlangPackageLayout>Unified</ErlangPackageLayout></PropertyGroup><ItemGroup><ErlangSource Update="src/vat.erl" Backend="Beam"/></ItemGroup></Project>' | Set-Content lib/lib.erlproj
    Invoke-Check mixed @('pack','lib/lib.erlproj','-o',"$Work/local",'-v:q')
    '-module(start). -export([main/0]). main() -> math:value() + vat:value().' | Set-Content host/src/start.erl
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><PackageReference Include="Layout.Mixed" Version="[1.0.0]"/></ItemGroup></Project>' | Set-Content host/host.erlproj
    Test-Run host Clr 50
    $report = Get-Content host/obj/Release/net10.0/erlang-publish/report.json -Raw | ConvertFrom-Json
    if (($report.Modules | Where-Object Name -eq math).Selected -ne 'Clr' -or
        ($report.Modules | Where-Object Name -eq vat).Selected -ne 'Beam') { throw 'Wrong Unified implementations' }
    Write-Host 'PASS Unified mixed module choices'
}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
