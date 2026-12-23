-module(main).
-export([run/0, close_early/0, gate/2]).

run() ->
    self() ! unlock,
    self() ! pass,
    self() ! pass,
    gate(locked, 0).

close_early() ->
    self() ! unlock,
    self() ! pass,
    self() ! lock,
    self() ! pass,
    gate(locked, 0).

gate(locked, Count) ->
    receive unlock ->
        Ref = make_ref(),
        erlang:send_after(25, self(), {lock, Ref}),
        open(Count, Ref)
    end.

open(Count, Ref) ->
    receive
        pass -> open(Count + 1, Ref);
        {lock, Ref} -> {locked, Count};
        lock -> {locked, Count}
    end.
