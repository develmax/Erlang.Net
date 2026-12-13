-module(guard_loops).
-export([route/2,resolve/2,select/2,compare/2,emit/3,notify/3,start/1,compare_node/2]).
route(#{data:=D}=E,{A,K,L}) when (A==keep orelse A==halt) andalso (K==first orelse K==same orelse K==missing) andalso is_list(L) -> pick(K,D,L,select(A,E));
route(E,X)->erlang:error(badarg,[E,X]).
pick(first,#{ids:=I},L,R)->notify(I,L,R);
pick(same,#{ids:=I},I,R)->R;
pick(K,D,_,R)->case maps:is_key(ids,D) of false when K==missing; K==same ->R; _->no end.
select(keep,V)->V;
select(halt,_)->halt.
resolve(#{data:=D}=E,{A,K,L}) when (A==keep orelse A==halt) andalso (K==first orelse K==same orelse K==missing) andalso (L==a orelse L==b)->match(K,D,L,select(A,E));
resolve(E,X)->erlang:error(badarg,[E,X]).
match(K,A,B,R)->case ?MODULE:compare(A,B) of eq when K==same; K==missing->R; neq when K==first; K==missing->R; _->no end.
compare(A,A)->eq;
compare(_,_)->neq.
emit(D,L,V)->A=lists:concat(["a",L,".",L,"b"]),B=lists:concat(["b",L,"c"]),notify(D,A,[V]),notify(D,B,[61]).
notify(A,B,C)->{A,B,C}.
start(K)->case K of left->io:format(""),spawn_link(fun()->ok end);right->io:format(""),spawn_link(fun()->bad end);off->none end.
compare_node(#{meta:=#{pid:=P}},V) when node(P)=/=node()->V;
compare_node(_,_)->skip.
