-module(monitored_return).
-export([deliver/3]).
deliver(A,B,here = C) -> make(A,B,C);
deliver(A,B,C) ->
    {_, Ref} = spawn_monitor(fun() -> exit(make(A,B,C)) end),
    receive {'DOWN',Ref,process,_,Value} -> Value end.
make(X,Y,Z) -> {X,Y,Z}.
