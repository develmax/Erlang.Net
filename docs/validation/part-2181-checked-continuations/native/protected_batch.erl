-module(protected_batch).
-export([run/1, walk/3, recover/1, touch/1]).
touch(K) ->
    put(events,[K|get(events)]),
    case get(K) of fail -> error(cleanup); Result -> Result end.
run(F) ->
    ready = ?MODULE:touch(enter),
    try F()
    catch
        error:R:T -> exit({R,T});
        throw:R -> throw(R);
        exit:R -> exit(R)
    after
        closed = ?MODULE:touch(leave)
    end.
walk(Items,F,Acc) ->
    ready = ?MODULE:touch(enter),
    try lists:foldl(F,Acc,Items)
    catch
        exit:E -> exit(E);
        throw:E -> throw(E);
        error:E:S -> exit({E,S})
    after
        closed = ?MODULE:touch(leave)
    end.
recover(F) ->
    ready = ?MODULE:touch(enter),
    try F()
    catch
        error:R:T -> exit({R,T});
        throw:R -> R;
        exit:R -> exit(R)
    after
        closed = ?MODULE:touch(leave)
    end.
