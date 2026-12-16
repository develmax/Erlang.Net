-module(beam_guarded_float_recursion_probe).
-export([format/1, different/1, finish/2]).

format(T) when is_integer(T) ->
    if
        T < 100 -> ?MODULE:finish(short, [T / 10]);
        true -> ?MODULE:finish(long, [T div 100, format(T rem 100)])
    end.

different(T) when is_integer(T) ->
    if
        T < 100 -> ?MODULE:finish(short, [T / 10]);
        true -> ?MODULE:finish(long, [T div 100, different(T rem 99)])
    end.

finish(short, [Value]) -> {short, Value};
finish(long, [Quotient, Tail]) -> {long, Quotient, Tail}.