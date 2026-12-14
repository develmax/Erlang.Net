-module(pair_probe).
-export([classify/1,pick/1,step/2,fold/2,unsafe/2,open/1,partition/3,overlap/3]).
classify(X) ->
    case category(X) of
        {red,A} -> apply_one(A,red);
        {blue,A} -> apply_one(A,blue);
        {gray,A} -> apply_two(A,gray);
        {skip,A} -> {skip,A};
        {K,V} -> {K,V}
    end.
category([0|T]) -> category(T);
category([H|T]) -> {list_to_atom([H|T]),T};
category(_) -> {skip,empty}.
apply_one(A,B) -> {one,B,A}.
apply_two(A,B) -> {two,B,A}.
pick(X) ->
    case split(X) of
        [A,B] -> {A,B};
        [A] -> {A,missing}
    end.
split(X) -> X.
step([1|T],A) ->
    {U,V}=pair(T,[2|A]),
    deliver(U,V);
step(X,A) ->
    case pair(X,A) of
        {[3|T],S} ->
            {U,V}=pair(T,[4|S]),
            deliver(U,V);
        {R,S} -> {R,S}
    end.
pair(X,Y) -> {X,Y}.
deliver(X,Y) -> {got,X,Y}.
fold(X,A) ->
    case pair(X,[]) of
        {[7|T],V} -> fold(T,[[stop],V|A]);
        {R,V} -> {R,lists:reverse(lists:append([V|A]))}
    end.
unsafe([1|T],A) ->
    {U,V}=unknown(T,[2|A]),
    deliver(U,V);
unsafe(X,A) ->
    case pair(X,A) of
        {[3|T],S} ->
            {U,V}=pair(T,[4|S]),
            deliver(U,V);
        {R,S} -> {R,S}
    end.
unknown([],_) -> no;
unknown(T,A) -> {T,A}.
open(X) ->
    case external_tag(X) of
        {red,A} -> apply_one(A,red);
        {blue,A} -> apply_one(A,blue);
        {gray,A} -> apply_two(A,gray);
        {K,V} -> {K,V}
    end.
external_tag(X) -> {X,1}.
partition([],A,B) -> {lists:reverse(B),lists:reverse(A)};
partition(["aa"++V|T],A,B) -> partition(T,[{one,V}|A],B);
partition(["ab"++V|T],A,B) -> partition(T,[{two,V}|A],B);
partition(["cd"|T],A,B) -> partition(T,[{three,""}|A],B);
partition([H|T],A,B) -> partition(T,[A],[H|B]).
overlap([],A,B) -> {lists:reverse(B),lists:reverse(A)};
overlap(["a"++V|T],A,B) -> overlap(T,[{one,V}|A],B);
overlap(["ab"++V|T],A,B) -> overlap(T,[{two,V}|A],B);
overlap([H|T],A,B) -> overlap(T,[A],[H|B]).
