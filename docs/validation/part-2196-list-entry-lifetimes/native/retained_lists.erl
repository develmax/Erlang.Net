-module(retained_lists).
-export([take/1, flat/0, missing/0, choose/0, wrap/1, bundle/3]).
take([]) -> [];
take([stop|_]) -> [];
take([H|T]) -> [H|take(T)].
read_key(valid) -> {found,[[alpha]]};
read_key(extra) -> {found,[[alpha,beta]]}.
flat() ->
    case read_key(valid) of
        {found,[[X]]} -> X;
        _Else -> fallback
    end.
missing() ->
    case read_key(extra) of
        {found,[[X]]} -> X;
        _ -> fallback
    end.
choose() ->
    A = case read_key(valid) of {found,[[X]]} -> X; _ -> fallback end,
    case test_choice(A) of
        absent -> {fail,absent};
        B -> {success,B}
    end.
test_choice(alpha) -> beta;
test_choice(_) -> absent.
probe("a") -> join;
probe(_) -> keep.
wrap([V]) -> "[" ++ V ++ "]";
wrap([V,H|T]) ->
    case probe(V) of
        join -> wrap([V ++ "-" ++ H|T]);
        _ -> "[" ++ V ++ "]" ++
             lists:flatten(lists:map(fun(X) -> [":",X] end, [H|T]))
    end.
bundle(Key,A,B) ->
    First = mark(B),
    Result = pieces([First,self(),middle(),A,self(),Key]),
    case suffix($:,symbol(self())) of
        Key -> {same,Result};
        _ -> case choose() of
            {success,Field} -> {different,keep([Field,Key,Result])};
            Other -> Other
        end
    end.
symbol(P) when is_pid(P) -> "x:y".
pieces([First,P,M,A,Q,K]) when is_pid(P), P =:= Q -> {First,M,A,K}.
mark(B) -> {initial,B}.
middle() -> center.
keep(V) -> V.
suffix(_,[]) -> [];
suffix(C,[C|R]) -> R;
suffix(C,[_|R]) -> suffix(C,R).
