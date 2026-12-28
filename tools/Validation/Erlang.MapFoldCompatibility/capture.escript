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
    Groups = cases(),
    Rows = [observe(Category,Arguments) || {Category,Tests} <- Groups, Arguments <- Tests],
    [] = [Row || {Category,_,Expected} = Row <- Rows, not category(Category,Expected)],
    ok = file:write_file(filename:join(Output,"fold.etf"),term_to_binary(Rows,[deterministic,{minor_version,2}])),
    Report = #{imports => [iolist_to_binary(io_lib:format("~p:~p/~B",[M,F,A])) || {M,F,A} <- Imports],
               groups => maps:from_list([{K,length(L)} || {K,L} <- Groups]),
               total => length(Rows),
               exceptions => length([ok || {_,_,{exception,_,_,_}} <- Rows])},
    ok = file:write_file(filename:join(Output,"oracle.json"),[json:encode(Report),$\n]).

observe(Category,[F,Initial,Source]=Arguments) ->
    try maps:fold(F,Initial,Source) of
        Result -> {Category,Arguments,{value,Result}}
    catch
        Class:Reason:Stack ->
            Frames = lists:takewhile(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Stack),
            true = Frames =/= [],
            true = lists:all(fun({M,_,_,_}) -> lists:member(M,[erlang,maps]) end,Frames),
            {Category,Arguments,{exception,Class,Reason,Frames}}
    end.

category(bad_callback,{exception,error,badarg,[{maps,fold,[_F,_Acc,_Source],_}]}) -> true;
category(K,{exception,error,{badmap,Source},[{maps,fold,[_F,_Acc,Source],_}]})
  when K =:= bad_source; K =:= bad_continuation -> true;
category(callback_error,{exception,error,badarg,[{erlang,setelement,_,_}|_]}) -> true;
category(K,{value,_}) when K =:= empty; K =:= put; K =:= setelement -> true;
category(_,_) -> false.

cases() ->
    Put = fun maps:put/3,
    Set = fun erlang:setelement/3,
    Wrong = [bad,{},[],#{},fun erlang:node/0,fun erlang:abs/1,fun maps:get/2],
    Guard = [#{},none,maps:iterator(#{}),#{1 => a},bad,{},[1|bad],{1,a,bad}],
    Empty = [#{},none,maps:iterator(#{}),maps:iterator(#{},ordered),
             maps:iterator(#{},reversed),[[]|#{a => 1}]],
    Map = #{1 => a,2 => b},
    Sources = [Map,#{1 => a,1.0 => b,{v} => x,<<5>> => y},maps:iterator(Map),
               maps:iterator(Map,ordered),maps:iterator(Map,reversed),
               {1,a,none},{1,a,{1,b,none}},{1,a,maps:iterator(Map)}],
    Bad = [bad,{},[],1,1.0,<<1>>,[0|bad],[bad|#{}],{a,b},{a,b,c,d},[1,2],
           [-1|#{}],[99|#{a => 1}],[[absent]|#{a => 1}],[[b|bad]|#{b => 9}]],
    Continuations = [{1,a,bad},{1,a,{2,b,bad}},{1,a,[2|bad]}],
    Short = #{1 => {ok},2 => {short}},
    Errors = [#{0 => {x}},maps:iterator(#{0 => {x}}),{0,{x},none},{0,{x},bad},
              {1,{x},{0,{y},bad}},Short,maps:iterator(Short),#{1 => bad}],
    Tuples = #{1 => {x},2 => {y,z}},
    Valid = [#{1 => {x}},Tuples,maps:iterator(Tuples,ordered),maps:iterator(Tuples,reversed),
             maps:iterator(Tuples),{1,{x},{2,{y,z},none}}],
    [{bad_callback,[[F,initial,I] || F <- Wrong, I <- Guard]},
     {empty,[[F,{unchanged,<<>>},I] || F <- [Put,Set], I <- Empty]},
     {put,[[Put,#{keep => 3},I] || I <- Sources]},
     {bad_source,[[Put,#{keep => 3},I] || I <- Bad]},
     {bad_continuation,[[Put,#{keep => 3},I] || I <- Continuations]},
     {callback_error,[[Set,initial,I] || I <- Errors]},
     {setelement,[[Set,initial,I] || I <- Valid]}].
