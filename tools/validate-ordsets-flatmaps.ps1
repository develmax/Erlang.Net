# Rebuild the archived test producer and observer against the current runtime.
# Requires PowerShell 7, an x64 MSVC developer shell and the pinned Windows OTP.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Installation)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$otp = (Resolve-Path $Installation).Path
$baseline = Get-Content (Join-Path $repo 'reference-baseline.json') -Raw | ConvertFrom-Json
$version = (Get-Content (Join-Path $otp 'releases/*/OTP_VERSION') -Raw).Trim()
if ("OTP-$version" -ne $baseline.tag) { throw 'Wrong OTP installation.' }
$archive = Join-Path $repo 'docs/validation/integration-20261103/native-flat-order-all-apis/ordsets-native-api-frozen.zip'
if ((Get-FileHash $archive).Hash -ne 'AE83D3363813A11D3AE28AF5FEFF7F363D304828EFECA40B30E97A85E4AFD17F') {
    throw 'The archived native test inputs have changed.'
}
$work = Join-Path $repo ('artifacts/ordsets-contracts/' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $work 'source'
$run = Join-Path $work 'capture'
New-Item -ItemType Directory -Path $run | Out-Null
Write-Host "Ordsets evidence directory $work"
Expand-Archive -LiteralPath $archive -DestinationPath $source

# Reuse only the immutable test code. Both runtime libraries and reference data are rebuilt.
$helper = Join-Path $source 'candidate-source/tools/Native/Erlang.NifNativeBackend'
foreach ($file in Get-ChildItem "$helper/NifNativeFlatOrder*.cs") {
    (Get-Content $file.FullName -Raw).Replace('NifNativeMapGraph504','NifNativeMapGraph') |
        Set-Content (Join-Path $work $file.Name) -Encoding utf8NoBOM
}
$program = (Get-Content "$source/Program.cs" -Raw).Replace(
    'Path.GetFullPath("artifacts/ordsets-native-selection-audit/native-api-corpus")','Path.GetFullPath(args[0])')
$program.Replace('tests/Erlang.Tests/Resources/BeamOrdsets381/', 'src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/') |
    Set-Content "$work/Program.cs" -Encoding utf8NoBOM
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <AssemblyName>Erlang.NifNativeBackend</AssemblyName>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="*.cs" />
    <ProjectReference Include="../../../src/Runtime/Erlang.Runtime/Erlang.Runtime.csproj" />
  </ItemGroup>
</Project>
"@ | Set-Content "$work/Probe.csproj" -Encoding utf8NoBOM

$include = (Resolve-Path "$otp/erts-*/include/erl_nif.h").Path | Split-Path
Push-Location $run
try {
    & cl.exe /nologo /LD /O2 "/I$include" "$source/original-producer/fixture.c" /Fe:map_postreturn505.dll
    if ($LASTEXITCODE) { throw 'NIF compilation failed.' }
    & "$otp/bin/erlc.exe" "$source/original-producer/map_postreturn505.erl" "$source/ordsets_native_flat_observer.erl"
    if ($LASTEXITCODE) { throw 'Observer compilation failed.' }
    $capture = @"
ok=map_postreturn505:load("./map_postreturn505"),
Rows=[{N,B,T,ordsets_native_flat_observer:run(element(1,map_postreturn505:make(N,B,T)))}
      || N <- [2,32], B <- [64,65], T <- [0,128]],
ok=file:write_file("original.etf",term_to_binary(Rows,[deterministic])),halt().
"@
    & "$otp/bin/erl.exe" +S 2:2 -noshell -eval $capture
    if ($LASTEXITCODE) { throw 'Native OTP capture failed.' }
}
finally { Pop-Location }

dotnet build "$work/Probe.csproj" -c Release -m:1 -o "$work/bin"
if ($LASTEXITCODE) { throw 'Native map probe build failed.' }
Push-Location $repo
try {
    dotnet "$work/bin/Erlang.NifNativeBackend.dll" $run
    if ($LASTEXITCODE) { throw "Ordsets contract mismatch. See $work" }
}
finally { Pop-Location }
