-module(clamped_sizes).
-export([cost/2,adjust/3,run/2,mixed/2]).
cost(N, B) -> N - max(3, byte_size(B)).
adjust(N, K, B) ->
    Fixed = 2,
    N - max(3, byte_size(B) -
             Fixed - extra(K)).
extra(first) -> 5;
extra(_) -> 11.
run(N,B) ->
    case X = split(B) of
        {part, D} -> paid(N,D);
        _ -> X
    end.
paid(N,B) -> N - max(2,byte_size(B)).
split(<<0,B/binary>>) -> split(B);
split(<<1,B/binary>>) ->
    case byte_size(B) > 5 of
        true -> {reject, B};
        false -> {part, B}
    end;
split(_) -> {reject, other}.
mixed(N,B) ->
    case choose(B) of
        {part, D} -> other(N,D)
    end.
choose(<<1,B/binary>>) -> {part, B};
choose(_) -> {part, other}.
other(N,B) -> N - max(2,byte_size(B)).
