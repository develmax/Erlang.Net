#!/usr/bin/env escript
%%! -noshell
-mode(compile).

main([]) ->
    Root = code:root_dir(),
    {ok, Version} = file:read_file(filename:join([Root,"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    Results = [deep(), accumulator(), binary_accumulator(), retained()],
    [done, done, done, done] = Results,
    io:format("~p ~p ~p~n", [erlang:system_info(version), erlang:system_info(schedulers_online), Results]).

deep() ->
    D=lists:foldl(fun(_,A)->[A] end,[1,2],lists:seq(1,5000)),
    2=iolist_size(D),
    <<1,2>>=iolist_to_binary(D),
    [<<1,2>>]=erlang:iolist_to_iovec(D),
    <<1,2>>=list_to_bitstring(D),
    done.

accumulator() ->
    L=lists:seq(1,32),
    R=lists:foldl(fun(I,A)->true=erlang:garbage_collect(),[I|A] end,[],L),
    true=erlang:garbage_collect(),
    L=lists:reverse(R),
    done.

binary_accumulator() ->
    B=binary:copy(<<23,91>>,128),
    F=fun(I,{Payload,Acc})->true=erlang:garbage_collect(),{Payload,[binary:part(Payload,I,2)|Acc]} end,
    {B,Parts}=lists:foldl(F,{B,[]},[0,2,4,6]),
    true=erlang:garbage_collect(),
    [<<23,91>>,<<23,91>>,<<23,91>>,<<23,91>>]=Parts,
    done.

retained() ->
    L=lists:seq(1,8),
    R=lists:map(fun(I)->true=erlang:garbage_collect(),{I,[I,I]} end,L),
    true=erlang:garbage_collect(),
    [{1,[1,1]},{2,[2,2]},{3,[3,3]},{4,[4,4]},{5,[5,5]},{6,[6,6]},{7,[7,7]},{8,[8,8]}]=R,
    done.
