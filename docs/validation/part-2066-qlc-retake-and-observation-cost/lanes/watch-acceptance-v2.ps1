$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$partition = Get-Content -LiteralPath "$root/partition-v2.json" -Raw | ConvertFrom-Json
$knownStatus = ''
while ($true) {
    $json = (& "$root/measure-acceptance-v2.ps1") -join "`n"
    $summary = $json | ConvertFrom-Json
    $status = @($summary.Counts | Sort-Object Name | ForEach-Object {"$($_.Name)=$($_.Count)"}) -join ','
    if ($status -cne $knownStatus) {
        $summary | ConvertTo-Json -Depth 6 -Compress | Add-Content -LiteralPath "$root/status-history-v2.jsonl"
        $knownStatus = $status
    }
    if ($summary.Compared -eq 1366) {
        & "$root/verify-release-v2.ps1"
        return
    }
    foreach ($scope in $partition.Assignments) {
        $completion = @($summary.LaneCounts | Where-Object Name -CEQ $scope.Name)
        if ($completion.Count -eq 1 -and $completion[0].Count -eq $scope.Count) {
            if ($scope.Name -ceq 'primary' -and -not (Test-Path -LiteralPath "$root/primary-prefix-ready.json")) {
                $summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$root/primary-prefix-ready.json"
            }
            continue
        }

        $child = Get-CimInstance Win32_Process -Filter "ProcessId=$($scope.Pid)"
        $argument = "$($scope.Report)/candidate.json".Replace('\','/')
        if (-not $child -or $child.Name -cne 'dotnet.exe' -or -not $child.CommandLine.Replace('\','/').Contains($argument)) {
            throw "Lane $($scope.Name) ended before all assigned paths were reported"
        }
    }
    Start-Sleep -Seconds 35
}
