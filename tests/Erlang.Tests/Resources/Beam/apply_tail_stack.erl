%% The three routes match ApplyOriginal477/otp_apply477_observer.erl:7-9.
%% park/1 retains the same frame in all four observations.
-module(apply_tail_stack).
-export([tail/3, tail_frame/3, non_tail/3, park/1]).

tail(M, F, A) -> apply(M, F, A).
tail_frame(M, F, A) -> put(apply_marker, true), apply(M, F, A).
non_tail(M, F, A) -> {returned, apply(M, F, A)}.

park(Parent) ->
    Parent ! ready,
    receive check -> ok after 10000 -> error(no_check) end,
    Parent ! done.
