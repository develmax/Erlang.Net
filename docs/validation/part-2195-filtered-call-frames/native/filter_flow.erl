-module(filter_flow).
-export([matches/1,verify/1,source/0,consume/2,notify/4,probe/1,opaque/1]).
matches(K) -> [X || X <- ?MODULE:source(), X == K] == [K].
source() -> get(rows).
verify(K) ->
    case matches(K) of
        true -> {ok,one};
        false ->
            case ?MODULE:probe(K) of
                none -> absent;
                many -> put(result,K), {ok,repeated}
            end
    end.
opaque(K) ->
    case ?MODULE:probe(K) of
        true -> found;
        false -> missing
    end.
probe(_) -> get(mode).
consume(_,[]) -> ok;
consume(S,[{X,Y,Z}|Rest]) ->
    ?MODULE:notify(S,X,Y,Z),
    consume(S,Rest).
notify(S,X,Y,Z) -> put(S,[{X,Y,Z}|get(S)]).
