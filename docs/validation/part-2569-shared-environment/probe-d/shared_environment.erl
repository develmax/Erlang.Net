-module(shared_environment).
-export([twice/2,prefix/2,leak/2,nested/2,wrong/1,frame/3]).
twice(A,V) -> F=fun(X) -> {A,X} end, {F(V),F(ok)}.
prefix(L,V) -> T=lists:last(L), F=fun(X)-> {T,X} end, {F(V),F(next)}.
leak(A,V) -> F=fun(X) -> {X,A} end, {F(V),F}.
nested(A,V) -> F=fun(X) -> {A,X} end, G=fun(Y)-> F(Y) end, {G(V),G(next)}.
frame(Key,V,W) ->
    F=fun(Item,Action) ->
        Id=lists:last(Item),
        lists:keyfind(Key,1,[{id,Id},{data,Action}])
    end,
    {F(V,a),F(W,b)}.
wrong(A) -> F=fun(X) -> {A,X} end, F().
