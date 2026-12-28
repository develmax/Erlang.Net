param(
    [Parameter(Mandatory)][string]$DotNet,
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$releaseRoot = (Resolve-Path -LiteralPath $Release).Path
$folder = (New-Item -ItemType Directory -Path $Output).FullName
$env:DOTNET_ROOT = Split-Path -Parent $DotNet
$env:Path = "$env:DOTNET_ROOT;$env:Path"
$env:DOTNET_PROCESSOR_COUNT = '2'
$env:DOTNET_DefaultStackSize = '2000000'
$env:MSBUILDDISABLENODEREUSE = '1'
$assemblies = @{}
foreach ($dll in Get-ChildItem -LiteralPath $releaseRoot -Filter 'Erlang*.dll' -File) {
    if ($dll.Name -match '^Erlang\.(Runtime(\..+)?|Terms|Serialization|Beam\..+|Otp\..+|Compiler)\.dll$') {
        $assemblies[$dll.Name] = (Get-FileHash -LiteralPath $dll.FullName).Hash
        Copy-Item -LiteralPath $dll.FullName -Destination $folder
    }
}
if (!$assemblies.ContainsKey('Erlang.Runtime.dll')) { throw 'Missing Release runtime' }

function Confirm-SchedulerAssemblies {
    foreach ($key in $assemblies.Keys) {
        if ((Get-FileHash -LiteralPath (Join-Path $folder $key)).Hash -ne $assemblies[$key]) {
            throw "Changed Release assembly $key"
        }
    }
}

$plans = [ordered]@{
    Inventory = @('', '6 6 1')
    LogAnalysis = @('', 'examples/Schedulers/LogAnalysis/Logs/node-1.log')
    LastSeat = @('0', '1')
    LiveImport = @('')
}
$rows = @()
foreach ($sample in $plans.Keys) {
    $project = "examples/Schedulers/$sample/$sample.csproj"
    & $DotNet build $project -m:1 -c Release --no-dependencies -o $folder -p:UseSharedCompilation=false -p:NuGetAudit=false > "$folder/$sample.log"
    Confirm-SchedulerAssemblies
    foreach ($line in $plans[$sample]) {
        $inputs = @($line.Split(' ', [StringSplitOptions]::RemoveEmptyEntries))
        $messages = @(& $DotNet exec --fx-version 10.0.11 "$folder/$sample.dll" @inputs)
        $rows += [ordered]@{ Sample = $sample; Arguments = $inputs; Output = $messages }
        Write-Output "$sample $line passed"
    }
}
Confirm-SchedulerAssemblies
if ($rows.Count -ne 7) { throw 'Incomplete example run' }
$report = [ordered]@{ Assemblies = $assemblies; Cases = $rows }
$report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$folder/schedulers.json" -Encoding utf8
