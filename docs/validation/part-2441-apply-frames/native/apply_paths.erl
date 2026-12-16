-module(apply_paths).
-export([run/3,read/3,combine/2,guarded/3]).
run(_,[],_) -> empty;
run(X,L,native) -> lists:append(X,L);
run(X,L,Cb) -> Cb:combine(X,L).
read(_,[],_) -> {ok,[]};
read(X,L,reverse) -> lists:reverse(X,L);
read(X,L,Cb) -> Cb:combine(X,L).
combine(X,Y) -> {X,Y}.
guarded(X,L,Cb) ->
    K = save(X),
    case Cb of
        native -> lists:append(K,L);
        _ -> Cb:combine(K,L)
    end.
save(X) -> put(last,X),X.
