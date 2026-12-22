param(
    [Parameter(Mandatory)][string]$Repo,
    [Parameter(Mandatory)][string]$Installation,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$recipe = "$Repo/tests/Erlang.Tests/Resources/DetsReopened/capture.erl"
if ((Get-FileHash $recipe).Hash -ne '1936C9AD588B8D7259CF269031C9F6DFA04B5ECB5AE82545BBA5FBB09D5F85B3') {
    throw 'Review changed DETS capture before execution'
}
$env:DETS_FIXTURE_OUTPUT = (New-Item -ItemType Directory $Output).FullName
Push-Location $env:DETS_FIXTURE_OUTPUT
try {
    & "$Installation/bin/erl.exe" +S 2 -noshell -eval (Get-Content $recipe -Raw)
    if ($LASTEXITCODE) { throw 'DETS capture failed' }
    $check = @'
lists:foreach(fun(Type) ->
    {ok,t} = dets:open_file(t,[{file,atom_to_list(Type)++".dets"},{type,Type},{access,read}]),
    [] = dets:lookup(t,1),
    true = lists:member({500,99},dets:lookup(t,500)),
    [{1200,1440000}] = dets:lookup(t,1200),
    ok = dets:close(t)
end,[set,bag,duplicate_bag]), halt().
'@
    & "$Installation/bin/erl.exe" +S 2 -noshell -eval $check
    if ($LASTEXITCODE) { throw 'DETS reopen failed' }
    Get-ChildItem -File -Filter *.dets | ForEach-Object {
        [ordered]@{file=$_.Name; bytes=$_.Length; sha256=(Get-FileHash $_.FullName).Hash}
    } | ConvertTo-Json | Set-Content 'dets.json'
} finally { Pop-Location }
