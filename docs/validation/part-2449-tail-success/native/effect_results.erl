-module(effect_results).
-export([run/1,other/1]).
run({Tag,Mode}) when is_atom(Tag) ->
    Key={Tag,event,2},
    case Mode of
        absent -> ignore;
        [] ->
            finish(log(Key)),
            finish(log(Key)),
            finish(log(done));
        Values when is_list(Values) ->
            finish(log(Key)),
            finish(log(Key,Mode)),
            finish(log(Key)),
            finish(log(Key,Mode)),
            finish(log(done));
        X -> run(convert({Tag,X}))
    end,
    saved.
log(T) -> put(latest,T), {ok,T}.
log({stop,_,_},_) -> {error,stop};
log(K,V) -> put(data,{K,V}), {ok,K}.
finish({ok,_}) -> saved;
finish({error,E}) -> exit(E).
convert({A,X}) -> {A,[X]}.
other({Tag,Mode}) when is_atom(Tag) ->
    Key={Tag,event,2},
    case Mode of
        absent -> ignore;
        [] -> wrong(log(Key)),wrong(log(Key)),wrong(log(done));
        Values when is_list(Values) -> wrong(log(Key)),wrong(log(Key,Mode)),wrong(log(done));
        X -> other(convert({Tag,X}))
    end,
    saved.
wrong({ok,X}) -> X;
wrong({error,_}) -> saved.
