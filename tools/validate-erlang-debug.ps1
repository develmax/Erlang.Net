param([Parameter(Mandatory)][string]$Feed,
    [string]$Python = 'python',
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("erlang debugger " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
$example = "$PSScriptRoot/../examples/SdkDebug"
$previous = $env:NUGET_PACKAGES
function Check($ok, $description) {
    if (!$ok) { throw $description }
    Write-Host "PASS $description"
}
function Run-Debugger([string[]]$Engines = @('Clr','Beam')) {
    dotnet build DebugDemo.erlproj -p:ErlangDebug=true -v:q
    if ($LASTEXITCODE) { throw 'Debug compilation failed' }
    & $Python "$PSScriptRoot/validate-erlang-debug.py" @Engines
    if ($LASTEXITCODE) { throw 'DAP scenario failed' }
}
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    "<configuration><packageSources><clear/><add key='sdk' value='$Feed'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    Copy-Item "$example/DebugDemo.erlproj" .
    Copy-Item "$example/src" . -Recurse
    $source = Get-Content src/demo.erl
    if ($source[2].Trim() -or $source[5] -notmatch 'Order =') { throw 'Unexpected debug fixture' }
    $source[2] = '-record(order,{base,fees}).'
    $source[5] = '    Packet = #{payload => <<255,5:3>>}, Order = #order{base=Base,fees=[2,3]},'
    $source | Set-Content src/demo.erl
    Run-Debugger
    foreach ($verb in 'pack','publish') {
        $result = dotnet $verb DebugDemo.erlproj -c Debug -p:ErlangDebug=true -p:IsPackable=true -v:q 2>&1 | Out-String
        Check ($LASTEXITCODE -ne 0 -and $result.Contains('Disable ErlangDebug')) "blocked $verb of instrumented code"
    }
    dotnet publish DebugDemo.erlproj -c Debug -o published -v:q
    Check ($LASTEXITCODE -eq 0 -and !(Test-Path obj/Debug/net10.0/erlang/debug-src)) 'normal publish has a separate intermediate tree'
    foreach ($engine in 'clr','beam') {
        $result = dotnet published/DebugDemo.dll "--erlang-backend=$engine"
        Check ($LASTEXITCODE -eq 0 -and "$result" -eq '{{42,[3]},[]}') "normal $engine execution after debug build"
    }
    New-Item -ItemType Directory library/src | Out-Null
    Copy-Item src/price.erl library/src/
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><ErlangBackend>Both</ErlangBackend></PropertyGroup></Project>' | Set-Content library/Costs.erlproj
    $reference = '<ItemGroup><ErlangSource Remove="src/price.erl"/><ProjectReference Include="library/Costs.erlproj"/></ItemGroup>'
    (Get-Content "$example/DebugDemo.erlproj" -Raw).Replace('</Project>', "$reference</Project>") | Set-Content DebugDemo.erlproj
    Run-Debugger
    Check ((Select-String -Path library/obj/erlang-debug/Debug/net10.0/erlang/Project.g.cs -Pattern 'DebugMap.*price.erl' -Quiet) -and !(Test-Path library/obj/erlang-debug/Debug/net10.0/erlang/debug-src)) 'step through local ProjectReference'
    $mixed = $reference.Replace('</ItemGroup>', '<ErlangModuleOverride Include="price" Backend="Beam"/></ItemGroup>')
    (Get-Content "$example/DebugDemo.erlproj" -Raw).Replace('</Project>', "$mixed</Project>") | Set-Content DebugDemo.erlproj
    Run-Debugger @('Mixed')
    $expanded = "$PSScriptRoot/../examples/SdkCompilerDebug"
    New-Item -ItemType Directory expanded | Out-Null
    Copy-Item "$expanded/DebugDemo.erlproj","$expanded/src","$expanded/include" expanded -Recurse
    Push-Location expanded
    try {
        Run-Debugger
    } finally {
        Pop-Location
    }
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $previous
}
