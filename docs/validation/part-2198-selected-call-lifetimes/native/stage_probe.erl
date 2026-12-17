-module(stage_probe).
-export([assemble/5, require/1]).
assemble(P,Q,fixed,M,_N) ->
    A = choose(P,0,fixed,[{slot,Q},{bits,1 bor 2}]),
    B = keep(4),
    L = item(A,1,label),
    U = keep(8),
    V = keep(U),
    T = item(A,-1,[{v,double(M)},{k,V}]),
    Options = [{bits,2 bor 4}],
    _ = use(B,L,Options),
    _ = use(B,T,[{extra,1},{bits,6}]),
    C = item(A,1,marker),
    D = item(A,2,entry),
    _ = use(B,C,Options),
    _ = use(B,D,Options),
    Id = keep(A),
    Last = wrap_owner(Id,[{parent,A}]),
    keep(Last),
    keep(A),
    {fixed,A,D,T,Last};
assemble(P,Q,Kind,M,N) ->
    Name = case Kind of short -> left; long -> right end,
    Bits = 1 bor 2,
    A = choose(P,0,Name,[{slot,Q},{bits,Bits}]),
    B = keep(4),
    U = keep(8),
    V = keep(U),
    T = item(A,-1,[{k,V}]),
    C = choose(A,note,T,M),
    _ = use(B,C,[]),
    F = fun({K,X}) -> {K,X,A,B} end,
    Inputs = case Kind of short -> [{n,N}]; long -> [{n,N},{x,0}] end,
    Rows = lists:map(F,Inputs),
    {S,Detail} = pair(A),
    _ = use(B,S,[]),
    keep(B), keep(T),
    keep(A),
    Id = keep(A),
    Last = keep(Id),
    keep(Last),
    keep(A),
    {Kind,A,Rows,Detail,T,Last}.
keep(X) -> X.
double(X) -> X*2.
choose(_,_,V,_) -> V.
item(_,_,V) -> V.
use(_,_,_) -> ok.
wrap_owner(_, [{parent,V}]) -> {linked,V}.
pair(A) -> {A,{pair,A}}.
require(Input) -> {_,V}=keep(Input), V.
