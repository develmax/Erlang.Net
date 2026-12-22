[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work,[Parameter(Mandatory)][string]$Stage,
      [Parameter(Mandatory)][string]$Output,[switch]$RefreshExcluded,[string]$TestCatalog)
$ErrorActionPreference = 'Stop'
$Work = (Resolve-Path $Work).Path
$root = "$Work/repo"
$receipt = Get-Content "$Work/prepared.json" -Raw | ConvertFrom-Json
$provider = "$root/artifacts/library376-official-compiler"
$profile = Get-Content "$provider/official-admission.json" -Raw | ConvertFrom-Json
$pin = Get-Content "$root/reference-baseline.json" -Raw | ConvertFrom-Json
if ((git -C $root rev-parse HEAD) -cne $receipt.head -or (git -C $root branch --show-current) -or
    $pin.commit -cne $receipt.commit -or $pin.tag -cne $receipt.tag -or
    $profile.SourceCommit -cne $pin.commit -or $profile.ReleaseTag -cne $pin.tag -or
    !$profile.EveryExtractedFileMatchesArchive -or $profile.ArchiveSha256 -cne $receipt.archive -or
    (Get-FileHash "$provider/otp_win64_$($profile.ReleaseVersion).zip").Hash -cne $receipt.archive -or
    (Get-FileHash "$provider/execution-files.json").Hash -cne $profile.ExecutionManifestSha256) { throw 'Invalid candidate identity' }
function Get-Digest([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
    finally { $stream.Dispose() }
}
$readiness = $null
if ($TestCatalog) {
    $listing = Get-Content -LiteralPath $TestCatalog -Raw | ConvertFrom-Json -AsHashtable
    if (!$listing.Listed -or $listing.Partial -or !$listing.Tests.Count) { throw 'Expected the full test catalog' }
    $source = Get-Content "$root/docs/otp-inventory.json" -Raw | ConvertFrom-Json -AsHashtable
    $ledger = Get-Content "$root/docs/mfa-compatibility.json" -Raw | ConvertFrom-Json -AsHashtable
    foreach ($item in $source,$ledger) {
        if ($item.Tag -cne $pin.tag -or $item.Commit -cne $pin.commit) { throw 'Stale readiness metadata' }
    }
    $registered = Get-Content "$root/docs/supported-mfas.json" -Raw | ConvertFrom-Json -AsHashtable
    $tests = @($listing.Tests.Name | Where-Object { $_ -clike 'mfa/*' })
    if (!$tests.Count -or !$source.Modules.Count) { throw 'Missing readiness inventory' }
    foreach ($rows in $registered,$ledger.Entries) {
        $names = @($rows | ForEach-Object { "mfa/$($_.Module):$($_.Function)/$($_.Arity)" })
        if (Compare-Object $tests $names -CaseSensitive) { throw 'Runtime test and MFA inventories differ' }
    }
    foreach ($row in $registered) {
        if ($row.Evidence -cne "mfa/$($row.Module):$($row.Function)/$($row.Arity)") { throw 'MFA test link differs' }
    }
    $readiness = [ordered]@{sourceModules=$source.Modules.Count;directTests=$tests.Count}
}
# Bind each digest to its own relative path. Separate cases can have identical old values.
$testFiles = 0
$testPlans = @(git -C $root ls-tree -r --name-only HEAD tests | Where-Object { $_ -clike '*/manifest.json' })
if ($LASTEXITCODE -or !$testPlans.Count) { throw 'Missing test fixture inventory' }
foreach ($plan in $testPlans) {
    $document = Get-Content -LiteralPath "$root/$plan" -Raw | ConvertFrom-Json -AsHashtable
    if ($document -isnot [Collections.IDictionary]) { continue }
    $entries = $document.Files ?? $document
    if ($entries -isnot [Collections.IDictionary]) { continue }
    $directory = Split-Path "$root/$plan"
    foreach ($entry in $entries.GetEnumerator()) {
        if ($entry.Value -isnot [string] -or $entry.Value -notmatch '^[0-9a-f]{64}$') { continue }
        $key = $entry.Key
        if ([IO.Path]::IsPathRooted($key) -or $key.Replace('\','/').Split('/') -contains '..') { throw $key }
        if ((Get-Digest "$directory/$key") -ne $entry.Value) { throw "Test fixture differs $plan $key" }
        $testFiles++
    }
}
if (!$testFiles) { throw 'No test fixture digests found' }
$inventory = @{}
foreach ($file in Get-Content "$provider/execution-files.json" -Raw | ConvertFrom-Json) {
    if ((Get-Digest "$provider/installed/$($file.Path)") -cne $file.Sha256) { throw $file.Path }
    $inventory.Add($file.Path,$file.Sha256)
}
if ($inventory.Count -ne $receipt.files -or [IO.Directory]::GetFiles("$provider/installed",'*','AllDirectories').Length -ne $inventory.Count) { throw 'Incomplete installation' }
$stageReport = Get-Content "$Stage/report.json" -Raw | ConvertFrom-Json
if ($stageReport.commit -cne $receipt.commit -or $stageReport.tag -cne $receipt.tag -or $stageReport.archive -cne $receipt.archive -or
    (Get-Digest "$Stage/import.json") -cne $stageReport.importSha256) { throw 'Invalid import receipt' }
$import = @{}
foreach ($file in Get-Content "$Stage/import.json" -Raw | ConvertFrom-Json) {
    if ($inventory[$file.Path] -cne $file.Sha256 -or (Get-Digest "$root/$($file.Target)") -cne $file.Sha256) { throw $file.Target }
    $import.Add($file.Target,$file.Sha256)
}
$tracked = @(git -C $root ls-tree -r --name-only HEAD src/Otp/Original)
if ($LASTEXITCODE -or !$tracked.Count) { throw 'Missing base inventory' }
$expected = @($tracked | Where-Object { $_ -like '*/Otp/Original/*/Otp/*' -and $_ -notmatch '/Erlang\.Otp\.Stdlib\.Beam/Otp/(official-additions|process-provenance|provenance)\.json$' })
if (Compare-Object $expected @($import.Keys) -CaseSensitive) { throw 'Import membership changed. Review additions and removals.' }
$trackedPlans = @($tracked | Where-Object { $_ -like '*/provenance.json' })
$plans = @(Get-ChildItem "$root/src/Otp/Original" -Recurse -Filter provenance.json)
$paths = @($plans | ForEach-Object { [IO.Path]::GetRelativePath($root,$_.FullName).Replace('\','/') })
if (Compare-Object $trackedPlans $paths -CaseSensitive) { throw 'Manifest membership changed' }
$apps = @()
foreach ($manifest in $plans) {
    $m = Get-Content $manifest -Raw | ConvertFrom-Json -AsHashtable
    if ($m.Images) {
        foreach ($entry in $m.Images) {
            if ((Get-Digest "$($manifest.DirectoryName)/$($entry.Module).beam") -cne ($entry.ImageSha256 ?? $entry.BeamSha256) -or
                (Get-Digest "$($manifest.DirectoryName)/$($entry.Module).erl") -cne $entry.SourceSha256) { throw $entry.Module }
        }
        $relative = [IO.Path]::GetRelativePath($root,$manifest.FullName).Replace('\','/')
        $variant = $relative -ceq 'src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Variants/BackendSelection/provenance.json'
        if ($variant) {
            git -C $root diff --quiet HEAD -- $relative
            if ($LASTEXITCODE) { throw 'Review changes to the frozen backend selection evidence' }
        }
        if (!$variant -and $m.Pin -cne $receipt.commit) { throw $manifest }
        $apps += [ordered]@{application=if ($variant) {'stdlib variant'} else {'stdlib'};pin=$m.Pin;images=$m.Images.Count}
        continue
    }
    if ($m.SourceCommit -cne $receipt.commit -or $m.ReleaseTag -cne $receipt.tag -or $m.ArchiveSha256 -cne $receipt.archive -or
        $m.ExecutionManifestSha256 -cne $profile.ExecutionManifestSha256) { throw $manifest }
    $folder = "lib/$($m.Application)-$($m.Version ?? $m.ApplicationVersion)"
    $dir = $manifest.DirectoryName
    $catalog = Get-Content "$dir/catalog.json" -Raw | ConvertFrom-Json -AsHashtable
    $listed = @{}
    foreach ($file in $m.Files) {
        if ($inventory["$folder/$($file.Path)"] -cne $file.Sha256 -or (Get-Digest "$dir/Otp/$($file.Path)") -cne $file.Sha256) { throw "$folder/$($file.Path)" }
        $listed.Add($file.Path,$file.Sha256)
    }
    foreach ($key in $catalog.Images.Keys) {
        $paths = @($listed.Keys | Where-Object { [IO.Path]::GetFileName($_) -ceq "$key.beam" })
        if ($paths.Count -ne 1 -or $listed[$paths[0]] -cne $catalog.Images[$key]) { throw "$folder/$key" }
    }
    foreach ($key in $catalog.Resources.Keys) {
        $path = if ($listed.ContainsKey($key)) { $key } elseif ($key.StartsWith('support/')) { $key.Substring(8) } else { "ebin/$key" }
        if ($listed[$path] -cne $catalog.Resources[$key]) { throw "$folder/$key" }
    }
    $updated = $false
    foreach ($file in $m.ExcludedNativeProducerFiles) {
        $hash = $inventory["$folder/$($file.Path)"]
        if (!$hash -or (Test-Path "$dir/Otp/$($file.Path)")) { throw $file.Path }
        if ($hash -cne $file.Sha256) {
            if (!$RefreshExcluded) { throw $file.Path }
            $file.Sha256 = $hash
            $updated = $true
        }
    }
    if ($updated) { [IO.File]::WriteAllText($manifest.FullName,($m | ConvertTo-Json -Depth 30).ReplaceLineEndings([string][char]10)) }
    $apps += [ordered]@{application=$m.Application;files=$listed.Count;images=$catalog.Images.Count;excluded=$m.ExcludedNativeProducerFiles.Count}
}
$stdlib = "$root/src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam"
$additional = Get-Content "$stdlib/Otp/official-additions.json" -Raw | ConvertFrom-Json
$processes = Get-Content "$stdlib/Otp/process-provenance.json" -Raw | ConvertFrom-Json -AsHashtable
if ($additional.SourceCommit -cne $pin.commit -or $additional.Release -cne $pin.tag -or $processes.Pin -cne $pin.commit -or
    !$additional.Files.Count -or !$processes.Images.Count) { throw 'Invalid stdlib bindings' }
foreach ($item in $additional.Files) {
    if ($inventory[$item.ProviderPath] -cne $item.Sha256 -or (Get-Digest "$stdlib/$($item.Path)") -cne $item.Sha256) { throw $item.Path }
}
foreach ($module in $processes.Images.Keys) {
    $folders = if ($module -in 'gen_sys_observer391','gen_sys_server391','gen_status_callback391','gen_status_legacy391') {
        "$root/examples/HelloOtpProcesses/Otp","$root/tests/Erlang.Tests/Resources/LibraryProcesses391"
    } else { "$stdlib/Otp" }
    foreach ($folder in $folders) {
        if ((Get-Digest "$folder/$module.beam") -cne $processes.Images[$module]) { throw "$folder/$module" }
    }
}
foreach ($entry in Get-Content "$stdlib/catalog.json" -Raw | ConvertFrom-Json) {
    if ((Get-Digest "$stdlib/Otp/$($entry.Name).beam") -cne $entry.Sha256) { throw $entry.Name }
}
$resources = Get-Content "$stdlib/resources.json" -Raw | ConvertFrom-Json -AsHashtable
foreach ($key in $resources.Keys) {
    if ((Get-Digest "$stdlib/Otp/$key") -cne $resources[$key]) { throw $key }
}
[ordered]@{tag=$pin.tag;commit=$pin.commit;archive=$receipt.archive;inventory=$inventory.Count;imports=$import.Count;testFiles=$testFiles;readiness=$readiness;stdlibAdditions=$additional.Files.Count;processImages=$processes.Images.Count;applications=$apps} |
    ConvertTo-Json -Depth 10 | Set-Content $Output -Encoding utf8NoBOM
