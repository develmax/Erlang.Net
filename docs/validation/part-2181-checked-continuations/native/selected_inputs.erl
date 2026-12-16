-module(selected_inputs).
-export([run/0,seed/0,project/1,join/1,target/0,decide/1,accept/1,finish/0]).
seed() -> put(events,[]), get(seed).
project(X) -> put(events,[project|get(events)]), X.
join(L) -> put(events,[join|get(events)]), L.
target() -> put(events,[target|get(events)]), get(target).
decide(L) -> put(events,[{test,L}|get(events)]), get(decision).
accept(Value) -> put(selected,Value), get(answer).
finish() -> put(done,true), abcd.
run() ->
    V = ?MODULE:seed(),
    First = ?MODULE:join([?MODULE:project(V),a]),
    Second = ?MODULE:join([?MODULE:project(V),b,c]),
    Target = ?MODULE:target(),
    Value = case ?MODULE:decide(First) of
        true -> First;
        false -> Second
    end,
    case ?MODULE:accept(Value) of
        pass ->
            apply(Target, finish, []),
            sent;
        _ -> {reject,input}
    end.
