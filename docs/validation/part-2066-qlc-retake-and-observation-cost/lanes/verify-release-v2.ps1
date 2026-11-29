$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$reference = 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/library376-official-compiler/installed'
& "$root/measure-acceptance-v2.ps1" -VerifyAllBytes
$images = @(Get-Content -LiteralPath "$root/verified-image-digests.json" -Raw | ConvertFrom-Json)
if ($images.Count -ne 1366) {
    throw 'Verified image manifest is incomplete'
}
$manifestItems = foreach ($image in $images) {
    $relative = $image.Path.Replace('\','/')
    $generated = $image.Generated.Replace('\','/')
    if ($relative.Contains('"') -or $generated.Contains('"')) {
        throw "Unexpected quote in $relative"
    }
    '{"' + $relative + '","' + $generated + '"}'
}
$manifest = "$root/verified-images.terms"
[IO.File]::WriteAllText($manifest, "[" + ($manifestItems -join ",`n") + "].`n")
$env:ERL_FLAGS = '+S 1:1 +P 4096 +Q 1024 +SDcpu 1 +SDio 1 +A 1'
$env:ERL_CRASH_DUMP_SECONDS = '0'
$eval = Get-Content -LiteralPath "$root/prepare-verified-images.eval" -Raw
$started = Get-Date
& "$reference/bin/erl.exe" -noshell -eval $eval -s init stop -extra $manifest "$root/native-prepared.terms" 1> "$root/native.stdout.log" 2> "$root/native.stderr.log"
$exit = $LASTEXITCODE
[pscustomobject]@{
    Started = $started.ToString('o')
    Ended = Get-Date -Format o
    Exit = $exit
    ManifestSha256 = (Get-FileHash -LiteralPath $manifest).Hash
    Output = Get-Content -LiteralPath "$root/native.stdout.log" -Raw
} | ConvertTo-Json | Set-Content -LiteralPath "$root/native-prepared-receipt.json"
if ($exit -ne 0) {
    throw "Windows ERTS preparation exited $exit"
}
