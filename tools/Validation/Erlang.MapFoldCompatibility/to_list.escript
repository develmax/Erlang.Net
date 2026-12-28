#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

main([Output]) ->
    "17.1.4" = erlang:system_info(version),
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    Beam = code:which(maps),
    {ok,Bytes} = file:read_file(Beam),
    <<"DCDBAF8551AE63258BDA7BC1415C7DCD2D3310AAA9036A34BD09F24E90966454">> =
        binary:encode_hex(crypto:hash(sha256,Bytes)),
    {ok,{maps,[{imports,Imports}]}} = beam_lib:chunks(Bytes,[imports]),
    [erlang,erts_internal,lists,maps] = lists:usort([M || {M,_,_} <- Imports]),
    true = lists:all(fun({M,F,A}) -> code:ensure_loaded(M), erlang:function_exported(M,F,A) end,Imports),
    true = erlang:function_exported(maps,to_list,1),
    [f,g] = [K || {K,_} <- maps:to_list(#{f=>1,g=>2})],
    Groups = cases(),
    Rows = [observe(Kind,Source) || {Kind,Sources} <- Groups, Source <- Sources],
    Errors = [E || {_,_,{exception,_,_,_}=E} <- Rows],
    ok = file:write_file(filename:join(Output,"to-list.etf"),term_to_binary(Rows,[deterministic,{minor_version,2}])),
    Report = #{imports => [iolist_to_binary(io_lib:format("~p:~p/~B",[M,F,A])) || {M,F,A} <- Imports],
               imageSha256 => binary:encode_hex(crypto:hash(sha256,Bytes)),
               groups => maps:from_list([{K,length(L)} || {K,L} <- Groups]),
               atomOrder => [f,g],total => length(Rows),exceptions => length(Errors)},
    ok = file:write_file(filename:join(Output,"oracle.json"),[json:encode(Report),$\n]),
    io:format("~p to_list calls, ~p exceptions~n",[length(Rows),length(Errors)]).

observe(Category,Source) ->
    Bad = Category =:= bad_source orelse Category =:= bad_continuation,
    try maps:to_list(Source) of
        Result ->
            false = Bad,
            {Category,[Source],{value,Result}}
    catch
        error:Reason:Stack ->
            {badmap,Source} = Reason,
            true = Bad,
            Frames = lists:takewhile(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Stack),
            [{maps,to_list,[Source],[{file,"maps.erl"},{line,1303},
                                     {error_info,#{module:=erl_stdlib_errors}}]}] = Frames,
            {Category,[Source],{exception,error,Reason,Frames}}
    end.

cases() ->
    Sizes = lists:seq(0,70) ++ [96,127,128,129,255,256,257,512],
    Maps = [maps:from_list([{I,{-I,I+N}} || I <- lists:seq(1,N)]) || N <- Sizes],
    Exact = [#{1=>int,1.0=>float},#{{x,1}=>a,{x,1.0}=>b},#{<<>>=>x,<<0:3>>=>y},
             #{[]=>list,42=>number,{a}=>tuple},#{#{}=>empty,#{1=>2}=>other}],
    Cursors = [none,{k,v,none},{1,a,{2,b,none}},[[]|#{1=>a}],[0|#{}],
               [[2,1]|#{1=>x,2=>y}],[[2,2,1]|#{1=>x,2=>y}],{1,a,[0|#{2=>b,3=>c}]}],
    Bad = [undefined,false,bad,1,1.0,-1,[],<<>>,<<1:3>>,{},{a,b},{a,b,c,d},[1,2],[1|bad],
           [-1|#{}],[99|#{1=>a}],[[absent]|#{1=>a}],[[a|bad]|#{a=>1}],[wrong|#{1=>v}]],
    Tail = [{1,a,bad},{1,a,{2,b,bad}},{1,a,[2|bad]},{1,a,#{}},
            {1,a,{2,b,[99|#{1=>v}]}},{1,a,{2,b,{3,c,[0|not_map]}}}],
    [{map,Maps},
     {iterator,[maps:iterator(Map) || Map <- Maps]},
     {ascending,[maps:iterator(Map,ordered) || Map <- Maps]},
     {descending,[maps:iterator(Map,reversed) || Map <- Maps]},
     {exact,Exact},
     {atom_order,[#{f=>1,g=>2}]},
     {custom,Cursors},
     {bad_source,Bad},
     {bad_continuation,Tail}].
