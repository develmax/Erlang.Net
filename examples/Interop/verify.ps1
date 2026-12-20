$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet build Interop.slnx -c Release -m:1 -p:BuildInParallel=false
    if ($LASTEXITCODE) { throw 'Build failed' }
    if (Get-ChildItem Pure/bin/Release/net10.0/Erlang*.dll) { throw 'Runtime dependency in Pure' }
    foreach ($project in 'Pure','App','Host') {
        dotnet run --project $project -c Release --no-build
        if ($LASTEXITCODE) { throw "$project failed" }
    }
    dotnet build Pure -c Release -m:1 -p:EqualityProbe=true -clp:ErrorsOnly
    if ($LASTEXITCODE) { throw 'Equality build failed' }
    dotnet Pure/bin/Release/net10.0/Pure.dll equality
    if ($LASTEXITCODE) { throw 'Equality failed' }
    Write-Host 'PASS exact equality and negative factor'
    $log = Join-Path $PSScriptRoot 'Pure/obj/negative.log'
    $PSNativeCommandUseErrorActionPreference = $false
    dotnet build Pure -c Release -m:1 -p:NegativeProbe=true "-flp:logfile=$log" -clp:ErrorsOnly
    if (!$LASTEXITCODE -or !(Select-String -LiteralPath $log -SimpleMatch 'PURE001: query:run/1 Unsupported call self/0' -Quiet)) {
        throw 'Expected PURE001'
    }
    Write-Host 'PASS unsupported query rejected'
    dotnet build Pure --no-restore -c Release -m:1 -clp:ErrorsOnly
    if ($LASTEXITCODE) { throw 'Valid query failed after negative probe' }
    dotnet Pure/bin/Release/net10.0/Pure.dll
    if ($LASTEXITCODE) { throw 'Original query was not restored' }
}
finally {
    Pop-Location
}
