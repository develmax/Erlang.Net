-module(tree_fold).
-export([walk/2,rebuild/2]).
-record(branch,{meta,left,right}).
-record(wrap,{meta,path,item}).
-record(box,{meta,children}).
-record(leaf,{meta,src,item,id}).
-record(group,{meta,id,children,flags}).
walk(#box{children=Items},Acc) ->
    Next=visit(box,Items,Acc),
    lists:foldl(fun walk/2,Next,Items);
walk(#branch{left=L,right=R},Acc) ->
    Next=visit(branch,[L,R],Acc),
    walk(R,walk(L,Next));
walk(#wrap{item=Item},Acc) -> walk(Item,Acc);
walk(#group{children=Items},Acc) -> lists:foldl(fun walk/2,Acc,Items);
walk(#leaf{item=Item},Acc) -> walk(Item,Acc);
walk(_,Acc) -> Acc.
visit(Tag,Items,Acc) -> [{Tag,length(Items)}|Acc].
rebuild(#box{meta=A,children=Items}=T,Acc) ->
    {New,Next}=lists:mapfoldl(fun rebuild/2,Acc,Items),
    finish(box,Items,A,T#box{children=New},Next);
rebuild(#branch{meta=A,left=L,right=R}=T,Acc) ->
    {X,N1}=rebuild(L,Acc),
    {Y,N2}=rebuild(R,N1),
    finish(branch,[L,R],A,T#branch{left=X,right=Y},N2);
rebuild(#wrap{item=Item}=T,Acc) ->
    {X,N}=rebuild(Item,Acc),
    {T#wrap{item=X},N};
rebuild(#group{children=Items}=T,Acc) ->
    {New,N}=lists:mapfoldl(fun rebuild/2,Acc,Items),
    {T#group{children=New},N};
rebuild(#leaf{item=Item}=T,Acc) ->
    {X,N}=rebuild(Item,Acc),
    {T#leaf{item=X},N};
rebuild(Item,Acc) -> {Item,Acc}.
finish(Tag,Items,Meta,T,Acc) -> {T,[{Tag,length(Items),Meta}|Acc]}.
