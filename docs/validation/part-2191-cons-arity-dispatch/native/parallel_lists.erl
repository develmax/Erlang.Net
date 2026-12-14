-module(parallel_lists).
-export([build/4, attach/3, unchecked/4]).
build([],[],_,Rest) -> Rest;
build(Ids,Terms,Render,Rest) ->
    Adapter = fun(Term) ->
        fun(Table) -> Render(Term,[{layer,Table,Table}|Rest]) end
    end,
    Cells = collect(Ids,Terms,Adapter,#{}),
    [{layer,Cells,Cells}|Rest].

collect([Id|Ids],[Item|Terms],G,Acc) ->
    collect(Ids,Terms,G,maps:put(Id,G(Item),Acc));
collect([],[],_,Acc) -> Acc.

attach([Id|Ids],[Item|Terms],Acc) ->
    attach(Ids,Terms,maps:put(Id,Item,Acc));
attach([],_,Acc) -> Acc.

unchecked([Id|Ids],[Item|Terms],G,Acc) ->
    unchecked(Ids,Terms,G,maps:put(Id,G(Item),Acc));
unchecked([],[],_,Acc) -> Acc.
