-module(tuple_promotion).
-compile(no_inline).
-export([promotion/2]).

promotion(Parent,N) ->
    A = erlang:make_tuple(99, N),
    true = erlang:garbage_collect(),
    B = erlang:make_tuple(N, N),
    park(Parent, {N,A,B}).

park(Parent, T) ->
    Parent ! ready,
    receive check -> ok after 12000 -> error(check_timeout) end,
    {N,A,B} = T,
    N = element(99,A),
    N = element(N,B),
    Parent ! done.
