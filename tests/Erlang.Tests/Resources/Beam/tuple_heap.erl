%% OTP 29.2.1. The observer samples the worker after it has suspended.
%% Keep all selected roots live until the parent acknowledges the sample.
-module(tuple_heap).
-compile(no_inline).
-export([initial/2,
         packed/2,
         snapshot/2,
         swept/2,
         filled/2,
         again/2,
         nested/2,
         repeat/2,
         shared/2,
         bad_first/2,
         bad_last/2,
         bad_tail/2,
         empty/2,
         automatic/2,
         dictionary/2,
         major/2,
         released/2,
         reclaimed/2,
         negative/2,
         bad_item/2,
         older/2,
         only/2,
         last_call/2,
         bad_only/2,
         bad_final/2]).

-define(WAIT(Parent), begin
    Parent ! ready,
    receive check -> ok after 12000 -> error(check_timeout) end
end).

initial(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = erlang:make_tuple(80+N, N),
    ?WAIT(Parent),
    N = element(1,T),
    1 = get(1),
    Parent ! done.

packed(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = erlang:make_tuple(80+N, N),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    N = element(1,T),
    1 = get(1),
    Parent ! done.

snapshot(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = erlang:make_tuple(80+N, N),
    true = erlang:garbage_collect(),
    Snapshot = get(),
    ?WAIT(Parent),
    20 = length(Snapshot),
    N = element(1,T),
    verify(Snapshot),
    Parent ! done.

swept(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = erlang:make_tuple(80+N, N),
    true = erlang:garbage_collect(),
    Snapshot = get(),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    20 = length(Snapshot),
    N = element(1,T),
    verify(Snapshot),
    Parent ! done.

filled(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = erlang:make_tuple(80+N, N, [{1,alias},{1,N},{2,ok}]),
    true = erlang:garbage_collect(),
    Snapshot = get(),
    ?WAIT(Parent),
    20 = length(Snapshot),
    N = element(1,T),
    ok = element(2,T),
    verify(Snapshot),
    Parent ! done.

again(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = erlang:make_tuple(80+N, N),
    true = erlang:garbage_collect(),
    true = erlang:garbage_collect(),
    Snapshot = get(),
    ?WAIT(Parent),
    20 = length(Snapshot),
    N = element(1,T),
    verify(Snapshot),
    Parent ! done.

nested(Parent,N) ->
    process_flag(fullsweep_after,0),
    true = erlang:garbage_collect(),
    T = erlang:make_tuple(130+N,N),
    U = erlang:make_tuple(120,T),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    T = element(100,U),
    N = element(1,T),
    Parent ! done.

repeat(Parent,N) ->
    process_flag(fullsweep_after,0),
    true = erlang:garbage_collect(),
    T = erlang:make_tuple(130+N,N),
    true = erlang:garbage_collect(),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    N = element(1,T),
    Parent ! done.

shared(Parent,N) ->
    process_flag(fullsweep_after,0),
    Bin = <<N:32,0:736>>,
    R = make_ref(),
    Seed = {Parent,R,Bin,[N,Parent]},
    true = erlang:garbage_collect(),
    T = erlang:make_tuple(180+N,Seed,[{2,old},{2,Bin},{90,R}]),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    Seed = element(1,T),
    Bin = element(2,T),
    R = element(90,T),
    Seed = element(180+N,T),
    <<N:32,_/binary>> = Bin,
    Parent ! done.

bad_first(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(80+N, N, [{1,ok},{0,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

bad_last(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(80+N, N, [{1,ok},{81+N,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

bad_tail(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(80+N, N, [{1,ok}|bad]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

empty(Parent,N) ->
    process_flag(fullsweep_after,0),
    {} = erlang:make_tuple(N-N,N),
    {} = erlang:make_tuple(N-N,N,[]),
    try erlang:make_tuple(N-N, N, [{1,ok},{0,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    Parent ! done.

automatic(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(N),
    true = erlang:garbage_collect(),
    Snapshot = get(),
    ?WAIT(Parent),
    N = length(Snapshot),
    verify(Snapshot),
    Parent ! done.

dictionary(Parent,N) ->
    put_loop(N),
    Snapshot = get(),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    N = length(Snapshot),
    verify(Snapshot),
    Parent ! done.

major(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(N),
    true = erlang:garbage_collect(),
    Snapshot = get(),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    N = length(Snapshot),
    verify(Snapshot),
    Parent ! done.

released(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(80+N, N, [{1,ok},{0,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

reclaimed(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(80+N, N, [{1,ok},{0,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    true = erlang:garbage_collect(),
    true = erlang:garbage_collect(),
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

negative(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(-1-N, N, [{1,ok}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

bad_item(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(80+N, N, [{1,ok},bad]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

older(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try erlang:make_tuple(300, N, [{0,bad}]) of
        Previous -> error({unexpected,Previous})
    catch error:badarg -> ok end,
    try erlang:make_tuple(80+N, N, [{1,ok},{0,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

only(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = tail(80+N,N),
    ?WAIT(Parent),
    N = element(1,T),
    1 = get(1),
    Parent ! done.

last_call(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    T = last(80+N,N),
    ?WAIT(Parent),
    N = element(1,T),
    1 = get(1),
    Parent ! done.

bad_only(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try tail3(80+N, N, [{1,ok},{0,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

bad_final(Parent,N) ->
    process_flag(fullsweep_after,0),
    put_loop(20),
    try last3(80+N, N, [{1,ok},{0,bad}]) of
        Got -> error({unexpected,Got})
    catch error:badarg -> ok end,
    ?WAIT(Parent),
    1 = get(1),
    Parent ! done.

put_loop(0) -> ok;
put_loop(N) ->
    undefined = put(N,N),
    put_loop(N-1).

verify([]) -> ok;
verify([{K,K}|Tail]) ->
    K = get(K),
    verify(Tail).

tail(A,N) -> erlang:make_tuple(A,N).
tail3(A,N,L) -> erlang:make_tuple(A,N,L).
last(A,N) ->
    1 = get(1),
    erlang:make_tuple(id(A),N).
last3(A,N,L) ->
    1 = get(1),
    erlang:make_tuple(id(A),N,L).

id(A) -> A.
