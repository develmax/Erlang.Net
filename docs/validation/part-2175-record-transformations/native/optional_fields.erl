-module(optional_fields).
-export([pairs/2, ordered/2, modes/2, box/2, row/2, compact/2, one/2, checked/2, bundle/2, named/2, whole/2, aliases/2, alternative/2]).
-record(boxed, {value}).
-record(cells, {first,choice,rest}).
-record(compact, {left,right}).
pairs(skip,_) -> skip;
pairs({Tag,V},S) ->
    R = case Tag of
        one -> cv(V,S);
        many when is_list(V) andalso V =/= [] -> [cv(X,S) || X <- V]
    end,
    {Tag,R}.
ordered({Tag,V},S) ->
    R = case Tag of
        many when is_list(V) -> [cv(X,S) || X <- V];
        many -> cv(V,S)
    end,
    {Tag,R}.
modes(skip = T,_) -> T;
modes(V,_) -> case V of green -> green; red -> red; blue -> blue end.
box(skip,_) -> skip;
box({fixed,V},_) ->
    U = case V of a -> a; b -> b; c -> c end,
    {fixed,U};
box({value,V},S) ->
    U = cv(V,S),
    {value,U}.
row(skip,_) -> skip;
row(#cells{first=A,choice=B,rest=C},S) ->
    X = case A of none -> none; _ -> cv(A,S,1,5) end,
    Y = case B of none -> none; true -> true; false -> false end,
    Z = case C of none -> none; _ -> [cv(T,S) || T <- C] end,
    #cells{first=X,choice=Y,rest=Z}.
compact(skip,_) -> skip;
compact({compact,P},S) ->
    case cut(P,[]) of
        [A,B] -> X = cv(A,S,1,9), Y = cv(number(B),S), #compact{left=X,right=Y}
    end;
compact(#compact{left=A,right=B},S) ->
    X = cv(A,S,1,9), Y = cv(B,S),
    P = wrap(joined(k,[X,Y])),
    {compact,P}.
joined(K,[X,Y]) -> {K,X,Y}.
wrap(P) -> P.
number(B) -> B+1.
cut(P,_) -> P.
cv(V,S) -> {V,S}.
cv(V,S,A,B) -> {V,S,A,B}.
one(skip,_) -> skip;
one(#boxed{value=X},S) -> #boxed{value=cv(X,S)}.
checked(#boxed{value=X},S) ->
    Y = case X of stop -> stop; _ -> cv(X,S) end,
    #boxed{value=Y}.
bundle({single,A,B},S) ->
    Y = case B of stop -> stop; _ -> cv(B,S) end,
    {single,cv(A,S),Y}.
named({pair,A,B},S) ->
    X = case A of stop -> stop; _ -> cv(A,S) end,
    Y = case B of stop -> stop; _ -> cv(B,S) end,
    {pair,X,Y}.
whole({Tag,X},S) ->
    case Tag of
        old -> {old,constant(X,S)};
        new -> {new,cv(X,S)}
    end.
constant(_,_) -> retired.
aliases({x,nil}=T,_) -> T;
aliases({y,nil}=T,_) -> T;
aliases({z=K,V},S) -> {K,cv(V,S)}.
alternative({x,nil}=T,_) -> T;
alternative({x=K,V},S) -> {K,cv(V,S)};
alternative({y,nil}=T,_) -> T.
