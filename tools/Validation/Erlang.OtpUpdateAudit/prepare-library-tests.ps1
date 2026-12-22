[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = 'Stop'
$Work = (Resolve-Path $Work).Path
$receipt = Get-Content "$Work/prepared.json" -Raw | ConvertFrom-Json
$root = "$Work/repo"
if ((git -C $root rev-parse HEAD) -cne $receipt.head -or (git -C $root branch --show-current)) { throw 'Expected a detached upgrade candidate' }
$provider = "$root/artifacts/library376-official-compiler"
$profile = Get-Content "$provider/official-admission.json" -Raw | ConvertFrom-Json
$installation = "$provider/installed"
if ($profile.SourceCommit -cne $receipt.commit -or $profile.ArchiveSha256 -cne $receipt.archive -or
    !$profile.EveryExtractedFileMatchesArchive -or (Get-FileHash "$provider/execution-files.json").Hash -cne $profile.ExecutionManifestSha256) { throw 'Invalid admission' }
$inventory = @{}
foreach ($file in Get-Content "$provider/execution-files.json" -Raw | ConvertFrom-Json) {
    $inventory.Add($file.Path,$file.Sha256)
}
$versions = @{}
foreach ($dir in Get-ChildItem "$installation/lib" -Directory) {
    if ($dir.Name -match '^(\w+)-[\d.]+$') { $versions.Add($Matches[1],$dir.Name) }
}
function Update-ApplicationPaths([string]$Text) {
    [regex]::Replace($Text,'(?<![\w-])(\w+)-[\d.]+(?=/)',{
        param($match)
        $versions[$match.Groups[1].Value] ?? $match.Value
    })
}
function Confirm-CompilerBinding($Binding) {
    $path = Update-ApplicationPaths $Binding.Path
    if (!$inventory[$path] -or (Get-FileHash "$installation/$path").Hash -cne $inventory[$path]) { throw $path }
    $Binding.Path = $path
    $Binding.Sha256 = $inventory[$path]
}
. "$root/tools/project-layout.ps1"
function Update-RegexObservers([string]$Directory,[string[]]$Modules) {
    $path = Join-Path $root "$Directory/manifest.json"
    $manifest = Get-Content $path -Raw | ConvertFrom-Json -AsHashtable
    $files = $manifest.Files ?? $manifest
    foreach ($key in $files.Keys) {
        if ((Get-FileHash "$root/$Directory/$key").Hash -cne $files[$key]) { throw "Changed regex input $key" }
    }
    if ($manifest.Files) {
        $image = "lib/$($versions.stdlib)/ebin/re.beam"
        if ($inventory[$image] -cne $files['re.beam']) { throw 'Review changed original re.beam before refreshing captures' }
        $manifest.Commit = $profile.SourceCommit
        $manifest.Baseline = $profile.ReleaseTag
    }
    $out = New-Item -ItemType Directory -Path "$Work/observer-build/regex" -Force
    foreach ($module in $Modules) {
        if (!$files.Contains("$module.erl") -or !$files.Contains("$module.beam")) { throw $module }
        & "$installation/bin/erlc.exe" +debug_info +deterministic -o $out.FullName "$root/$Directory/$module.erl"
        if ($LASTEXITCODE) { throw $module }
        $leaf = Split-Path $module -Leaf
        Copy-Item "$out/$leaf.beam" "$root/$Directory/$module.beam"
        $files["$module.beam"] = (Get-FileHash "$out/$leaf.beam").Hash
    }
    [IO.File]::WriteAllText($path,($manifest | ConvertTo-Json -Depth 32).ReplaceLineEndings([string][char]10) + [char]10)
}
Push-Location $root
try {
    foreach ($script in Get-ChildItem 'tools/validate-*.ps1') {
        $text = [IO.File]::ReadAllText($script.FullName)
        $next = Update-ApplicationPaths $text
        if ($next -cne $text) { [IO.File]::WriteAllText($script.FullName,$next) }
    }
    foreach ($manifest in Get-ChildItem 'tests/Erlang.Otp.*/Fixtures/fixture.json') {
        $fixture = Get-Content $manifest -Raw | ConvertFrom-Json -AsHashtable
        $dir = $manifest.DirectoryName
        foreach ($name in $fixture.Files.Keys) {
            if ((Get-FileHash "$dir/$name").Hash -cne $fixture.Files[$name]) { throw "Input changed $dir/$name" }
        }
        $source = @(Get-ChildItem "$dir/*.erl")
        if ($source.Count -ne 1 -or !$fixture.Files.Contains($source[0].Name)) { throw $dir }
        $image = $source[0].BaseName + '.beam'
        if (!$fixture.Files.Contains($image)) { throw $image }
        $options = @('+debug_info','+deterministic')
        if ($fixture.CompilerOptions -and ($fixture.CompilerOptions -join ',') -cne 'debug_info,deterministic') { throw $dir }
        if ($fixture.Flags -and ($fixture.Flags -join ',') -cne '+debug_info,+deterministic') { throw $dir }
        foreach ($include in $fixture.CompilerIncludes) {
            $path = Resolve-OriginalFixturePath $include.Path
            $include.Sha256 = (Get-FileHash $path).Hash
            $options += @('-I',(Split-Path $path))
        }
        if ($fixture.CompilerBindings) {
            foreach ($binding in $fixture.CompilerBindings) { Confirm-CompilerBinding $binding }
            if ($fixture.Compiler) { $fixture.Compiler = "admitted official OTP$($profile.ReleaseVersion) erlc" }
        } else {
            Confirm-CompilerBinding $fixture.Compiler
        }
        $out = New-Item -ItemType Directory -Path "$Work/observer-build/$($manifest.Directory.Parent.Name)" -Force
        & "$installation/bin/erlc.exe" @options -o $out.FullName $source[0].FullName
        if ($LASTEXITCODE) { throw $image }
        Copy-Item "$out/$image" "$dir/$image"
        $fixture.Files[$image] = (Get-FileHash "$dir/$image").Hash
        $fixture.SourceCommit = $profile.SourceCommit
        if ($fixture.Release) { $fixture.Release = $profile.ReleaseTag }
        if ($fixture.ArchiveSha256) { $fixture.ArchiveSha256 = $profile.ArchiveSha256 }
        # Expected ETF values stay frozen until both executions agree.
        [IO.File]::WriteAllText($manifest.FullName,($fixture | ConvertTo-Json -Depth 32).ReplaceLineEndings([string][char]10))
        Write-Output $image
    }
    Update-RegexObservers 'tests/Erlang.Tests/Resources/RegexCaptures485' @('otp_capture485_matrix')
    Update-RegexObservers 'tools/Validation/Erlang.OtpCatalogValidation/fixtures' @('native-indexed/otp_native485_indexed','map-protocol/otp_native485_map_protocol')
} finally { Pop-Location }
