-module(result_edges).
-export([resolve/2]).
resolve(Key, Flag) ->
    {yes, Path} = dep:lookup(a),
    Base = case dep:test(Path) of
        true ->
            Part = dep:combine([first,second]),
            dep:combine(strip(Path,Part),suffix);
        false -> dep:base(root)
    end,
    Name = case dep:kind() of
        {local,_} -> Key ++ "a";
        _ -> Key ++ "b"
    end,
    case dep:probe(dep:combine(Base,Name)) of
        {ok,_} -> {Base,Base};
        {error,_} ->
            Part2 = case dep:kind() of
                {local,_} -> local;
                _ -> dep:platform(other)
            end,
            Alt = dep:combine(Base,Part2),
            case dep:probe(dep:combine(Alt,Name)) of
                {ok,_} -> {Base,Alt};
                {error,_} ->
                    dep:log(Flag,failed,[Name,Base]),
                    erlang:error(missing)
            end
    end.
strip(S,S) -> [];
strip([H|T],S) -> [H|strip(T,S)].