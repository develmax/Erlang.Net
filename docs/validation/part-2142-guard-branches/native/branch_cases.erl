-module(branch_cases).
-export([check/2,order/2,format/3,closed/2,read/1,open/1,prepare/1,walk/2,walk_unknown/2,one/1]).
-record(slot,{port,callback,flag}).
check(a,V) when V==true; V==false -> true;
check(b,V) -> io_lib:printable_list(V);
check(c,{K,L}) when is_atom(K),is_list(L) -> true;
check(d,V) -> io_lib:printable_list(V);
check(_,_) -> false.
order(a,V) when V==true; V==other -> true;
order(c,{K,L}) when is_atom(L),is_list(K) -> true;
order(_,_) -> false.
closed(A,B) -> {make(first,A,B),make(second,A,B)}.
make(M,A,B) -> P=lists:last(["pre"]), S=case M of first->"x";second->"y" end,P++"/"++S++A++" "++B.
format(M,A,B) -> P=lists:last(["pre"]), S=case M of first->"x";second->"y" end,P++"/"++S++A++" "++B.
read(X) -> update(#slot{flag=X}).
update(S) -> P=lists:last([key]), C=case lists:last([{one,two,old}]) of
 {one,two,_}->T=lists:last([value]),{one,two,[T]}; V->V end,
 {on,S#slot{port=P,callback=C}}.
open(S) -> P=lists:last([key]), C=case lists:last([{one,two,old}]) of
 {one,two,_}->T=lists:last([value]),{one,two,[T]}; V->V end,
 {on,S#slot{port=P,callback=C}}.
one(L)->[V||[V]<-walk(L,[])].
prepare(T) -> case T of {ok,X}->X; {fail,E}->exit(E) end.
walk([],R)->R;
walk([X|Xs],R)->case lists:member(X,Xs) of true->walk(Xs,R);false->walk(Xs,[X|R]) end.
walk_unknown(L,R)->[X||X<-walk(L,R)].
