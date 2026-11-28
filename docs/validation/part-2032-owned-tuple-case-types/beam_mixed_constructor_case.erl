-module(beam_mixed_constructor_case).
-export([read/1, with_default/1, variable_boundary/1, aliased/1, multiple_atoms/1, saved/1, local/1, proof/1, unknown/1, unknown_tag/1]).

read(S) ->
    case beam_mixed_constructor_input:read(S) of
        {error, Why} -> {broken, Why};
        eof -> {end_of_input, eof};
        {Cont, []} -> {resume, Cont};
        {Cont, Items, Bytes} -> {chunk, Cont, Items, Bytes};
        {Cont, Items} -> {chunk, Cont, Items}
    end.

with_default(S) ->
    case beam_mixed_constructor_input:read(S) of
        {error, Why} -> {broken, Why};
        eof -> finished;
        {Cont, Items, _} -> {more, Cont, Items};
        {Cont, []} -> {resume, Cont};
        {Cont, Items} -> {full, Cont, Items};
        _ -> unknown
    end.

variable_boundary(S) ->
    case beam_mixed_constructor_input:read(S) of
        {error, Why} -> {broken, Why};
        Thing when is_tuple(Thing), tuple_size(Thing) =:= 3 -> guarded;
        eof -> finished;
        {X, Y, Z} -> {missed_guard, X, Y, Z};
        {Cont, []} -> {resume, Cont};
        {Cont, Items} -> {full, Cont, Items};
        _ -> unknown
    end.

aliased(S) ->
    case beam_mixed_constructor_input:read(S) of
        Whole = {error, _} -> {whole, Whole};
        eof -> finished;
        {Cont, []} -> {resume, Cont};
        {X,Y,Z} -> {wide, X, Y, Z};
        {Cont, Items} -> {full, Cont, Items};
        _ -> unknown
    end.

multiple_atoms(S) ->
    case beam_mixed_constructor_input:read(S) of
        {error, Why} -> {broken, Why};
        eof -> finished;
        {Cont, Items, _} -> {more, Cont, Items};
        retry -> again;
        {Cont, Items} -> {full, Cont, Items};
        _ -> unknown
    end.

saved(S) ->
    case S of
        {error, Why} -> {broken, Why};
        eof -> finished;
        {Cont, Items, _} -> {more, Cont, Items};
        {Cont, Items} -> {full, Cont, Items};
        _ -> unknown
    end.

local(skip) -> skipped;
local(S) ->
    case local_value(S) of
        {error, Why} -> {broken, Why};
        eof -> {end_of_input, eof};
        {Cont, []} -> {resume, Cont};
        {Cont, Items, Bytes} -> {chunk, Cont, Items, Bytes};
        {Cont, Items} -> {chunk, Cont, Items}
    end.

local_value(S) -> erlang:put(local_selected, S), S.

proof(S) ->
    case decide(S, {item, first, second}) of
        eof -> finished;
        {tag, Value} -> {two, Value};
        {A, B, C} -> {three, A, B, C}
    end.

unknown(S) ->
    case decide(S, unexpected) of
        eof -> finished;
        {tag, Value} -> {two, Value};
        {A, B, C} -> {three, A, B, C}
    end.

unknown_tag(S) ->
    case decide(S, {0, value}) of
        eof -> finished;
        {tag, Value} -> {two, Value};
        {A, B, C} -> {three, A, B, C}
    end.

decide({forward, Value}, Saved) -> decide(Value, Saved);
decide(explicit_atom, _) -> decide(undefined, eof);
decide(paired, _) -> {tag, value};
decide(_, Saved) -> Saved.
