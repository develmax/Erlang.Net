param([Parameter(Mandatory)][string]$Feed,
    [Parameter(Mandatory)][string]$Oracle,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("otp apps " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = (Resolve-Path $Feed).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "App tests $Work"
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    New-Item -ItemType Directory local,shop/src,shop/config,shop/priv/config,shop/ebin,price/src,price/include,price/priv/data,price/config | Out-Null
    $escaped = [Security.SecurityElement]::Escape($Feed)
    "<configuration><packageSources><clear/><add key='sdk' value='$escaped'/><add key='user' value='local'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><PackageId>Demo.Price</PackageId><Version>2.0.0</Version><ErlangBackend>Both</ErlangBackend></PropertyGroup></Project>' | Set-Content price/price.erlproj
    '-module(price). -export([value/0]). value() -> 40.' | Set-Content price/src/price.erl
    '-define(FEE, 2).' | Set-Content price/include/price.hrl
    '{application, pricing, [{vsn,"1.2.3"},{description,"Catalog"},{modules,[]},{applications,[kernel,stdlib]},{env,[{limit,7},{options,#{currency => usd}}]}]}.' | Set-Content price/src/pricing.app.src
    'price-data' | Set-Content price/priv/data/info.txt -NoNewline
    '[{pricing,[{mode,default},{limit,8}]}].' | Set-Content price/config/base.config
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Exe</OutputType><ErlangBackend>Both</ErlangBackend><ErlangApplicationName>shop</ErlangApplicationName><Version>3.0.0</Version></PropertyGroup><ItemGroup><ProjectReference Include="../price/price.erlproj"/></ItemGroup></Project>' | Set-Content shop/shop.erlproj
    '-module(shop). -include_lib("pricing/include/price.hrl"). -export([main/0]). main() -> price:value() + ?FEE.' | Set-Content shop/src/shop.erl
    '[{shop,[{tag,<<"sdk">>}]},{pricing,[{mode,customer}]}].' | Set-Content shop/config/sys.config
    'shop-data' | Set-Content shop/priv/info.txt -NoNewline
    'arbitrary' | Set-Content shop/priv/config/raw.config -NoNewline
    'opaque' | Set-Content shop/priv/sample.app -NoNewline
    'extra' | Set-Content shop/ebin/notes.txt -NoNewline
    '-module(check). -export([test/0]). test() -> {ok,8}=application:get_env(pricing,limit), {ok,customer}=application:get_env(pricing,mode), {ok,[price]}=application:get_key(pricing,modules), [_|_]=code:priv_dir(pricing), 42.' | Set-Content shop/src/check.erl
    dotnet publish shop/shop.erlproj -c Release -p:ErlangHost=Both -o out -v:q
    if ($LASTEXITCODE) { throw 'project publish' }
    Write-Host 'PASS local publish'
    function Test-Oracle([string]$root) {
        $test = 'ok=application:load(pricing),ok=application:load(shop),{ok,[price]}=application:get_key(pricing,modules),{ok,[kernel,stdlib,pricing]}=application:get_key(shop,applications),{ok,customer}=application:get_env(pricing,mode),{ok,8}=application:get_env(pricing,limit),{ok,#{currency:=usd}}=application:get_env(pricing,options),{ok,<<"sdk">>}=application:get_env(shop,tag),{ok,<<"price-data">>}=file:read_file(filename:join(code:priv_dir(pricing),"data/info.txt")),42=shop:main(),io:format("verified"),halt().'
        $result = & $Oracle +S 2 -noshell -pa "$root/lib/pricing-1.2.3/ebin" "$root/lib/shop-3.0.0/ebin" -config "$root/sys" -eval $test
        if ($LASTEXITCODE -or $result -ne 'verified') { throw "Oracle $result" }
        Write-Host "PASS ERTS $root metadata env priv and main"
    }
    Test-Oracle out/otp
    function Test-Host([string]$folder) {
        foreach ($backend in 'clr','beam') {
            $result = dotnet "$folder/shop.dll" "--erlang-backend=$backend"
            if ($LASTEXITCODE -or $result -ne '42') { throw "$folder $backend $result" }
            Write-Host "PASS $folder $backend -> 42"
        }
    }
    Test-Host out
    dotnet publish shop/shop.erlproj -c Release -p:ErlangEntryPoint=check:test/0 -o managed -v:q
    if ($LASTEXITCODE) { throw 'managed publish' }
    Test-Host managed
    $app = Get-Content shop/shop.erlproj -Raw
    $project = '<ProjectReference Include="../price/price.erlproj"/>'
    $package = '<PackageReference Include="Demo.Price" Version="[2.0.0]"/>'
    foreach ($layout in 'Unified','Split') {
        $dir = "$Work/feed-$layout"
        dotnet pack price/price.erlproj -c Release "-p:ErlangPackageLayout=$layout" -o $dir -v:q
        if ($LASTEXITCODE) { throw "Pack $layout" }
        $env:NUGET_PACKAGES = "$Work/cache-$layout"
        "<configuration><packageSources><clear/><add key='sdk' value='$escaped'/><add key='user' value='feed-$layout'/></packageSources></configuration>" | Set-Content NuGet.Config
        $app.Replace($project,$package) | Set-Content shop/shop.erlproj
        dotnet publish shop/shop.erlproj -c Release -p:ErlangHost=Both -o $layout -v:q
        if ($LASTEXITCODE) { throw "Publish $layout" }
        foreach ($item in 'otp/lib/pricing-1.2.3/ebin/pricing.app','otp/lib/shop-3.0.0/ebin/shop.app','lib/pricing-1.2.3/include/price.hrl','lib/shop-3.0.0/ebin/notes.txt','lib/shop-3.0.0/priv/config/raw.config','lib/shop-3.0.0/priv/sample.app','lib/pricing-1.2.3/priv/data/info.txt','sys.config','applications.json') {
            if ((Get-FileHash "out/$item").Hash -ne (Get-FileHash "$layout/$item").Hash) { throw "Different resource $item in $layout" }
        }
        Write-Host "PASS $layout resource parity"
        Test-Host $layout
        Test-Oracle "$layout/otp"
    }
    dotnet publish shop/shop.erlproj -c Release -p:ErlangHost=Otp -o export -v:q
    if ($LASTEXITCODE -or (Get-ChildItem export -Recurse -Filter *.dll)) { throw 'Wrong export' }
    Test-Oracle export
    foreach ($mode in 'Clr','Beam') {
        dotnet publish shop/shop.erlproj -c Release "-p:ErlangBackend=$mode" -p:ErlangEntryPoint=check:test/0 -o "only-$mode" -v:q
        if ($LASTEXITCODE) { throw "$mode publish" }
        $other = if ($mode -eq 'Clr') { 'Beam' } else { 'Clr' }
        if (Test-Path "only-$mode/Erlang.Runtime.$other.dll") { throw 'Extra engine' }
        $result = dotnet "only-$mode/shop.dll"
        if ($LASTEXITCODE -or $result -ne '42') { throw "Resource registration $mode $result" }
        Write-Host "PASS $mode only resource registration"
    }
    function Reject([string]$items,[string]$errorText) {
        $app.Replace('</ItemGroup>',"$items</ItemGroup>") | Set-Content shop/shop.erlproj
        $result = dotnet build shop/shop.erlproj -c Release -v:q 2>&1 | Out-String
        if (!$LASTEXITCODE -or !$result.Contains($errorText)) { throw "Expected $errorText $result" }
        Write-Host "PASS rejected $errorText"
    }
    Reject '<ErlangApplicationDependency Include="absent"/>' 'missing dependency shop -> absent'
    Reject '<ErlangApplicationDependency Include="pricing" Version="7.0"/>' 'version conflict shop -> pricing'
    Reject '<ErlangApplicationDependency Include="shop"/>' 'dependency cycle'
    Reject '<ErlangPriv Include="../price/priv/data/info.txt" LogicalPath="../escape"/>' 'unsafe resource path'
    Reject '<ErlangPriv Include="../price/priv/data/info.txt" LogicalPath="info.txt"/>' 'duplicate resource'
    '{application,other,[]}.' | Set-Content shop/src/shop.app.src
    Reject '' 'expected {application,shop'
    '{application,shop,[{vsn,"1"},{vsn,"2"}]}.' | Set-Content shop/src/shop.app.src
    Reject '' 'duplicate property vsn'
    '{application,shop,[{vsn,"3.1"},{mod,{shop,[]}},{included_applications,[]}]}.' | Set-Content shop/src/shop.app.src
    '[{shop,[{key,os:cmd("invalid")}]}].' | Set-Content shop/config/bad.config
    $app | Set-Content shop/shop.erlproj
    $result = dotnet build shop/shop.erlproj -c Release -v:q 2>&1 | Out-String
    if (!$LASTEXITCODE -or !$result.Contains('ERLSDK001')) { throw "Expected config error $result" }
    Write-Host 'PASS non-literal configuration rejected'
    '[{shop,[{flag,true}]}].' | Set-Content shop/config/bad.config
    New-Item -ItemType Directory mid/src | Out-Null
    '-module(mid). -export([value/0]). value() -> price:value().' | Set-Content mid/src/mid.erl
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><ErlangBackend>Both</ErlangBackend><ErlangApplicationName>middle</ErlangApplicationName></PropertyGroup><ItemGroup><ProjectReference Include="../price/price.erlproj"/><ErlangApplicationDependency Include="pricing" Version="1.2.3"/></ItemGroup></Project>' | Set-Content mid/mid.erlproj
    $app.Replace($project,'<ProjectReference Include="../mid/mid.erlproj"/><ErlangApplicationDependency Include="crypto" External="true"/><ErlangApplicationDependency Include="maybe_app" Optional="true"/>') | Set-Content shop/shop.erlproj
    dotnet publish shop/shop.erlproj -c Release -p:ErlangHost=Both -o chain -v:q
    if ($LASTEXITCODE) { throw 'chain' }
    $order = Get-Content chain/applications.json -Raw | ConvertFrom-Json
    if (($order.Name -join ',') -ne 'pricing,middle,shop' -or $order[2].Dependencies.Name -contains 'pricing' -or
        $order[2].Dependencies.Name -notcontains 'middle' -or $order[2].Version -ne '3.1' -or
        !(Test-Path chain/otp/lib/pricing-1.2.3/ebin/price.beam)) { throw 'wrong transitive app graph' }
    Write-Host 'PASS transitive local application graph and version'
    Test-Host chain
    $chain = Get-Content shop/shop.erlproj -Raw
    (Get-Content mid/mid.erlproj -Raw).Replace($project,$package) | Set-Content mid/mid.erlproj
    dotnet pack mid/mid.erlproj -c Release -p:ErlangPackageLayout=Unified -o feed-Split -v:q
    if ($LASTEXITCODE) { throw 'middle pack' }
    $chain.Replace('<ProjectReference Include="../mid/mid.erlproj"/>','<PackageReference Include="mid" Version="[1.0.0]"/>') | Set-Content shop/shop.erlproj
    dotnet publish shop/shop.erlproj -c Release -p:ErlangHost=Both -o indirect -v:q
    if ($LASTEXITCODE -or (Get-FileHash chain/applications.json).Hash -ne (Get-FileHash indirect/applications.json).Hash) { throw 'transitive package graph' }
    Test-Host indirect
    Write-Host 'PASS transitive package resource parity'
    dotnet pack price/price.erlproj -c Release -p:ErlangPackageLayout=Single -p:ErlangBackend=Clr -o feed-Single -v:q
    if ($LASTEXITCODE) { throw 'Single pack' }
    $env:NUGET_PACKAGES = "$Work/cache-Single"
    (Get-Content NuGet.Config -Raw).Replace('feed-Split','feed-Single') | Set-Content NuGet.Config
    $app.Replace($project,$package) | Set-Content shop/shop.erlproj
    dotnet publish shop/shop.erlproj -c Release -p:ErlangBackend=Clr -p:ErlangEntryPoint=check:test/0 -o single -v:q
    if ($LASTEXITCODE) { throw 'Single publish' }
    $result = dotnet single/shop.dll
    if ($LASTEXITCODE -or $result -ne '42') { throw "Single $result" }
    Write-Host 'PASS Single Clr app registration'
    New-Item -ItemType Directory pre/src,pre/ebin,pre/config -Force|Out-Null
    Copy-Item out/otp/lib/pricing-1.2.3/ebin/price.beam pre/ebin/
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Exe</OutputType><ErlangBackend>Beam</ErlangBackend><ErlangApplicationVersion>4.5.6</ErlangApplicationVersion></PropertyGroup><ItemGroup><ErlangPriv Include="../price/priv/data/info.txt"/></ItemGroup></Project>'|Set-Content pre/pre.erlproj
    '{application,pre,[{mod,[]},{vsn,"1"}]}.'|Set-Content pre/src/pre.app.src
    '-module(pre). -export([main/0]). main() -> price:value().'|Set-Content pre/src/pre.erl
    '[{pre,[{key,first}]}].'|Set-Content pre/config/a.config
    '[{pre,[{key,second}]}].'|Set-Content pre/config/z.config
    dotnet publish pre/pre.erlproj -c Release -p:ErlangHost=Otp -o bundle -v:q
    if($LASTEXITCODE){throw 'prebuilt'}
    & $oracle +S 2 -noshell -pa bundle/lib/pre-4.5.6/ebin -config bundle/sys -eval 'ok=application:load(pre),{ok,second}=application:get_env(pre,key),{ok,[pre,price]}=application:get_key(pre,modules),{ok,<<"price-data">>}=file:read_file(filename:join(code:priv_dir(pre),"info.txt")),40=pre:main(),halt().'
    if($LASTEXITCODE){throw 'erts'}
    Write-Host 'PASS exact version override, explicit private file, config order and prebuilt BEAM on ERTS'

}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
