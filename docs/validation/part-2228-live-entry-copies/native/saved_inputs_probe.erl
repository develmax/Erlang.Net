-module(saved_inputs_probe).
-export([put_count/1,feed/5,route/2,mutate/2,measure/1,collect/4]).
put_count(Key) ->
    case catch ets:update_counter(saved_counts, Key, 1) of
        {'EXIT', {badarg, _}} -> ets:insert(saved_counts, {Key, 1});
        Old -> Old
    end.
feed(A,B,C,D,E) ->
    N=measure(erlang:iolist_size(B)+E),
    V=route(C,D),
    collect(A,V,B,N).
measure(X) -> X+1.
route(X,Y) -> {X,Y}.
collect(A,B,C,D) -> {A,B,C,D}.
mutate(A,B) ->
    V=route(B,A),
    collect(V,A,B,A).
