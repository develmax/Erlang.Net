-module(field_order).
-export([run/2,known/2,checked/2,both/2,reverse/2,mixed/2,trip/3]).
-record(cell,{key,tail}).
run(X,V) -> pair(X,#cell{key=V}).
pair(#cell{key=A},#cell{key=B}) -> combine(A,B).
known(V,X) -> other(#cell{key=V},X).
other(#cell{key=A},#cell{key=B}) -> combine(A,B).
checked(#cell{key=A},#cell{key=B}) -> combine(A,B).
both(A,B) -> proven(#cell{key=A},#cell{key=B}).
proven(#cell{key=A},#cell{key=B}) -> combine(A,B).
reverse(#cell{key=A},#cell{key=B}) -> combine(B,A).
mixed(X,V) -> distinct(X,#cell{tail=V}).
distinct(#cell{key=A},#cell{tail=B}) -> combine(A,B).
trip(X,V,Y) -> three(X,#cell{key=V},Y).
three(#cell{key=A},#cell{key=B},#cell{key=C}) -> combine3(A,B,C).
combine(A,B) -> {A,B}.
combine3(A,B,C) -> {A,B,C}.
