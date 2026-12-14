-module(filtered_rows).
-export([walk/1,open/1,format/1]).
walk(Xs) -> [read(X) || X <- Xs, is_list(X)].
read(L) when is_list(L), length(L) =< 5 ->
    case catch list_to_integer(L) of
        I when is_integer(I) -> I;
        _ -> L
    end;
read(L) when is_list(L) -> L.
open(L) when is_list(L), length(L) =< 5 ->
    case catch list_to_integer(L) of
        I when is_integer(I) -> I;
        _ -> L
    end;
open(L) when is_list(L) -> L.
format(T) ->
    case catch io_lib:format("~s",[T]) of
        {'EXIT',_} -> lists:flatten(io_lib:format("~p",[T]));
        Good -> lists:flatten(Good)
    end.
