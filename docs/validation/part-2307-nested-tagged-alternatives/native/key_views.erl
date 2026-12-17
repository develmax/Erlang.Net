-module(key_views).
-export([lookup/1,change/1]).
-record(item,{key,values}).
lookup(L) ->
    case lists:keysearch(data,1,L) of
        {value,{data,{A,B,X}}} -> {A,B,change_value(X)};
        {value,{data,off}} -> disabled;
        {value,{data,_Other}} -> missing;
        false -> missing
    end.
change(#item{key=K,values=L}=R) ->
    case lists:keysearch(data,1,L) of
        {value,{data,V}} -> R#item{key=combine(K,V)};
        false -> R
    end.
change_value(N) -> N+2.
combine(A,B) -> {A,B}.
