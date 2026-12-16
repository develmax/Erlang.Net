-module(cleanup_fold).
-export([run/1, checked/1, retained/1, dynamic/1]).
mark(S) ->
    put(events,[S|get(events)]),
    case get(S) of
        stop -> exit(stopped);
        toss -> throw(thrown);
        fail -> error(failed);
        _ -> ok
    end.
acquire() -> mark(acquire), handle.
setup(handle,mode,3,-2,flag,mode) -> mark(setup).
setup(handle) -> mark(setup).
step(handle,X,done) -> mark(step), [X].
step(handle,X) -> mark(step), [X].
post(handle) -> mark(post).
post(handle,X) -> put(retained,X), mark(post).
release(handle) -> mark(release).

run(X) ->
    H = acquire(),
    Out = try
        setup(H,mode,1+2,-2,flag,mode),
        R = step(H,X,done),
        post(H),
        R
    after
        release(H)
    end,
    iolist_to_binary(Out).

checked(X) ->
    try iolist_size(X) of
        N ->
            if
                N >= 2 ->
                    H = acquire(),
                    Out = try
                        setup(H),
                        R = step(H,X),
                        post(H),
                        R
                    after
                        release(H)
                    end,
                    iolist_to_binary(Out);
                true -> erlang:error(short)
            end
    catch
        _:_ -> erlang:error(invalid)
    end.

retained(X) ->
    H = acquire(),
    Out = try
        setup(H),
        R = step(H,X),
        post(H,X),
        R
    after
        release(H)
    end,
    iolist_to_binary(Out).

select_handle() -> get(handle_key).
dynamic(X) ->
    H = select_handle(),
    Out = try
        setup(H),
        R = step(H,X),
        post(H),
        R
    after
        release(H)
    end,
    iolist_to_binary(Out).
