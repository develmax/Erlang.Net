-module(nested_reference).
-export([run/2,fetch/2]).
-record(box,{id,content}).
-record(node,{link,data}).
-record(next,{meta,key,value}).
run(A,B) ->
    #box{content=C} = ?MODULE:fetch(A,B),
    case C of
        #node{link=#next{key=K,value=V}} -> run(K,V);
        #node{} -> C
    end.
fetch(missing,_) -> missing;
fetch(A,B) -> #box{id=A,content=B}.
