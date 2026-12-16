-module(entry_tuple_carrier_probe).
-export([pick/3, observe/1, swapped/1, tagged/2, retagged/2, collect/2, consume/2,
         dispatch/3, keep/1]).

pick(Wanted, [{K,V}|Rest], {Previous,Payload}) ->
    if
        Wanted == K -> {K,V};
        Wanted > K -> ?MODULE:consume(Rest, {K,V});
        true -> {Previous,Payload}
    end;
pick(_, _, _) -> absent.

observe({A,B,C}) ->
    erlang:put(tuple_carrier_seen, {A,B,C}),
    ?MODULE:consume(C, {A,B,C}).

swapped({A,B}) -> ?MODULE:consume(swapped, {B,A}).
tagged({event,A,B}, Context) -> consume(Context, {event,A,B});
tagged(_, _) -> absent.

retagged({event,A,B}, Context) -> consume(Context, {other,A,B});
retagged(_, _) -> absent.

collect([], Acc) -> Acc;
collect([{A,B,C,D}|Rest], Acc) ->
    Result = consume(A, {B,C}),
    collect(Rest, [{Result,D}|Acc]).

dispatch(Server, Test, Options) ->
    Listeners = keep(Options),
    Serial = dispatcher:start(Listeners),
    case dispatcher:result(Server, Serial, Test, Options) of
        {ok, Value} -> consume(Value, Listeners);
        {error, Reason} -> {error, Reason}
    end.

keep(Options) -> dispatcher:keep(Options).
consume(_, Value) -> Value.