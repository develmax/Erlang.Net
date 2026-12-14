-module(key_effect).
-export([eval/1]).
eval(M) when is_map_key(stop,M) -> erase_flag(flag), done(ok);
eval(M) ->
    M1=case is_map_key(a,M) andalso lists:all(fun(X)->is_integer(X) end,maps:get(a,M)) of
        true -> M#{b=>1};
        false -> M
    end,
    case maps:get(t,M1,none) of
        x -> {x,M1};
        y -> {y,M1};
        _ -> {z,M1}
    end.
erase_flag(Key) -> erlang:erase(Key).
done(X) -> {done,X}.
