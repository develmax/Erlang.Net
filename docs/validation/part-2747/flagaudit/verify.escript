#!/usr/bin/env escript
-mode(compile).
main([Reference,Observed]) ->
    {ok,Left}=file:read_file(Reference),
    {ok,Right}=file:read_file(Observed),
    Expected=binary_to_term(Left),
    Actual=binary_to_term(Right),
    true=Expected=:=Actual,
    true=term_to_binary(Expected,[deterministic])=:=term_to_binary(Actual,[deterministic]),
    io:format("ok OTP exact terms and deterministic encoding~n").
