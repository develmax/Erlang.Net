-module(product_stack).
-export([run/2, closed/1]).
run(S,K) -> pump(S,[{K,value}]).
closed(S) -> pump(S,[]).
pump([],A) -> lists:reverse([done|A]);
pump(S,A) ->
    case take(S,A) of
        {again,N} -> pump(N,A);
        {T,N} -> pump(id(N),[T|A])
    end.
id(S) -> S.
take([0|T],_) -> {again,T};
take([_|T],A) ->
    Q = case A of
        [{X,_}|_] ->
            case test(X) of
                false -> {a,1};
                true -> {b,2}
            end;
        _ -> {c,3}
    end,
    {Q,T}.
test(a) -> true;
test(b) -> true;
test(_) -> false.
