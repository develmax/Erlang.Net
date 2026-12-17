-module(guard_logic).
-export([run/1,read/1,observe/1]).
run(Input) ->
    V = ?MODULE:read(Input),
    case V == "0" orelse ?MODULE:read(Input) == "1" of
        true -> Input;
        false -> ok
    end.
observe(Input) ->
    V = ?MODULE:read(Input),
    case is_atom(V) of
        true -> V;
        false -> ?MODULE:read(erased), V
    end.
read(Input) -> Input.
