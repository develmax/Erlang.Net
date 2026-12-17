-module(caught_payload).
-export([run/1,keep/1]).
run(B) when is_binary(B) -> binary_to_list(B);
run(V) ->
    case catch io_lib:format("~s",[V]) of
        {'EXIT',_} -> lists:flatten(io_lib:format("~p",[V]));
        S -> lists:flatten(S)
    end.
keep(V) ->
    case catch io_lib:format("~s",[V]) of
        {'EXIT',_} -> {failed,V};
        S -> {ok,V,S}
    end.
