param([Parameter(Mandatory)][string]$Feed,
    [Parameter(Mandatory)][string]$Oracle,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("otp lifecycle " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory $Work | Out-Null
Write-Host "Lifecycle $Work"
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = Join-Path $Work 'cache'
    New-Item -ItemType Directory dep/src,shop/src | Out-Null
    "<configuration><packageSources><clear/><add key='sdk' value='$Feed'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><ErlangBackend>Both</ErlangBackend></PropertyGroup></Project>' | Set-Content dep/dep.erlproj
    '{application,dep,[{vsn,"1"},{mod,{dep,[base]}},{env,[{fee,2}]}]}.' | Set-Content dep/src/dep.app.src
    $app = '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Exe</OutputType><ErlangBackend>Both</ErlangBackend></PropertyGroup><ItemGroup><ProjectReference Include="../dep/dep.erlproj"/></ItemGroup></Project>'
    $app | Set-Content shop/shop.erlproj
    $spec = '{application,shop,[{vsn,"2"},{mod,{shop,[store]}},{applications,[kernel,stdlib,dep,not_here]},{optional_applications,[not_here]},{start_phases,[{ready,[phase_arg]}]}]}.'
    $spec | Set-Content shop/src/shop.app.src
    @"
-module(dep).
-export([start/2,prep_stop/1,stop/1,loop/0]).
start(normal,[base]) ->
    {ok,2} = application:get_env(dep,fee),
    {ok,2} = application:get_env(fee),
    {ok,dep} = application:get_application(),
    notify(dep_start),
    {ok,spawn_link(dep,loop,[]),dep_state}.
loop() -> receive finish -> ok end.
prep_stop(dep_state) -> notify(dep_prep), prepared.
stop(prepared) -> notify(dep_stop), ok.
notify(X) -> case whereis(probe) of undefined -> ok; P -> P ! X end.
"@ | Set-Content dep/src/dep.erl
    @"
-module(shop).
-export([start/2,start_phase/3,prep_stop/1,stop/1,main/0,auto/0,rollback/0,parallel/0]).
start(normal,[store]) ->
    {ok,_} = application:get_supervisor(dep),
    notify(shop_start),
    {ok,spawn_link(dep,loop,[]),store_state};
start(normal,[fail]) -> {error,failed}.
start_phase(ready,normal,[phase_arg]) -> notify(phase), ok.
prep_stop(store_state) -> notify(shop_prep), final_state.
stop(final_state) -> notify(shop_stop), ok.
notify(X) -> case whereis(probe) of undefined -> ok; P -> P ! X end.
expect(X) -> receive X -> ok after 2000 -> exit({missing,X}) end.
auto() -> {ok,[]} = application:ensure_all_started(shop), {ok,_} = application:get_supervisor(shop), 42.
parallel() ->
    {ok,[dep,shop]} = application:ensure_all_started([shop,dep],temporary,concurrent),
    {ok,[]} = application:ensure_all_started(shop,temporary,concurrent),
    ok = application:stop(shop), ok = application:stop(dep), 42.
rollback() ->
    true = register(probe,self()),
    {error,{shop,{failed,{shop,start,[normal,[fail]]}}}} = application:ensure_all_started(shop),
    ok = expect(dep_start), ok = expect(dep_prep), ok = expect(dep_stop),
    {error,{not_started,dep}} = application:stop(dep),
    ok = application:start(dep),
    {error,{shop,{failed,_}}} = application:ensure_all_started(shop,temporary,concurrent),
    {ok,_} = application:get_supervisor(dep),
    ok = application:stop(dep), 42.
main() ->
    true = register(probe,self()),
    {error,{not_started,dep}} = application:start(shop),
    {ok,[dep,shop]} = application:ensure_all_started(shop),
    ok = expect(dep_start), ok = expect(shop_start), ok = expect(phase),
    {error,{already_started,shop}} = application:start(shop),
    ok = application:ensure_started(shop),
    {ok,[]} = application:ensure_all_started(shop),
    {ok,Pid} = application:get_supervisor(shop),
    true = is_process_alive(Pid),
    ok = application:stop(shop),
    ok = expect(shop_prep), ok = expect(shop_stop),
    false = is_process_alive(Pid),
    {error,{not_started,shop}} = application:stop(shop),
    ok = application:unload(shop),
    ok = application:start(shop,temporary),
    ok = expect(shop_start), ok = expect(phase),
    ok = application:stop(shop), ok = expect(shop_prep), ok = expect(shop_stop),
    ok = application:stop(dep), ok = expect(dep_prep), ok = expect(dep_stop),
    42.
"@ | Set-Content shop/src/shop.erl
    function Publish([string]$dir,[string[]]$settings) {
        dotnet publish shop/shop.erlproj -c Release -o $dir -v:q @settings
        if ($LASTEXITCODE) { throw "Publish $dir" }
    }
    function Check([string]$dir,[string]$backend) {
        $result = dotnet "$dir/shop.dll" "--erlang-backend=$backend"
        if ($LASTEXITCODE -or "$result" -ne '42') { throw "$dir/$backend $result" }
        Write-Host "PASS $dir/$backend -> 42"
    }
    Publish normal @('-p:ErlangHost=Both')
    Check normal clr
    Check normal beam
    function Reference([string]$dir,[string]$entry) {
        $result = & $Oracle +S 2 -noshell -pa "$dir/otp/lib/dep-1/ebin" "$dir/otp/lib/shop-2/ebin" -eval "logger:set_primary_config(level,emergency),42=shop:$entry(),io:format(`"verified`"),halt()."
        if ($LASTEXITCODE -or "$result" -ne 'verified') { throw "ERTS $dir $result" }
        Write-Host "PASS ERTS $dir/$entry -> 42"
    }
    Reference normal main
    Publish parallel @('-p:ErlangEntryPoint=shop:parallel/0')
    Check parallel clr
    Check parallel beam
    Reference normal parallel
    Publish auto @('-p:ErlangEntryPoint=shop:auto/0','-p:ErlangStartApplication=true')
    Check auto clr
    Check auto beam
    foreach ($mode in 'Clr','Beam') {
        Publish $mode @("-p:ErlangBackend=$mode")
        $other = if ($mode -eq 'Clr') {'Beam'} else {'Clr'}
        if (Test-Path "$mode/Erlang.Runtime.$other.dll") { throw "Extra engine $mode" }
        Check $mode ($mode.ToLowerInvariant())
    }
    $app.Replace('</ItemGroup>','<ErlangModuleOverride Include="dep" Backend="Beam"/></ItemGroup>') | Set-Content shop/shop.erlproj
    Publish mixed @()
    Check mixed clr
    $app | Set-Content shop/shop.erlproj
    $spec.Replace('[store]','[fail]') | Set-Content shop/src/shop.app.src
    Publish rollback @('-p:ErlangEntryPoint=shop:rollback/0','-p:ErlangHost=Both')
    Check rollback clr
    Check rollback beam
    Reference rollback rollback
    $spec | Set-Content shop/src/shop.app.src
    @"
-module(shop).
-export([start/2,start_phase/3,prep_stop/1,stop/1,run/0]).
start(normal,[store]) ->
    {ok,_} = application:get_supervisor(dep),
    {ok,spawn_link(shop,run,[]),live}.
run() -> receive finish -> ok after 150 -> ok end.
start_phase(ready,normal,[phase_arg]) -> ok.
prep_stop(live) -> done.
stop(done) -> io:format("stopped~n",[]), ok.
"@ | Set-Content shop/src/shop.erl
    Publish service @('-p:ErlangStartApplication=true')
    foreach ($mode in 'clr','beam') {
        $result = dotnet service/shop.dll "--erlang-backend=$mode"
        if ($LASTEXITCODE -or "$result" -ne 'stopped') { throw "service/$mode $result" }
        Write-Host "PASS service/$mode without main"
    }
    (Get-Content dep/src/dep.erl -Raw).Replace('notify(dep_stop), ok','io:format("dep-stop~n",[]), ok') | Set-Content dep/src/dep.erl
    @"
-module(shop).
-export([main/1,start/2,start_phase/3,stop/1,loop/0]).
start(normal,[store]) -> {ok,spawn_link(shop,loop,[]),store};
start(normal,[left]) ->
    true = register(left_wait,self()),
    receive release -> ok after 3000 -> exit(serialized) end,
    {ok,spawn_link(shop,loop,[]),test};
start(normal,[right]) ->
    wait_left(300),
    {ok,spawn_link(shop,loop,[]),test}.
wait_left(0) -> exit(no_left);
wait_left(N) ->
    case whereis(left_wait) of
        undefined -> receive after 10 -> wait_left(N-1) end;
        P -> P ! release
    end.
loop() -> receive finish -> ok; crash -> exit(failed) end.
start_phase(ready,normal,[phase_arg]) -> ok.
stop(store) -> io:format("shop-stop~n",[]);
stop(test) -> ok.
main(["parallel"]) ->
    ok = application:load({application,left,[{mod,{shop,[left]}}]}),
    ok = application:load({application,right,[{mod,{shop,[right]}}]}),
    {ok,[_,_]} = application:ensure_all_started([left,right],temporary,concurrent),
    42;
main(["reverse"]) ->
    {ok,[dep,shop]} = application:ensure_all_started(shop),
    {ok,shop} = application:get_application(shop),
    ok;
main([Mode]) ->
    ok = application:start(dep),
    Type = case Mode of
        "permanent" -> permanent;
        "temporary" -> temporary;
        _ -> transient
    end,
    ok = application:start(shop,Type),
    {ok,P} = application:get_supervisor(shop),
    case Mode of
        "crash" -> P ! crash;
        "temporary" -> P ! crash;
        _ -> P ! finish
    end,
    await_stop(500).
await_stop(0) -> exit(stop_timeout);
await_stop(N) ->
    case application:get_supervisor(shop) of
        undefined -> ok;
        {ok,_} -> receive after 20 -> await_stop(N-1) end
    end.
"@ | Set-Content shop/src/shop.erl
    Publish policy @('-p:ErlangHost=Both')
    foreach ($mode in 'clr','beam') {
        foreach ($case in 'parallel','reverse','temporary','transient','permanent','crash') {
            $output = dotnet policy/shop.dll "--erlang-backend=$mode" $case 2>&1
            $status = $LASTEXITCODE
            $lines = $output -join ','
            $expected = if ($case -eq 'parallel') { '42' } else { 'shop-stop,dep-stop' }
            if ($case -in 'permanent','crash') {
                $reason = if ($case -eq 'permanent') { 'normal' } else { 'failed' }
                if ($status -ne 1 -or !$lines.Contains("{shop,$reason}") -or !$lines.Contains('dep-stop')) { throw "$case/$mode $status $lines" }
            } elseif ($status -ne 0 -or $lines -ne $expected) { throw "$case/$mode $status $lines" }
            Write-Host "PASS $case/$mode exit $status"
        }
    }
    $result = & $Oracle +S 2 -noshell -pa policy/otp/lib/dep-1/ebin policy/otp/lib/shop-2/ebin -eval 'logger:set_primary_config(level,emergency),42=shop:main(["parallel"]),io:format("verified"),halt().'
    if ($LASTEXITCODE -or "$result" -ne 'verified') { throw "ERTS parallel $result" }
    Write-Host 'PASS ERTS parallel rendezvous'
    '{application,shop,[{vsn,"2"},{included_applications,[dep]}]}.' | Set-Content shop/src/shop.app.src
    @"
-module(shop).
-export([main/0]).
has(_,[]) -> false;
has(A,[{A,_,_}|_]) -> true;
has(A,[_|T]) -> has(A,T).
main() ->
    {ok,[shop]} = application:ensure_all_started(shop),
    true = has(shop,application:which_applications()),
    false = has(dep,application:which_applications()),
    true = has(dep,application:loaded_applications()),
    undefined = application:get_supervisor(shop),
    ok = application:stop(shop),
    false = has(shop,application:which_applications()),
    42.
"@ | Set-Content shop/src/shop.erl
    Publish included @('-p:ErlangHost=Both')
    Check included clr
    Check included beam
    Reference included main
    @"
-module(shop).
-export([main/0,start/2,start_phase/3,stop/1,loop/0]).
start(normal,bad) -> invalid;
start(normal,phase) -> {ok,spawn_link(shop,loop,[])}.
loop() -> receive finish -> ok end.
start_phase(blocked,normal,[]) -> {error,denied}.
stop([]) -> ok.
main() ->
    ok = application:load({application,rejected,[{mod,{shop,bad}}]}),
    {error,{invalid_restart_type,unknown}} = application:start(rejected,unknown),
    {error,{bad_return,{{shop,start,[normal,bad]},invalid}}} = application:start(rejected),
    ok = application:load({application,phased,[{mod,{shop,phase}},{start_phases,[{blocked,[]}]}]}),
    {error,{denied,{shop,start_phase,[blocked,normal,[]]}}} = application:start(phased),
    {error,{not_started,phased}} = application:stop(phased),
    42.
"@ | Set-Content shop/src/shop.erl
    Publish failures @('-p:ErlangHost=Both')
    Check failures clr
    Check failures beam
    Reference failures main

}
finally {
    $env:NUGET_PACKAGES = $previous
    Pop-Location
}
