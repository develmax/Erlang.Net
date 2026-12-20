-module(routing_policy).
-export([route/2]).

route(<<"chat">>, N) when is_integer(N), N >= 0, N =< 65536 ->
    {ok, {<<"interactive">>, 65536}};
route(_, N) when is_integer(N), N > 65536 -> {error, too_large};
route(_, _) -> {error, unsupported_input}.
