-module(worker).
-export([loop/1, ask/2, select_quote/2, service/1]).

loop(N) ->
    receive
        {add, Delta} -> loop(N + Delta);
        {From, Ref, read} -> From ! {Ref, N}, loop(N);
        {From, Ref, ping} -> From ! {Ref, N+1}, loop(N+1);
        crash -> erlang:error(demo);
        stop -> ok
    end.

ask(Pid, Action) ->
    Ref = make_ref(),
    Pid ! {self(), Ref, Action},
    receive {Ref, Value} -> Value after 150 -> timeout end.

select_quote(Id, Action) ->
    self() ! {quote, other, 7},
    self() ! {Action, Id, 42},
    Result = receive
        {quote, Id, Price} -> Price;
        {cancel, Id, _} -> cancelled
    after 500 -> timeout
    end,
    receive {quote, other, Saved} -> {Result, Saved} end.

service(X) -> trusted:double(X).
