param(
    [Parameter(Mandatory)][string]$Installation,
    [Parameter(Mandatory)][string]$OtpRepository,
    [Parameter(Mandatory)][string]$Work
)
$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$root = (Resolve-Path "$project/../../..").Path
$scope = "$root/docs/validation/part-2593-compiler-passes/corpus"
$pin = (Get-Content "$root/reference-baseline.json" -Raw | ConvertFrom-Json).commit
$inputs = Get-Content "$scope/inputs.json" -Raw | ConvertFrom-Json -AsHashtable
$headers = (New-Item -ItemType Directory -Path "$Work/headers").FullName
$generated = (New-Item -ItemType Directory -Path "$Work/public-key").FullName
$paths = @($inputs.headers.Keys)
git -C $OtpRepository -c core.autocrlf=false -c core.eol=lf archive --format=tar "--output=$Work/headers.tar" $pin -- @paths
if ($LASTEXITCODE) { throw 'OTP source archive failed' }
tar -xf "$Work/headers.tar" -C $headers
if ($LASTEXITCODE) { throw 'Header extraction failed' }
foreach ($path in $paths) {
    if ((Get-FileHash -LiteralPath "$headers/$path").Hash -ne $inputs.headers[$path]) {
        throw "Unexpected OTP source $path"
    }
}

# Use the ordered prerequisites and ASN_FLAGS from the release recipe.
$recipe = (Get-Content "$project/Inputs/recipes/lib__public_key__asn1__Makefile.mk" -Raw) -replace '\\\r?\n',' '
$modules = [regex]::Match($recipe, '(?m)^ASN_MODULES\s*=\s*(.+)$').Groups[1].Value.Trim() -split '\s+'
$flags = [regex]::Match($recipe, '(?m)^ASN_FLAGS\s*=\s*(.+)$').Groups[1].Value.Trim() -split '\s+'
$schemas = @($modules | ForEach-Object { "$_.asn1" })
$source = (Get-Item "$Installation/lib/public_key-*/asn1").FullName
$driver = (Resolve-Path "$Installation/bin/erlc.exe").Path
$env:ERLC_USE_SERVER = 'false'
Push-Location $source
try {
    & $driver @flags -o $generated @schemas
    if ($LASTEXITCODE) { throw 'public_key schema generation failed' }
} finally { Pop-Location }
$wanted = @($inputs.publicKey.Keys | Where-Object { $_.EndsWith('.hrl') })
if (@(Get-ChildItem $generated -Filter '*.hrl').Count -ne $wanted.Count) { throw 'Header count changed' }
foreach ($name in $wanted) {
    if ((Get-FileHash -LiteralPath "$generated/$name").Hash -ne $inputs.publicKey[$name]) {
        throw "Unexpected generated header $name"
    }
}
"Verified $($paths.Count) OTP sources and $($wanted.Count) generated headers"
