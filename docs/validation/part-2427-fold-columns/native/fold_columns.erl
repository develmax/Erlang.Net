-module(fold_columns).
-export([run/2,step/2,find/4,fields/2]).
run(Row,Ops) ->
    Fields=fold_columns:fields(row,keys),
    Defs=lists:zip(Fields,tl(tuple_to_list(Row))),
    Unset=maps:from_list([{K,true} || K <- lists:droplast(Fields)]),
    {Pairs,_}=lists:foldl(fun step/2,{Defs,Unset},Ops),
    {row,_,_,_}=list_to_tuple([row|[V || {_,V} <- Pairs]]).
fields(row,keys) -> [a,b,c].
step({K,V},{Pairs,Unset}) ->
    case Unset of
        #{K := true} ->
            {lists:keyreplace(K,1,Pairs,{K,tag(K,inc(V))}),maps:remove(K,Unset)};
        _ -> throw({{bad},{{duplicate,K}}})
    end.
inc(N) -> N+1.
tag(K,V) -> {K,V}.
find(Id,Rows,Ids,A) ->
    Any=lists:member(10,Ids),
    {item,_,X}=lookup(Id,Rows),
    join(Any orelse 10 == Id orelse lists:member(Id,Ids),Id,X,A).
lookup(Id,Rows) ->
    case lists:keyfind(Id,2,Rows) of
        {item,_,_}=T -> T;
        false -> throw({{missing},{{key,Id}}})
    end.
join(B,I,X,A) -> {B,I,X,A}.
