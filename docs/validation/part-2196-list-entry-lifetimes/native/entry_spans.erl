-module(entry_spans).
-export([split/1,loose/2,run/4,choose/0,work/1]).
split(A) ->
    L = atom_to_list(A),
    {prefix(45,L),suffix(45,L)}.
prefix(_,[]) -> [];
prefix(X,[X|_]) -> [];
prefix(X,[Y|T]) -> [Y|prefix(X,T)].
suffix(_,[]) -> [];
suffix(X,[X|T]) -> T;
suffix(X,[_|T]) -> suffix(X,T).
loose(_,[]) -> [];
loose(X,[X|T]) -> T;
loose(X,[_|T]) -> loose(X,T).
run(Initial,B,C,D) ->
    X = case ?MODULE:choose() of
        a -> first(Initial);
        b -> first(second(Initial));
        c -> exit(denied)
    end,
    Value = list_to_atom(lists:concat([B,"-",X])),
    case ?MODULE:work(Value) of
        go -> finish(X,B,Value,C,D);
        stop -> {missing,{key,Value}}
    end.
choose() -> get(choice).
first(S) -> S.
second(S) -> S++"x".
work(_) -> get(status).
finish(X,B,V,C,D) -> {X,B,V,C,D}.
