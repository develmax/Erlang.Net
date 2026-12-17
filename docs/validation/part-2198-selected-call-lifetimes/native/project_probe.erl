-module(project_probe).
-export([choose/1, collect/2, update/2, build/3, attach/4]).
-record(state,{target,items}).
choose([{Btn,Op}|T]) ->
    case read(Btn) of
        true -> Op;
        false -> choose(T)
    end.

collect([{Entry,Kind}|Rest],Acc) ->
    Text = read(Entry),
    case parse(Text) of
        {valid,[{Kind,_Index,V}],_End} -> collect(Rest,[V|Acc]);
        _Failure -> invalid
    end;
collect([],Acc) -> lists:reverse(Acc).
read(X) -> X.
parse(V) -> V.

update(State,Pairs) ->
    Names = lists:map(fun([K,V]) -> finish(pair(item,[K,V])) end,Pairs),
    confirm(State#state.target, Names),
    State#state{items=Pairs}.
pair(item,[K,V]) -> {K,V}.
finish(X) -> {done,X}.
confirm(valid,[{done,{a,b}}]) -> ok;
confirm(_,_) -> throw(unexpected).

build(A,B,D) ->
    C = leaf(A,-2),
    R = attach(A,B,C,D),
    {R,C}.
leaf(A,-2) -> {child,A}.
attach(A,B,C,D) ->
    Root = root(8),
    Text = text(A,-3,B),
    Border = {margin,4},
    Mask = 1 bor 2 bor 4,
    _ = add(Root,Text,[{mask,Mask},Border]),
    _ = add(Root,C,[{mask,Mask bor 16},Border]),
    apply_value(C,convert(D)),
    Root.
root(N) -> {root,N}.
text(bad,_,_) -> throw(first);
text(A,-3,B) -> {text,A,B}.
add({root,8},{text,_,_},[{mask,7},{margin,4}]) -> ok;
add({root,8},{child,_},[{mask,23},{margin,4}]) -> ok;
add(_,_,_) -> throw(second).
convert(bad) -> throw(third);
convert(X) -> {converted,X}.
apply_value({child,_},{converted,v}) -> ok;
apply_value(_,_) -> throw(last).
