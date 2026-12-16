-module(tracked_modes).
-export([run/1]).
run(direct) -> handle(local,plain);
run(X) -> handle(remote,X).
handle(local,X) -> record_result(X), local;
handle(remote=Mode,X) ->
    {P,R}=spawn_monitor(fun() -> worker(X) end),
    receive
        {'DOWN',R,_,_,normal} -> Mode;
        {'DOWN',R,_,_,_Why} -> record_result(X), Mode
    after 250 ->
        exit(P,kill),
        receive
            {'DOWN',R,_,_,normal} -> Mode;
            {'DOWN',R,_,_,_Why} -> record_result(X), local
        end
    end.
worker(waiting) -> receive stop -> ok end;
worker(fail) -> exit(gone);
worker(_) -> ok.
record_result(X) -> erlang:put(recorded,X).
