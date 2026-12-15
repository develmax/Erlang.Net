-module(project_fields).
-record(box,{value}).
-record(inner,{left,right}).
-record(key,{a,b}).
-export([extract/1,compare/2,relay/1]).
extract(#box{value=B}) ->
    I=B#box.value,
    Flag=I#inner.left#box.value,
    V=I#inner.right,
    case {V,Flag} of
        {#key{},on} -> V;
        {_,_} -> {V,Flag}
    end.
compare(#inner{}=I,A) -> check(I,A).
check(I,A) ->
    #inner{left=L,right=R}=I,
    B=project_fields:relay(R),
    case {A,B} of
        {none,_} -> {ok,L,[]};
        {A,none} when is_binary(A) -> {ok,L,[missing]};
        {A,A} -> {ok,L,[]};
        _ -> {error,different}
    end.
relay(V) -> V.
