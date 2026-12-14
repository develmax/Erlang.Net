-module(protected_prefix).
-export([batch/0, submit/4, echo/4, step/1]).
batch() ->
    try lists:foreach(fun(Item) -> ok = ?MODULE:step(Item) end, [one,two])
    catch _:Reason -> {failed,Reason}
    end.

step(Item) ->
    put(last,Item),
    case get(stop) of Item -> rejected; _ -> ok end.

submit(base,{K,V},Tail,Op) ->
    L = [mark,{option,2}|Tail],
    try ?MODULE:echo(K,V,L,Op) of
        {yes,_}=Y -> Y;
        {no,_}=N -> N
    catch
        exit:{blocked,_} -> {stop,{pair,L}};
        exit:blocked -> {stop,{single,L}}
    end;
submit({extra,End},{K,V},Tail,Op) ->
    L = [mark,{option,2}|Tail] ++ End,
    case catch ?MODULE:echo(K,V,L,Op) of
        {'EXIT',R} -> {stop,{reason,R}};
        {yes,_}=Y -> Y;
        {no,_}=N -> N
    end.

echo(K,V,L,Op) ->
    put(called,Op),
    case Op of
        yes -> {yes,{K,V,L}};
        no -> {no,L};
        tagged -> exit({blocked,42});
        plain -> exit(blocked);
        other -> exit({bad,42});
        thrown -> throw(blocked);
        unknown -> unknown
    end.
