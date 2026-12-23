param([Parameter(Mandatory)][string]$Feed,
    [Parameter(Mandatory)][string]$OtpRoot,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("erlang tests " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$OtpRoot = (Resolve-Path $OtpRoot).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
foreach ($part in 'SdkTests.erlproj','src','test','tests') { Copy-Item "$PSScriptRoot/../examples/SdkTests/$part" $Work -Recurse }
$previous = $env:NUGET_PACKAGES
function Check($ok, $description) {
    if (!$ok) { throw $description }
    Write-Host "PASS $description"
}
function Suite($name, $total, $failed, [string[]]$options, $message = '') {
    $log = dotnet test SdkTests.erlproj -c Release -v:q --logger "trx;LogFileName=$name.trx" @options 2>&1
    $status = $LASTEXITCODE
    $log | Set-Content "$name.log"
    if (!(Test-Path "TestResults/$name.trx")) { throw "$name missing TRX. See $Work/$name.log" }
    [xml]$report = Get-Content "TestResults/$name.trx" -Raw
    $counts = $report.TestRun.ResultSummary.Counters
    Check ($status -eq [int]($failed -gt 0) -and $counts.total -eq "$total" -and $counts.failed -eq "$failed" -and
        $counts.passed -eq "$($total-$failed)" -and @($report.TestRun.Results.UnitTestResult).Count -eq $total) "$name TRX total=$total failed=$failed exit=$status"
    if ($message) { Check ($report.TestRun.InnerText.Contains($message)) "$name diagnostic $message" }
}
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    "<configuration><packageSources><clear/><add key='sdk' value='$Feed'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    '-module(extra). -export([helper_test/1]). helper_test(N) -> N. % fake_test() -> ok.' | Set-Content src/extra.erl
    $compare = @('-p:ErlangCompareOtp=true', "-p:ErlangOtpRoot=$OtpRoot")
    Suite reference 9 0 $compare
    $catalog = Get-Content bin/Release/net10.0/SdkTests.dll.erltests.json -Raw | ConvertFrom-Json
    Check ($catalog.Cases.Count -eq 6 -and @($catalog.Cases | Where-Object { $_.Function -eq 'sum_test' -and $_.Line -eq 4 -and (Test-Path $_.File) }).Count -eq 2) 'export discovery, arity, comments and source locations'
    $list = dotnet test SdkTests.erlproj -c Release --no-build --list-tests | Out-String
    Check ($LASTEXITCODE -eq 0 -and $list.Contains('math_tests.sum_test.Clr') -and $list.Contains('fixture_tests.addition_test_.Otp') -and $list.Contains('math_tests.group_test_.Beam')) 'VSTest list-tests'
    Suite filtered 1 0 @('--no-build','--filter','Backend=Clr&FullyQualifiedName~sum_test')
    $original = Get-Content test/math_tests.erl -Raw
    $original.Replace('{sum, 3}', '{sum, 4}') | Set-Content test/math_tests.erl
    Suite skew 3 2 @('--no-build','--filter','FullyQualifiedName~sum_test') 'OTP result'
    $original | Set-Content test/math_tests.erl
    foreach ($engine in 'Clr','Beam') {
        Suite $engine 3 0 @("-p:ErlangBackend=$engine")
    }
    Suite both 6 0 @()
    New-Item -ItemType Directory lib/src | Out-Null
    Copy-Item src/arithmetic.erl lib/src/
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><ErlangBackend>Both</ErlangBackend></PropertyGroup></Project>' | Set-Content lib/calc.erlproj
    $project = Get-Content SdkTests.erlproj -Raw
    $items = '<ItemGroup><ProjectReference Include="lib/calc.erlproj"/><ErlangSource Remove="src/arithmetic.erl"/><ErlangModuleOverride Include="math_tests" Backend="Beam"/><ErlangModuleOverride Include="fixture_tests" Backend="Clr"/></ItemGroup>'
    $project.Replace('</Project>', "$items</Project>") | Set-Content SdkTests.erlproj
    Suite mixed 6 0 $compare
    [xml]$mixed = Get-Content TestResults/mixed.trx -Raw
    $ids = $mixed.TestRun.Results.UnitTestResult.testName
    Check ($ids -contains 'math_tests.sum_test.Beam' -and $ids -contains 'fixture_tests.addition_test_.Clr' -and $ids -notcontains 'math_tests.sum_test.Clr') 'per-module engines and ProjectReference'
    Check (!(Get-ChildItem lib/bin/Release/net10.0/*Test* ) -and !(Select-String -Path lib/obj/project.assets.json -SimpleMatch -Pattern 'Microsoft.NET.Test.Sdk')) 'library excludes test adapter and test SDK'
    $project | Set-Content SdkTests.erlproj
    $original.Replace('?_assert(true)', '?_assert(false)') | Set-Content test/math_tests.erl
    Suite assertion 3 3 ($compare + @('--filter','FullyQualifiedName~group_test_')) 'assert'
    [xml]$failed = Get-Content TestResults/assertion.trx -Raw
    foreach ($case in $failed.TestRun.Results.UnitTestResult) {
        Check ($case.Output.ErrorInfo.Message.Contains('assert') -and $case.Output.ErrorInfo.StackTrace.Contains('math_tests.erl:line 8')) "failure location $($case.testName)"
    }
    $original | Set-Content test/math_tests.erl
    Suite absent 2 2 @('-p:ErlangBackend=Clr','-p:ErlangCompareOtp=true',"-p:ErlangOtpRoot=$Work/missing",'--filter','FullyQualifiedName~sum_test') 'OTP failed'
    '-module(wait_tests). -export([wait_test/0]). wait_test() -> receive stop -> ok end.' | Set-Content test/wait_tests.erl
    Suite deadline 2 2 @('-p:ErlangTestTimeoutSeconds=2','--filter','FullyQualifiedName~wait_test') 'timed out'
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $previous
}
