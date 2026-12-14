-module(beam_list_flow).
-export([known/1,unknown/1,bound/2,both/3]).
known(L) ->
    Data=[id(X) || X <- L],
    check(Data).
check(Values) when is_list(Values) -> [id(Y)||Y <- Values].
unknown(L) -> guarded(L).
guarded(Values) when is_list(Values) -> [id(Y)||Y <- Values].
id(X)->X.
bound(L,C) -> lists:foldl(fun(X,A)-> [id(X),C|A] end,[],L).
both(L,C,D) -> lists:foldl(fun(X,A)-> [id(X),C,D|A] end,[],L).
