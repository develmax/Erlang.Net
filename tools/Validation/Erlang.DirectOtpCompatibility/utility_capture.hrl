%% Runtime-tools, compiler environment and the ASN.1 allocator use separate
%% process dictionaries. Keep all calls for each module in their source order.
utility_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"CompilerModules">> := All} = json:decode(Plan),
    Selected = [<<"asn1ct_name">>,<<"rec_env">>,<<"versions">>],
    Rows = [Row || #{<<"Input">> := #{<<"Module">> := M}} = Row <- All, lists:member(M,Selected)],
    3 = length(Rows),
    Suite = filename:join(Output,"versions_SUITE.erl"),
    <<"BE79FE77163421293104AB83F045F0F1988A4D117BC1999CD726634A34C295F2">> = Source =
        hash(read(Output,"versions_SUITE.erl")),
    Data = read(Output,"otp_versions.table"),
    <<"B0B0646089B2AA34479DFE359BE31E1C5C116D48ECAAC62E5B414EC518B620C5">> = Table = hash(Data),
    {ok,versions_SUITE,Binary,Warnings} =
        compile:file(Suite,[binary,deterministic,return_errors,return_warnings]),
    {module,versions_SUITE} = code:load_binary(versions_SUITE,Suite,Binary),
    [check_misc,compare,branch_base,branch,doctests] = versions_SUITE:all(),
    {module,versions} = code:ensure_loaded(versions),
    Observed = [{Name,trace_public_calls(versions_SUITE,versions,8,Name)} ||
                   Name <- [compare,branch_base,branch]],
    Versions = lists:usort([V || Entry <- binary:split(Data,<<" ">>,[global,trim]),
                                 [_,V] <- [binary:split(Entry,<<"-">>)]]),
    TableInputs = [{string_to_list,[V]} || V <- Versions],
    SuiteInputs = lists:append([Calls || {_,Calls} <- Observed]),
    Generate = fun(versions) -> library_calls(versions,SuiteInputs ++ TableInputs ++ utility_versions());
                  (rec_env) -> utility_environments();
                  (asn1ct_name) -> utility_names()
               end,
    Captures = [library_process(Root,Row,Generate) || Row <- Rows],
    31 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Calls || {_,_,Calls} <- Captures]),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    Bytes = term_to_binary(Captures,[deterministic,{minor_version,2}]),
    ok = file:write_file(filename:join(Output,"utilities.etf"),Bytes),
    Details = #{suiteSourceSha256 => Source,suiteImageSha256 => hash(Binary),captureSha256 => hash(Bytes),
                warnings => lists:sum([length(Items) || {_,Items} <- Warnings]),
                cases => [#{name => Name,calls => length(T)} || {Name,T} <- Observed],
                tableSha256 => Table,tableVersions => length(Versions),
                suiteCalls => length(SuiteInputs),total => length(Cases),errors => Errors},
    ok = file:write_file(filename:join(Output,"utilities.json"),
                         [string:trim(iolist_to_binary(json:format(Details))),"\n"]),
    io:format("~p calls, ~p errors, ~p versions~n",[length(Cases),Errors,length(Versions)]).

utility_names() ->
    %% A reply after every cast is a per-sender ordering barrier.
    Queries = fun(V) -> [{F,[V]} || F <- [curr,prev,next,all]] end,
    Sequence = fun(V) ->
        Queries(V) ++ lists:append([[{new,[V]}|Queries(V)] || _ <- lists:seq(1,12)])
    end,
    Instructions = [{start,[]}] ++ lists:append([Sequence(V) || V <- [foo,'Rec',tmp,'å']]) ++
        [{clear,[]}] ++ Queries(foo) ++ [{new,[foo]},{curr,[foo]},{start,[]}] ++ Queries(foo) ++
        [{new,[bar]},{new,[bar]},{curr,[bar]},{curr,[foo]},{new,[foo]},{all,[foo]},{prev,[bar]}],
    Result = library_calls(asn1ct_name,Instructions),
    true = is_process_alive(get(asn1ct_name)),
    Result.

utility_versions() ->
    Big = 1 bsl 110,
    Values = [<<"0">>,<<"0.">>,<<"0.0">>,<<"0.0.0">>,<<"0.0.0.">>,<<"1.0.0.2">>,
              <<"3.2.1">>,<<"3.2.1.0">>,<<"3.2.1.0.">>,<<"3.2.1.0.1">>,<<"01.2">>,
              <<"1.02">>,<<"1.00.0.0.1">>,<<"1.-2">>,<<"1.+2">>,<<"-0.2">>,<<" 1.2">>,
              <<"1.-0">>,<<"1.2-rc0">>,<<"1.2.">>,<<"2.3.0.1.2.3">>,<<>>,<<1:1>>,
              <<16#ff,46,48>>,<<48,16#80>>,<<"0.0",16#301/utf8>>,<<"2.0\r\n">>,
              <<"1..2">>,<<".2">>,<<".">>,<<"..">>,<<"18446744073709551616.1">>],
    Text = Values ++ [binary_to_list(B) || B <- Values,is_binary(B)] ++
           [[<<"1">>,".",<<"2">>],[$1,$.|<<"2">>],[$1|tail],[$0,16#d800,$.,$1],bad,#{},Big],
    Components = [[0,0],[0,1],[1,0],[1,2,3],[1,2,0,3],[1,2,3,0],[Big,Big,1,2,3],
                  [-1,2],[3,-2],[1,2,-1],[2,1,3,4,-1],[1,2.0],[0.0,1],[1,a],[ok,1],
                  [1,1,2|bad],[0,0|bad],[0],[],bad,#{},<<"1.2">>],
    [{F,[X]} || F <- [branch,branch_base,check,string_to_list],X <- Text] ++
    [{F,[X]} || F <- [list_check,list_to_string],X <- Components] ++
    [{compare,[X,Y]} || X <- Values,Y <- Values] ++
    [{list_compare,[X,Y]} || X <- Components,Y <- Components].

utility_environments() ->
    Empty = rec_env:empty(),
    Base = rec_env:bind_list([a,b,c],[1,2,3],Empty),
    Big = 1 bsl 112,
    Values = [{},[],[],bad,-1,[bad|tail],#{},<<1:3>>,Big],
    Layered = [{map,#{a => 7}},{rec,#{b => opaque},#{}},{map,#{c => 3}}],
    States = [Empty,Base,Layered,[{map,#{}}|Base],[{map,#{a => 1,b => 2}}|Base],
              [{map,bad}],[{map,#{} }|bad],[{rec,#{},#{}}],[],bad,[bad],{}],
    Inspect = [{F,[E]} || E <- States,F <- [is_empty,size,keys,to_list]],
    Query = [{F,[K,E]} || K <- [a,b,c,z], E <- States,F <- [is_defined,lookup,get,delete]],
    Change = [{bind,[K,V,E]} || E <- [Base,Layered,Empty,[],bad],K <- [a,b,other],V <- Values],
    Multiple = [{bind_list,[K,V,E]} || E <- [Base,Layered,Empty,[],bad],
                   {K,V} <- [{[],[]},{[a,b],[x,y]},{[a,b],[x]},{[a],[x,y]},{[x,x],[1,2]},
                             {[a|tail],[x,y]},{[b,c],[0,1]},{bad,[]},{[b],bad}]],
    Direct = [{empty,[]},{bind_recursive,[[],[],unused,Base]}] ++ Inspect ++ Query ++ Change ++ Multiple ++
        [{new_key,[E]} || E <- [Empty,Base,Layered]] ++
        [{new_keys,[N,Base]} || N <- [0,1,2,8,23,64,127,bad]] ++
        [{new_keys,[N,bad,Base]} || N <- [0,-1,bad]] ++ [{new_key,[bad,Base]},{new_keys,[1,bad,Base]}],
    Input = library_calls(rec_env,Direct),
    Dynamic = [begin
        Fun = fun erlang:integer_to_binary/1,
        Shape = case F of new_key -> [integer_to_binary,E]; new_keys -> [N,integer_to_binary,E] end,
        Args = case F of new_key -> [Fun,E]; new_keys -> [N,Fun,E] end,
        {utility_keys,rec_env,F,Shape,{value,apply(rec_env,F,Args)}}
    end || E <- [Empty,Base],{F,N} <- [{new_key,1},{new_keys,4},{new_keys,19}]],
    Input ++ Dynamic ++ [utility_recursive(Key,Value,E) || Key <- [a,other],Value <- [0,-1,Big],E <- [Base,Empty]].

utility_recursive(Key,Value,Env) ->
    Fun = fun erlang:min/2,
    [{rec,Map,Map}|Env] = Rec = rec_env:bind_recursive([Key],[Value],Fun,Env),
    #{Key := Thunk} = Map,
    {env,[Fun,Env,Value]} = erlang:fun_info(Thunk,env),
    {name,Name} = erlang:fun_info(Thunk,name),
    {index,Index} = erlang:fun_info(Thunk,index),
    {new_uniq,Fingerprint} = erlang:fun_info(Thunk,new_uniq),
    {arity,Arity} = erlang:fun_info(Thunk,arity),
    Result = {Name,Index,Fingerprint,Arity,rec_env:get(Key,Rec),rec_env:lookup(Key,Rec),
              rec_env:keys(Rec),rec_env:size(Rec),rec_env:delete(Key,Rec)},
    {utility_bind,rec_env,bind_recursive,[[Key],[Value],min,Env],{value,Result}}.
