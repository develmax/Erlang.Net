-module(worker).
-export([value/0]).
value() ->
    Parent = self(),
    spawn(fun() -> Parent ! {reply,17} end),
    receive {reply,N} -> N after 2000 -> timeout end.
