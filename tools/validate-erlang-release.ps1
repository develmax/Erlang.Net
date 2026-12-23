param([Parameter(Mandatory)][string]$Feed,
    [Parameter(Mandatory)][string]$OtpRoot,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("otp release " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$OtpRoot = (Resolve-Path $OtpRoot).Path
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "Release $Work"
$previous = $env:NUGET_PACKAGES
$originalPath = $env:PATH
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    New-Item -ItemType Directory lib/src,lib/priv,app/src,app/config | Out-Null
    "<configuration><packageSources><clear/><add key='sdk' value='$Feed'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><ErlangApplicationName>prices</ErlangApplicationName><ErlangBackend>Both</ErlangBackend></PropertyGroup></Project>' | Set-Content lib/lib.erlproj
    '-module(cost). -export([price/0]). price() -> 40.' | Set-Content lib/src/cost.erl
    'catalog' | Set-Content lib/priv/data -NoNewline
    $app = '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Exe</OutputType><ErlangOtpRelease>true</ErlangOtpRelease></PropertyGroup><ItemGroup><ProjectReference Include="../lib/lib.erlproj"/><ErlangApplicationDependency Include="crypto" External="true"/></ItemGroup></Project>'
    $app | Set-Content app/app.erlproj
    '{application,shop,[{vsn,"1.5.0"},{mod,{shop,[]}},{env,[{fee,1}]}]}.' | Set-Content app/src/shop.app.src
    '[{shop,[{fee,2}]}].' | Set-Content app/config/sys.config
    '+S 2' | Set-Content app/vm.args
    @"
-module(shop).
-export([start/2,stop/1,loop/0,check/0]).
start(normal,[]) -> {ok,spawn_link(shop,loop,[])}.
loop() -> receive finish -> ok end.
stop([]) -> ok.
check() ->
    {ok,_} = application:get_supervisor(shop),
    {ok,Fee} = application:get_env(shop,fee),
    42 = cost:price() + Fee,
    {ok,<<"catalog">>} = file:read_file(filename:join(code:priv_dir(prices),"data")),
    true = lists:keymember(crypto,1,application:which_applications()),
    2 = erlang:system_info(schedulers),
    erlang:display(init:script_id()),
    erlang:display(code:root_dir()),
    erlang:display(code:which(shop)),
    halt().
"@ | Set-Content app/src/shop.erl

    function Publish([string]$dir,[string[]]$settings) {
        dotnet publish app/app.erlproj -c Release -o $dir -v:q "-p:ErlangOtpRoot=$OtpRoot" @settings
        if ($LASTEXITCODE) { throw "Publish $dir" }
    }
    function Launch([string]$dir,[string]$name,[string]$version,[bool]$embedded) {
        $root = (Resolve-Path $dir).Path.Replace('\','/')
        $launcher = if ($IsWindows) { "$root/bin/$name.cmd" } else { "$root/bin/$name" }
        $env:PATH = if (!$embedded) { "$OtpRoot/bin" + [IO.Path]::PathSeparator + $originalPath }
            elseif ($IsWindows) { "$env:SystemRoot\System32" } else { '/bin:/usr/bin' }
        try {
            $output = & $launcher -s shop check 2>&1
            $status = $LASTEXITCODE
        } finally { $env:PATH = $originalPath }
        $lines = $output -join ' '
        if ($status -or !$lines.Contains(('{"' + $name + '","' + $version + '"}')) -or
            !$lines.Contains("$root/lib/shop-1.5.0/ebin/shop.beam",[StringComparison]::OrdinalIgnoreCase) -or
            ($embedded -and !$lines.Contains(('"' + $root + '"'),[StringComparison]::OrdinalIgnoreCase))) {
            throw "Launch $dir $status $lines"
        }
        Write-Host "PASS $dir $name-$version callback, dependency, priv, config, vm.args and root"
    }
    Publish out @('-p:ErlangReleaseArchive=true')
    $version = 'out/releases/1.5.0'
    foreach ($file in 'shop.rel','shop.script','shop.boot','sys.config','vm.args') {
        if (!(Test-Path "$version/$file")) { throw "Missing $file" }
    }
    if (!(Test-Path out/releases/RELEASES) -or !(Test-Path out/releases/start_erl.data) -or
        (Test-Path out/app.dll) -or (Get-ChildItem out -Recurse -Filter 'Erlang.*.dll') -or
        (Get-ChildItem out -Recurse -Filter 'erlc*')) { throw 'Release file set' }
    if ((Get-Content "$version/shop.script" -Raw).Contains($Work)) { throw 'Non-portable boot paths' }
    Write-Host 'PASS release metadata and runtime file set'
    Launch out shop 1.5.0 $true
    New-Item -ItemType Directory 'moved release' | Out-Null
    tar -xzf out/shop-1.5.0.tar.gz -C 'moved release'
    if ($LASTEXITCODE) { throw 'Archive' }
    Launch 'moved release' shop 1.5.0 $true
    Publish again @('-p:ErlangReleaseArchive=true')
    foreach ($part in 'releases/1.5.0/shop.rel','releases/1.5.0/shop.boot','releases/1.5.0/shop.script','shop-1.5.0.tar.gz') {
        if ((Get-FileHash "out/$part").Hash -ne (Get-FileHash "again/$part").Hash) { throw "Changed $part" }
    }
    Write-Host 'PASS repeat publication has identical release files and archive'
    Publish dual @('-p:ErlangHost=Both','-p:ErlangBackend=Both','-p:ErlangStartApplication=true','-p:ErlangIncludeErts=false','-p:ErlangReleaseName=market','-p:ErlangReleaseVersion=3.0')
    if (!(Test-Path dual/app.dll) -or (Get-ChildItem dual/otp -Filter 'erts-*') -or (Test-Path dual/otp/bin/erl.exe)) { throw 'Dual output' }
    Launch dual/otp market 3.0 $false
    function Reject([string]$expected,[string[]]$settings) {
        $result = dotnet publish app/app.erlproj -c Release -o invalid -v:q "-p:ErlangOtpRoot=$OtpRoot" @settings 2>&1 | Out-String
        if (!$LASTEXITCODE -or !$result.Contains($expected)) { throw "Expected $expected, got $result" }
        Write-Host "PASS rejected $expected"
    }
    Reject 'ErlangOtpRelease requires ErlangHost' @('-p:ErlangHost=DotNet','-p:ErlangStartApplication=true')
    Reject 'invalid version' @('-p:ErlangReleaseVersion=../escape')
    Reject 'missing release input' @('-p:ErlangVmArgsFile=missing.args')
    $app.Replace('Include="crypto"','Include="absent_otp_package"') | Set-Content app/app.erlproj
    Reject 'expected one installed OTP application absent_otp_package' @()
    $app.Replace('Include="crypto"','Include="crypto" Version="0"') | Set-Content app/app.erlproj
    Reject 'version conflict shop -> crypto' @()
    $app | Set-Content app/app.erlproj
    dotnet pack lib/lib.erlproj -c Release -o packages -p:ErlangPackageLayout=Unified -v:q
    if ($LASTEXITCODE) { throw 'pack library' }
    (Get-Content NuGet.Config -Raw).Replace('</packageSources>',"<add key='user' value='packages'/></packageSources>") | Set-Content NuGet.Config
    $app.Replace('<ProjectReference Include="../lib/lib.erlproj"/>','<PackageReference Include="lib" Version="[1.0.0]"/>') | Set-Content app/app.erlproj
    Publish nuget @()
    Launch nuget shop 1.5.0 $true
    New-Item -ItemType Directory loose/src | Out-Null
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><ErlangBackend>Beam</ErlangBackend></PropertyGroup></Project>' | Set-Content loose/loose.erlproj
    '-module(loose). -export([value/0]). value() -> 17.' | Set-Content loose/src/loose.erl
    $app.Replace('</ItemGroup>','<ProjectReference Include="../loose/loose.erlproj"/></ItemGroup>') | Set-Content app/app.erlproj
    (Get-Content app/src/shop.erl -Raw).Replace('42 = cost:price()', '17 = loose:value(), 42 = cost:price()') | Set-Content app/src/shop.erl
    Publish plain @()
    Launch plain shop 1.5.0 $true

}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
