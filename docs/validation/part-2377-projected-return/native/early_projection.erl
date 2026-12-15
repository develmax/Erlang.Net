-module(early_projection).
-export([convert/2,transform/2,guarded/2]).
convert(N,T) ->
    case element(N,T) of
        keep -> T;
        V -> setelement(N,T,iolist_to_binary(V))
    end.
transform(T,I) ->
    case element(I,T) of
        [] -> T;
        V -> setelement(I,T,lists:reverse(V))
    end.
guarded(N,T) ->
    try element(N,T) of
        ignore -> T;
        V -> setelement(N,T,iolist_to_binary(V))
    catch error:badarg -> rejected end.
