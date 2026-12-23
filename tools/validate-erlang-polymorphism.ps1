param(
    [Parameter(Mandatory)][string]$Feed,
    [string]$OtpRoot,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("erlang poly " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$Work = [IO.Path]::GetFullPath($Work)
if (Test-Path $Work) { throw 'Use an empty directory.' }
$old = $env:NUGET_PACKAGES
New-Item -Type Directory "$Work/local","$Work/producer/src","$Work/bridge/src","$Work/consumer/src","$Work/source/src" | Out-Null
Push-Location $Work
try {
    $env:NUGET_PACKAGES = "$Work/packages"
    "<configuration><packageSources><clear/><add key='test' value='local'/><add key='feed' value='$Feed'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    function Invoke-Poly([string]$Name, [string[]]$Options, [bool]$Success = $true) {
        dotnet @Options -m:1 -v:q *> "$Name.log"
        if (($LASTEXITCODE -eq 0) -ne $Success) {
            Get-Content "$Name.log" | Select-Object -First 10 | Out-Host
            throw "Unexpected exit code in $Name"
        }
    }
    function New-Fixture([string]$Name, [string]$Dependency) {
        $package = if ($Dependency) { "<ItemGroup><PackageReference Include='Poly.$Dependency' Version='1.0.0'/></ItemGroup>" }
        "<Project Sdk='Erlang.Net.Sdk/0.1.0'><PropertyGroup><OutputType>Library</OutputType><ErlangBackend>Beam</ErlangBackend><PackageId>Poly.$Name</PackageId><Version>1.0.0</Version></PropertyGroup>$package</Project>" | Set-Content "$Name/$Name.erlproj"
    }
    New-Fixture producer ''
    New-Fixture bridge producer
    New-Fixture source ''
    New-Fixture consumer bridge
    @'
-module(poly).
-export([id/1, unbox/1, dispatch/2, keep/1, wrap/2, project/2, add/1, atom_id/1]).
-export_type([box/1, pair/2]).
-export([ordered/2, bounded/1, field/1, read/1, byte/1, checked/1]).
-record(user,{id :: integer()}).
-type box(T) :: {box,T}.
-type pair(A,B) :: {A,box(B)}.
-spec id(T) -> T.
id(X) -> X.
-spec unbox(box(T)) -> T.
unbox({box,X}) -> X.
-spec dispatch(fun((A) -> B), A) -> B.
dispatch(F,X) -> F(X).
-spec keep(A) -> fun((integer()) -> A).
keep(X) -> fun(_) -> X end.
wrap(F,X) -> F(X).
-spec project(F, L) -> R when F :: fun((A) -> B), L :: [A], R :: [B].
project(F,L) -> lists:map(F,L).
add(X) when is_integer(X) -> X+1.
-spec atom_id(T) -> T when T :: atom().
atom_id(X) -> X.
ordered(A,B) when is_integer(A), is_integer(B), A < B -> A.
bounded(X) when is_integer(X), X >= -2, X < 5 -> X.
field(#{id:=X}) -> X.
-spec read(#user{}) -> integer().
read(#user{id=X}) -> X.
byte(<<X:8>>) -> X.
checked(X) -> bounded(X), ok.
'@ | Set-Content -NoNewline producer/src/poly.erl
    @'
-module(poly_bridge).
-export([forward/2, second/1]).
forward(F,X) -> poly:dispatch(F,X).
-spec second(poly:pair(A,B)) -> B when A :: term().
second({_,Box}) -> poly:unbox(Box).
'@ | Set-Content -NoNewline bridge/src/poly_bridge.erl
    $test = @'
-module(poly_client).
-export([check/0, good/0]).
check() ->
    {poly:add(poly:id(bad)),
     poly:add(poly:unbox({box,bad})),
     poly:add(poly_bridge:forward(fun(X) -> X end,bad)),
     poly:add(poly:wrap(fun(X) -> X end,bad)),
     poly:add(hd(poly:project(fun(X) -> X end,[bad]))),
     poly:add(poly_bridge:second({1,{box,bad}})),
     poly:add((poly:keep(bad))(1)),
     poly:dispatch(fun poly:add/1,bad),
     poly:atom_id(1),
     lists:map(fun poly:add/1,[bad]),
     lists:filter(fun(_) -> wrong end,[1])}.
good() ->
    {poly:id(1), poly:id(ok), poly:dispatch(fun poly:add/1,2),
     poly_bridge:forward(fun(X) -> {tag,X} end,3),
     poly:project(fun(X) -> X+1 end,[1,2]),
     lists:foldl(fun(X,A) -> X+A end,0,[1,2]),
     apply(poly,id,[ok])}.
'@
    $test | Set-Content -NoNewline source/src/poly_client.erl
    $test | Set-Content -NoNewline consumer/src/poly_client.erl
    $values = @'
-module(value_client).
-export([check/0,good/0]).
check() ->
    {poly:ordered(5,3),
     poly:bounded(-3),
     poly:checked(7),
     poly:field(#{}),
     poly:add(poly:field(#{id=>bad})),
     poly:read({user,bad}),
     poly:byte(<<0,1>>),
     256 = poly:byte(<<1>>),
     maps:get(missing,#{id=>1}),
     <<bad:8>>,
     4 div (2-2)}.
good() ->
    {poly:ordered(3,5),poly:bounded(-2),poly:checked(4),
     poly:field(#{id=>7}),poly:read({user,2}),poly:byte(<<255>>)}.
'@
    $values | Set-Content -NoNewline source/src/value_client.erl
    $values | Set-Content -NoNewline consumer/src/value_client.erl
    Copy-Item producer/src/*.erl,bridge/src/*.erl source/src
    Invoke-Poly producer @('pack','producer/producer.erlproj','-o','local')
    Invoke-Poly bridge @('pack','bridge/bridge.erlproj','-o','local')
    foreach ($path in Get-ChildItem local/*.nupkg) {
        $zip = [IO.Compression.ZipFile]::OpenRead($path.FullName)
        try {
            if ($zip.Entries | Where-Object FullName -Match '\.(erl|hrl)$') { throw 'Unexpected source in package' }
            $reader = [IO.StreamReader]::new($zip.GetEntry('erlang/net10.0/analysis.v3.json').Open())
            try { $json = $reader.ReadToEnd() } finally { $reader.Dispose() }
            if (!$json.Contains('"param"') -or !$json.Contains('"invoke"')) { throw "Missing type relations $path" }
        } finally { $zip.Dispose() }
    }
    'PASS v3 producer and bridge export type variables and symbolic callback results without source'
    foreach ($name in 'source','consumer') {
        Invoke-Poly $name @('build',"$name/$name.erlproj")
        $run = (Get-Content "$name/obj/Debug/net10.0/erlang/analysis.sarif" -Raw | ConvertFrom-Json).runs[0]
        $valuesFound = @($run.results | Where-Object { $_.locations[0].physicalLocation.artifactLocation.uri -match '/value_client.erl$' })
        $valueCodes = ($valuesFound | ForEach-Object { "$($_.ruleId)@$($_.locations[0].physicalLocation.region.startLine)" }) -join ','
        if ($valueCodes -ne 'ERL1006@4,ERL1006@5,ERL1006@6,ERL1006@7,ERL1006@8,ERL1002@9,ERL1006@10,ERL1007@11,ERL1015@12,ERL1017@13,ERL1008@14') { throw "$name constraints $valueCodes" }
        $messages = ($valuesFound.message.text -join '|')
        if ($name -eq 'source') { $expectedMessages = $messages }
        elseif ($messages -ne $expectedMessages) { throw 'Package changed value diagnostic messages' }
        "PASS $name preserves eleven value diagnostics and accepts valid record, map, range, relation and binary calls"
        $actual = ($run.results | Where-Object { $_.locations[0].physicalLocation.artifactLocation.uri -notmatch '/value_client.erl$' } | ForEach-Object { "$($_.ruleId)@$($_.locations[0].physicalLocation.region.startLine)" }) -join ','
        if ($actual -ne 'ERL1006@4,ERL1006@5,ERL1006@6,ERL1006@7,ERL1006@8,ERL1006@9,ERL1006@10,ERL1002@11,ERL1002@12,ERL1013@13,ERL1014@14') { throw "$name findings $actual" }
        if ($name -eq 'consumer' -and $run.properties.packages.Count -ne 2) { throw 'Expected both packages' }
        "PASS $name matches all eleven diagnostics and accepts good/0"
    }
    Invoke-Poly strict @('msbuild','consumer/consumer.erlproj','-t:AnalyzeErlang','-p:ErlangAnalysis=Error') $false
    if (!(Select-String 'error ERL1015' strict.log)) { throw 'No strict value diagnostic' }
    if (!(Select-String 'error ERL1014' strict.log)) { throw 'No strict callback diagnostic' }
    'PASS strict cache replay preserves callback diagnostics'
    if ($OtpRoot) {
        New-Item -Type Directory oracle | Out-Null
        & "$OtpRoot/bin/erlc.exe" +debug_info -o oracle @((Get-ChildItem source/src/*.erl).FullName) *> oracle/compile.log
        if ($LASTEXITCODE) { throw 'Oracle compile failed' }
        & "$OtpRoot/bin/erl.exe" -noshell -pa oracle -eval '{1,ok,3,{tag,3},[2,3],3,ok}=poly_client:good(),{3,-2,ok,7,2,255}=value_client:good(),halt().' *> oracle/run.log
        if ($LASTEXITCODE) { throw 'Oracle run failed' }
        'PASS OTP 29.2.1 executes the valid polymorphic chain'
        # Evaluate each negative expression separately so the first exception cannot mask later cases.
        $oracle = @'
Check = fun(F) -> try {returned,F()} catch error:Why -> Why end end,
[function_clause,function_clause,function_clause,function_clause,function_clause,
 {returned,bad},function_clause,{badmatch,1},{badkey,missing},badarg,badarith] =
 [Check(F) || F <- [
     fun() -> poly:ordered(5,3) end,
     fun() -> poly:bounded(-3) end,
     fun() -> poly:checked(7) end,
     fun() -> poly:field(#{}) end,
     fun() -> poly:add(poly:field(#{id=>bad})) end,
     fun() -> poly:read({user,bad}) end,
     fun() -> poly:byte(<<0,1>>) end,
     fun() -> 256 = poly:byte(<<1>>) end,
     fun() -> maps:get(missing,#{id=>1}) end,
     fun() -> <<bad:8>> end,
     fun() -> 4 div (2-2) end]],
halt().
'@
        & "$OtpRoot/bin/erl.exe" -noshell -pa oracle -eval $oracle *> oracle/errors.log
        if ($LASTEXITCODE) { throw 'OTP value comparison failed' }
        'PASS OTP confirms ten runtime errors and one record contract violation that returns bad'
    }
}
finally {
    Pop-Location
    $env:NUGET_PACKAGES = $old
}
