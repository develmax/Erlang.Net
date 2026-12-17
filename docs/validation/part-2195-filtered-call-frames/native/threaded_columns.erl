-module(threaded_columns).
-export([walk/3, run/4, describe/2, checked/1]).
-record(bundle,{first,second,bits,items,limit,tail}).
walk(X,Y,[{K,V}|R]) when is_list(K),is_list(V) ->
    pass = visit(X,Y,K,V,stage),
    walk(X,Y,R);
walk(_X,_Y,[]) -> done.
visit(_,_,[],_,stage) -> empty;
visit(_,_,_,_,stage) -> pass.
run(A,B,{U,V,L,T},R) ->
    P = #bundle{first=U,second=V,bits=bit,items=R,limit=L,tail=T},
    {simple(B,P),chain(A,B,P)}.
simple(B,P) ->
    #bundle{items=I,bits=F} = P,
    Product = pair(B,F),
    pair({result,Product},[seen,{items,I}]).
checked(P) ->
    #bundle{items=I,bits=F} = P,
    Product = pair(value,F),
    pair({result,Product},[seen,{items,I}]).
chain(A,B,P) ->
    #bundle{first=U,second=V,bits=F,items=I,limit=L,tail=T} = P,
    Limit = case L of [] -> 3; N -> N end,
    Settings = case {U,V} of
        {[],[]} -> [];
        {_,[]} -> [{left,U}];
        {_,_} -> [{left,U},{right,V}]
    end ++ [extra] ++ T,
    {ready,_} = initialize(start),
    {built,Outer} = combine(convert(A),Limit,Settings),
    {done,Inner} = wrap(Outer,label),
    walk(Outer,Inner,I),
    result(Outer,Inner,pair(B,F),stop).
initialize(X) -> {ready,X}.
convert(A) -> {converted,A}.
combine(_,reject,_) -> rejected;
combine(A,L,S) -> {built,{A,L,S}}.
wrap({_,bad,_},_) -> failed;
wrap(_,Label) -> {done,Label}.
result(A,B,C,D) -> {A,B,C,D}.
pair(A,B) -> {A,B}.
describe(Item,Extra) ->
    Head = seed(),
    "p:" ++ atom_to_list(Head) ++ separator() ++ atom_to_list(Item) ++ ":" ++ Extra.
seed() -> key.
separator() -> "-".
