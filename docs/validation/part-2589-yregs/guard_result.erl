-module(guard_result).
-export([run/1,read/1,observe/1]).
run(Input) ->
    V = ?MODULE:read(Input),
    case V == none of
        true -> empty;
        false -> ok
    end.
observe(Input) ->
    V = ?MODULE:read(Input),
    case is_atom(V) of
        true -> V;
        false -> ?MODULE:read(erased), V
    end.
read(Input) -> Input.
