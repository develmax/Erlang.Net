$ErrorActionPreference = 'Stop'
function Invoke-Example {
    & dotnet @args
    if ($LASTEXITCODE) { throw "dotnet $args failed ($LASTEXITCODE)" }
}
Push-Location $PSScriptRoot
try {
    Invoke-Example build Interop.slnx -c Release '-m:1' '-p:BuildInParallel=false'
    if (Get-ChildItem Pure/bin/Release/net10.0/Erlang*.dll) {
        throw 'Unexpected runtime dependency in the typed list application'
    }
    Invoke-Example run --project Pure -c Release --no-build
    Invoke-Example run --project App -c Release --no-build
    Invoke-Example run --project Host -c Release --no-build '--' 154
    $image = Join-Path $PSScriptRoot 'Host/obj/routing_policy.beam'
    Invoke-Example ../../tools/Build/Erlang.Tool/bin/Release/net10.0/Erlang.Tool.dll compile-beam Host/routing_policy.erl $image
    Invoke-Example run --project Host -c Release --no-build '--' 154 $image
} finally {
    Pop-Location
}
