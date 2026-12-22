param([Parameter(Mandatory)][string]$Feed,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("otp-test-" + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = (Resolve-Path $Feed).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "Package tests $Work"
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    $escaped = [Security.SecurityElement]::Escape($Feed)
    "<configuration><packageSources><clear/><add key='local' value='$escaped'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    function Test-OtpProject($name, $items, $expected, $engines, $errorText = '', $erlang = $false) {
        New-Item -ItemType Directory $name | Out-Null
        $extension = if ($erlang) { 'erlproj' } else { 'csproj' }
        $sdk = if ($erlang) { 'Erlang.Net.Sdk/0.1.0' } else { 'Microsoft.NET.Sdk' }
        $project = "$name/App.$extension"
        @"
<Project Sdk="$sdk;Erlang.Otp.Sdk/0.1.0">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ErlangEntryPoint>probe:main/0</ErlangEntryPoint>
  </PropertyGroup>
  <ItemGroup>$items</ItemGroup>
</Project>
"@ | Set-Content $project
        if ($errorText) {
            $log = dotnet restore $project -v:q 2>&1 | Out-String
            if (!$LASTEXITCODE -or !$log.Contains($errorText)) { throw "$name $log" }
            Write-Host "PASS $name rejected"
            return
        }
        if ($erlang) {
            New-Item -ItemType Directory "$name/src" | Out-Null
            '-module(probe). -export([main/0]). main() -> queue:len(queue:from_list([1,2,3])).' | Set-Content "$name/src/probe.erl"
        } else {
            @"
using Erlang;
using System;
using System.Linq;
await using var runtime = await Erlang.Otp.OtpApplication.StartAsync();
Console.WriteLine(string.Join(",", runtime.LibrarySelection.Modules.Select(m => m.Module + "/" + m.Backend)));
if (runtime.LibrarySelection.Modules.Any(m => m.Module == "queue"))
{
    var worker = runtime.Spawn(async context =>
    {
        Term list = Cons.From(new[] { Term.A("a"), Term.A("b"), Term.A("c"), Term.A("d"), Term.A("e") });
        var queue = await runtime.Modules.Call(context, "queue", "from_list", [list]);
        Console.WriteLine(await runtime.Modules.Call(context, "queue", "len", [queue]));
        Console.WriteLine(await runtime.Modules.Call(context, "lists", "reverse", [list]));
        return Nil.Value;
    });
    Console.WriteLine(await worker.Completion);
}
"@ | Set-Content "$name/Program.cs"
        }
        $output = "$Work/$name/out"
        dotnet publish $project -c Release -v:q -o $output
        if ($LASTEXITCODE) { throw "Publish failed for $name" }
        $files = Get-ChildItem $output -File -Recurse
        if ($files | Where-Object Name -match '^(Erlang\.(Compiler|Tool|Net\.Sdk|Otp\.Sdk)|Microsoft\.(CodeAnalysis|Build))|\.(erl|cs)$') { throw "Build assets leaked in $name" }
        foreach ($engine in 'Clr','Beam') {
            if ((Test-Path "$output/Erlang.Runtime.$engine.dll") -ne ($engine -in $engines)) { throw "$name unexpected runtime $engine" }
        }
        $report = Get-Content "$name/obj/Release/net10.0/erlang-publish/report.json" -Raw | ConvertFrom-Json
        $reported = @($report.Modules | Where-Object Kind -eq OTP)
        $plan = Get-Content "$name/obj/Release/net10.0/otp/plan.json" -Raw | ConvertFrom-Json
        if (!$reported.Count -or $reported.Count -ne @($plan.psobject.Properties).Count) { throw "$name module count" }
        foreach ($m in $reported) {
            $choice = $plan.($m.Name)
            if ($m.Selected -ne $choice.Backend -or $m.Reason -ne $choice.RequestedBy -or
                $m.Providers -notcontains $choice.Package -or $report.Packages.Id -notcontains $choice.Package) {
                throw "$name OTP report mismatch for $($m.Name)"
            }
        }
        if ($name -eq 'Meta') {
            $option = $report.Optimization.Options | Where-Object Goal -eq 'Use planned OTP packages'
            if ($option.Packages -notcontains 'Erlang.Otp.Stdlib' -or
                $option.Packages -contains 'Erlang.Otp.Stdlib.Managed' -or
                $option.Files -notcontains 'Erlang.Runtime.Clr.dll' -or $option.Files -notcontains 'Erlang.Runtime.Beam.dll') {
                throw 'Incorrect metapackage savings'
            }
        }
        if ($name -eq 'Beam') {
            $option = $report.Optimization.Options | Where-Object Goal -eq 'Remove Beam'
            if (!$option.Blockers.Count -or $null -ne $option.EstimatedRemovedBytes) { throw 'OTP plan must retain Beam' }
        }
        $actual = (dotnet "$output/App.dll") -join ' '
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$name got $actual expected $expected" }
        Write-Host "PASS $name $actual"
    }
    $result = '5 [e,d,c,b,a] normal'
    foreach ($variant in 'Managed','Beam','Clr') {
        $items = "<ErlangOtp Include='queue' Backend='$variant'/>"
        if ($variant -eq 'Managed') { $items += "<ErlangOtp Include='lists' Backend='Managed'/>" }
        Test-OtpProject $variant $items "lists/$variant,queue/$variant $result" @($variant)
    }
    foreach ($pair in @('Clr/Beam','Beam/Clr','Clr/Managed','Beam/Managed','Managed/Clr','Managed/Beam')) {
        $q,$l = $pair.Split('/')
        Test-OtpProject "$q-$l" "<ErlangOtp Include='queue' Backend='$q'/><ErlangOtp Include='lists' Backend='$l'/>" "lists/$l,queue/$q $result" @($q,$l)
    }
    Test-OtpProject 'ManagedGraph' '<ErlangOtp Include="erl_comment_scan" Backend="Managed"/>' 'erl_comment_scan/Managed,lists/Managed,string/Managed,unicode/Managed,unicode_util/Managed' @()
    Test-OtpProject 'Cycle' '<ErlangOtp Include="sets" Backend="Beam"/>' 'lists/Beam,maps/Beam,proplists/Beam,sets/Beam' @('Beam')
    Test-OtpProject 'Erlang' '<ErlangOtp Include="queue" Backend="Beam"/>' '3' @('Clr','Beam') '' $true
    Test-OtpProject 'Meta' '<PackageReference Include="Erlang.Otp.Stdlib" Version="[0.1.0]"/><ErlangOtp Include="lists" Backend="Managed"/>' 'lists/Managed' @('Beam','Clr')
    Test-OtpProject 'MixedGraph' '<ErlangOtp Include="string" Backend="Managed"/><ErlangOtp Include="lists" Backend="Clr"/>' 'lists/Clr,string/Managed,unicode/Managed,unicode_util/Managed' @('Clr')
    Test-OtpProject 'External' '<ErlangOtp Include="ct_proper_ext" Backend="Beam"/>' '' @() 'proper_types'
    Test-OtpProject 'Missing' '<ErlangOtp Include="unknown_otp"/>' '' @() 'project -> unknown_otp'
    Test-OtpProject 'Unavailable' '<ErlangOtp Include="gb_sets" Backend="Managed"/>' '' @() 'gb_sets / Managed'
    Test-OtpProject 'Conflict' '<ErlangOtp Include="lists" Backend="Clr"/><ErlangOtp Include="lists" Backend="Beam"/>' '' @() 'duplicate ErlangOtp'
}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
