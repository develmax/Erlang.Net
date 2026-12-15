-module(inbox_columns).
-export([run/1,open/2]).
run(P) when is_pid(P) -> wait(P,0,none).
wait(P,T,R) ->
    receive
        {P,X} -> X;
        {lost,R,worker,P,_Unused} -> failed
    after T -> wait(P,infinity,erlang:monitor(process,P))
    end.
open(P,R) ->
    receive
        {P,X} -> X;
        {lost,R,worker,P,Why} -> Why
    after 0 -> missing
    end.
