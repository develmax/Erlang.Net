#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
main([File]) ->
    "29" = erlang:system_info(otp_release),
    Exports = lists:sort(rand:module_info(exports) -- [{module_info,0},{module_info,1}]),
    Algs = [exs64,exsplus,exsp,exsss,exs1024,exs1024s,exrop,exro928ss,dummy,default],
    Groups = lists:append([[{{Alg,seed},seeds(Alg)},{{Alg,explicit},explicit(Alg)},
                              {{Alg,implicit},implicit(Alg)}] || Alg <- Algs])
        ++ [{misc,misc()}, {jump20,ring(exro928_jump_2pow20)}, {jump512,ring(exro928_jump_2pow512)},
            {custom,custom()}, {normal,normal()}, {numbers,numbers()}, {format,format()}],
    Rows = [{Name,group(Ops)} || {Name,Ops} <- Groups],
    Seen = lists:usort([{Op,length(Args)} || {_,Series} <- Rows,{{Op,Args},_} <- Series]),
    [] = Exports -- Seen,
    Cases = lists:sum([length(Ops) || {_,Ops} <- Rows]),
    Errors = length([ok || {_,Ops} <- Rows, {_,{exception,_,_}} <- Ops]),
    Bytes = term_to_binary({Exports,Rows},[deterministic]),
    ok = file:write_file(File,Bytes,[exclusive]),
    io:format("~p exports ~p groups ~p observations ~p exceptions ~p bytes~n",
              [length(Exports),length(Rows),Cases,Errors,byte_size(Bytes)]).

group(Ops) ->
    erase(rand_seed),
    erase(state),
    [{Op,observe(Op)} || Op <- Ops].

observe({mwc59_seed,[]}) ->
    S = rand:mwc59_seed(),
    true = is_integer(S) andalso S >= 1 andalso S =< 1 bsl 58;
observe({seed_s,[Alg]}) when is_atom(Alg), Alg =/= '$state', Alg =/= '$export' ->
    {H,S} = rand:seed_s(Alg),
    {H,S} = rand:seed_s(rand:export_seed_s({H,S})),
    project({H,case S of
        N when is_integer(N) -> integer;
        [A|B] when is_integer(A), is_integer(B) -> pair;
        {L,[]} when length(L) =:= 16 -> ring
    end});
observe({format_jumpconst58,[Input]}) ->
    Parent=self(),
    Old=group_leader(),
    Leader=spawn(fun() -> output(Parent,[]) end),
    true=group_leader(Leader,self()),
    Result=invoke(format_jumpconst58,[Input]),
    true=group_leader(Old,self()),
    Leader ! finish,
    receive {output,Leader,Lines} -> {Result,Lines}
    after 5000 -> exit(no_output)
    end;
observe({F,Args}) -> invoke(F,[arg(A) || A <- Args]).

output(Parent,Acc) ->
    receive
        {io_request,From,Reply,Command} ->
            From ! {io_reply,Reply,ok},
            output(Parent,[Command|Acc]);
        finish -> Parent ! {output,self(),lists:reverse(Acc)}
    end.

invoke(F,Args) ->
    try apply(rand,F,Args) of
        R={H,_} when is_map(H), F=:=seed_s orelse F=:=seed orelse F=:=jump ->
            put(state,R),project(R);
        {V,R={H,Raw}} when is_map(H), F=:=uniform_s orelse F=:=uniform_real_s orelse
                    F=:=normal_s orelse F=:=shuffle_s orelse F=:=bytes_s ->
            {H,_}=lists:last(Args),
            put(state,R), {V,Raw};
        Result -> Result
    catch Class:Reason -> {exception,Class,Reason}
    end.

project({H,Raw}) ->
    {maps:map(fun(_,F) when is_function(F) ->
                      case maps:get(type,H) of
                          plugin -> {callback,element(2,erlang:fun_info(F,arity))};
                          _ -> list_to_tuple([element(2,erlang:fun_info(F,Key))
                                             || Key <- [module,name,arity,type,index,env]])
                      end;
                 (_,V) -> V
              end,H), Raw}.

arg('$state') -> get(state);
arg('$raw') -> element(2,get(state));
arg('$export') -> rand:export_seed_s(get(state));
arg({plugin,Kind,Raw}) -> {handler(Kind),Raw};
arg(Value) -> Value.

handler(bits) -> #{type=>plugin,bits=>58,weak_low_bits=>1,next=>fun next/1};
handler(small) -> #{type=>plugin,bits=>8,weak_low_bits=>2,next=>fun next/1};
handler(empty) -> #{type=>plugin,bits=>1,weak_low_bits=>1,next=>fun next/1};
handler(narrow) -> #{type=>plugin,bits=>1,weak_low_bits=>2,next=>fun next/1};
handler(max) -> #{type=>plugin,max=>(1 bsl 58)-1,next=>fun next/1};
handler(only_next) -> #{type=>plugin,next=>fun next/1};
handler(wrong) -> #{type=>plugin,bits=>58,next=>bad};
handler(malformed) -> #{type=>plugin,bits=>58,next=>fun(_) -> malformed end};
handler(failing) -> #{type=>plugin,uniform=>fun(_) -> throw(user_throw) end,
                      uniform_n=>fun(_,_) -> exit(user_exit) end,
                      bytes=>fun(_,_) -> error(user_error) end};
handler(override) ->
    #{type=>plugin,bits=>1,next=>bad,
      uniform=>fun({H,R}) -> {0.25,{H,R+1}} end,
      uniform_n=>fun(N,{H,R}) -> {N,{H,R+2}} end,
      bytes=>fun(N,{H,R}) -> {<<N:16>>,{H,R+3}} end,
      jump=>fun({H,R}) -> {H,R+4} end}.
next([V|T]) -> {V,T}.

seeds(Alg) ->
    Count = case Alg of
        exs64 -> 1; dummy -> 1;
        exs1024 -> 16; exs1024s -> 16; exro928ss -> 16;
        _ -> 2 end,
    [{seed_s,[Alg]}] ++ [{seed_s,[Alg,S]} || S <- [0,1,-1,1 bsl 100,-(1 bsl 101)-1, {0,0,0},
        {1,2,3},{-1,1 bsl 115,127}, [0],[1],[-1],[],[0,2],
        lists:seq(1,Count),lists:seq(1,Count+1),lists:duplicate(Count,0),
        [1 bsl 64],[bad],[1,bad],bad,{1,2},{1,bad,3},
        (1 bsl 58)-1, 1 bsl 58, (1 bsl 64)-1,1 bsl 64, -(1 bsl 64),
        [1 bsl 58],[-(1 bsl 64)], [0|1], [1|tail], [0.0], #{}, {1,2,3,4},
        {1,2,0.25}, {0,-1 bsl 85,(1 bsl 126)-1}, <<1,2,3>>]]
    ++ [{seed_s,[Alg,{42,-101,4096}]},{export_seed_s,['$state']},
        {seed_s,['$export']},{seed_s,['$state']},{export_seed,[]}].

explicit(Alg) ->
    [{seed_s,[Alg,{-73,42,1 bsl 99}]},{uniform_s,['$state']}] ++
    [{uniform_s,[N,'$state']} || N <- [1,2,42,1 bsl 30,(1 bsl 57)+1,1 bsl 58,
        (1 bsl 58)+1,1 bsl 64,1 bsl 126,(1 bsl 180)-191]] ++
    [{bytes_s,[N,'$state']} || N <- [0,1,2,6,7,8,13,14,15,27,28,29,32,63]] ++
    [{uniform_real_s,['$state']},{normal_s,['$state']},{normal_s,[2,0,'$state']},
     {normal_s,[-3.75,2.5,'$state']}] ++
    [{shuffle_s,[L,'$state']} || L <- lists:sublist([[],[x],[a,b],[a,b,c], [one,2,{3},#{}],
        lists:seq(1,37),lists:seq(1,100)], case Alg of dummy -> 3; _ -> 7 end)] ++
    [{jump,['$state']},{uniform_s,[855,'$state']},{export_seed_s,['$state']},{export_seed,[]}].

implicit(Alg) ->
    [{export_seed,[]},{seed,[Alg,12345]},
     {uniform,[]},{uniform,[99991]},{export_seed,[]},
     {bytes,[0]},{bytes,[31]},{uniform_real,[]},{normal,[]},{normal,[3.0,0.001]},
     {shuffle,[case Alg of dummy -> [a,b]; _ -> lists:seq(10,55) end]},
     {export_seed,[]},{jump,[]},{export_seed,[]},{seed,['$export']},{uniform,[2]},
     {export_seed,[]},{uniform,[0]},{bytes,[-1]},{normal,[4,-1]},{export_seed,[]}].

misc() ->
    [{mwc59_seed,[]}] ++ [{splitmix64_next,[X]} || X <- [0,1,-1,1 bsl 65,(1 bsl 99)-47,a]] ++
    [{seed58,[N,S]} || {N,S} <- [{0,a},{1,0},{16,1},{42,-1},{1,bad}]] ++
    [{F,[X]} || F <- [mwc59,mwc59_value,mwc59_value32,mwc59_float,mwc59_seed],
        X <- [-1,0,1,42,(1 bsl 32)-1,1 bsl 32,(1 bsl 58)-1,1 bsl 58,
              (16#7fa6502 bsl 32)-2,(16#7fa6502 bsl 32)-1,1.0,foo]] ++
    [{F,[State]} || F <- [exsp_next,exsp_jump], State <- [[1|2],[0|0],[-1|1 bsl 66],bad]] ++
    [{exro928_seed,[X]} || X <- [0,42,[0],[1],[2,3,4],{1,2,3},bad]] ++
    ring(exro928_next) ++ ring(exro928_next_state) ++
    [{exro928_next_state,[{[1],[]}]},{exro928_next,[{[],[]}]},{exro928_next_state,[{[],[]}]}] ++
    [{bc64,[X]} || X <- [0,1,2,3,4,7,8,9.9,1 bsl 52,1 bsl 63,1 bsl 64,1 bsl 100,bad]] ++
    [{seed_s,[missing,42]},{seed_s,[{default,1}]},{seed_s,[{exsss,bad}]},
     {uniform_s,['$state']},{export_seed_s,[malformed]},{uniform_s,[0,[]]},
     {jump,[{#{},bad}]},{jump,[bad]},{normal_s,[bad]},{normal_s,[0,-1,bad]},
     {bytes_s,[-1,#{}]},{shuffle_s,[bad,bad]},{uniform_real_s,[{#{},bad}]}].

ring(F) ->
    [{F,[State]} || State <- [{lists:seq(0,15),[]},{[1],lists:seq(2,16)},{[1,2],[3,4]},bad]] ++
    [{F,[{[1],[]}]} || F =:= exro928_jump_2pow20 orelse F =:= exro928_jump_2pow512].

numbers() ->
    [{make_float,[S,E,M]} || {S,E,M} <- [{0,0,0},{1,0,0},{0,0,1},{1,2046,(1 bsl 52)-1},
        {1,1023,0},{3,2048,2},{0,2047,0},{0,2047,1},{bad,1,2},{1,0,-1},{2,-1,0}]] ++
    [{float2str,[X]} || X <- [0,0.0,-0.0,1,-1,3.25,-1.25e-12,1 bsl 88,bad,
        (1 bsl 53)+1,(1 bsl 53)+3,-(1 bsl 53)-3,1 bsl 1024,
        rand:make_float(0,0,1), rand:make_float(1,0,1), rand:make_float(1,2046,(1 bsl 52)-1)]].

custom() ->
    [{seed_s,[{plugin,override,0}]},{uniform_s,['$state']},{uniform_s,[123,'$state']},
     {bytes_s,[10,'$state']},{jump,['$state']},{export_seed_s,['$state']},
     {seed,[{plugin,override,12}]},{uniform,[]},{uniform,[7]},{bytes,[19]},{jump,[]},{export_seed,[]},
     {uniform_s,[{plugin,failing,0}]},{uniform_s,[5,{plugin,failing,0}]},
     {bytes_s,[1,{plugin,failing,0}]},{uniform_s,[{plugin,wrong,0}]},
     {uniform_s,[{plugin,malformed,0}]},{shuffle_s,[[a,b],{plugin,malformed,0}]},
     {uniform_s,[129,{plugin,small,[255,251,2]}]},
     {uniform_s,[65536,{plugin,small,[255,100,44,22]}]},
     {uniform_s,[257,{plugin,small,[254,0,250,22,11]}]},
     {bytes_s,[0,{plugin,small,[255,1]}]},
     {bytes_s,[1,{plugin,small,[255,1,3,4,7]}]},
     {bytes_s,[1,{plugin,empty,[1,0,1]}]},
     {bytes_s,[1,{plugin,narrow,[1,0,1]}]},
     {bytes_s,[1,{plugin,narrow,[1,0,1,0]}]},
     {bytes_s,[0,{plugin,narrow,[1,0,1,0]}]},
     {uniform_s,[4,{plugin,empty,[1,0,1,0]}]},
     {uniform_s,[5,{plugin,empty,[1,0,1,0]}]},
     {uniform_s,[4,{plugin,narrow,[1,0,1,0]}]},
     {uniform_s,[5,{plugin,narrow,[1,0,1,0]}]},
     {bytes_s,[30,{plugin,bits,[bad,1,2]}]},
     {bytes_s,[30,{plugin,bits,[bad,1,2,3]}]},
     {bytes_s,[30,{plugin,bits,[bad,1,2,3,4]}]},
     {uniform_s,[{plugin,bits,[]}]},
     {bytes_s,[0,{plugin,malformed,foo}]},
     {uniform_real_s,[{plugin,max,[0,(1 bsl 63)-1]}]},
     {uniform_s,[{plugin,max,[1 bsl 56]}]},
     {bytes_s,[13,{plugin,bits,[(1 bsl 58)-1,123456789,777]}]},
     {normal_s,[{plugin,only_next,[1 bsl 50]}]},
     {shuffle_s,[[a,b,c],{plugin,bits,[127,2]}]}] ++
    [{uniform_real_s,[{plugin,Kind,Words}]} || Kind <- [bits,max],
        Words <- [[1 bsl 56,123],[1 bsl 50,1 bsl 55],[1,1 bsl 54,1 bsl 51],
                  lists:duplicate(18,0)++[1 bsl 48,1 bsl 52],
                  lists:duplicate(19,0)++[1 bsl 54,555]]].

normal() ->
    [{seed_s,[exsss,1776]}] ++ lists:duplicate(256,{normal_s,['$state']})
    ++ [{normal_s,[{plugin,bits,[(R bsl 7) bor 64,1 bsl 56,1 bsl 55,1 bsl 54,1 bsl 53]}]}
        || R <- [(1 bsl 51)-256,(1 bsl 51)-1]].

format() ->
    [{format_jumpconst58,[X]} || X <- ["0x0", "0x1", <<"0x1 0x2">>, ["0x",<<"ff\r\n">>,"0xaBc123"],
     "0xFFFFFFFFFFFFFFFF 0x0 0x2", "wrong", "0xZ", [], [256],
     "0x01 0x000 0x0","0xAB_C 0xcafe", "0x1_0x2", "0x0x1",<<"0xabc",255,"0xff">>,
     "0xFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", "0x1 / 0xXX", [<<"0">>|<<"x10">>], malformed]].
