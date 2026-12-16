-module(mailbox_send).
-export([relay/1, stop/1, beat/1, route/2, arbitrary/2]).
-record(flow,{port,value,steps,check}).
relay(P) ->
    P ! {self(),{query,[1]}},
    receive {P,{reply,[2|Rest]}} -> {value,Rest} end.
stop(P) ->
    _ = ping(P),
    receive {closed,P,R} when R =/= skip -> exit(done) end.
ping(P) -> P ! stopping.
beat(#flow{port=P,steps=Steps,check=X}) ->
    good = visit(Steps),
    good = check(X),
    P ! {self(),{beat,[3]}}.
visit([]) -> good;
visit([go|T]) -> put(progress,go), visit(T).
check(bad) -> wrong;
check(_) -> good.
route(P,none) -> encode(P,[]);
route(P,V) ->
    case V of
        B when is_binary(B), byte_size(B) < 100 -> encode(P,B);
        _ -> ignore
    end.
encode(P,[]) -> P ! {self(),{item,[1]}};
encode(P,T) -> P ! {self(),{item,[2|T]}}.
arbitrary(P,[]) -> P ! {self(),{test,[1]}};
arbitrary(P,T) -> P ! {self(),{test,[2|T]}}.