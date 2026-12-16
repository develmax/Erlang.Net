-module(fold_cases).
-export([wrap/1,check/2,escape/2,direct/2,dispatch/2,apply_all/3,from/2,collect/2,strict/1]).
wrap(Key)->push(Key,{[],sets:new()}).
push(K,{Stack,State}=Pair)->case sets:is_element(K,State) of true->Pair;false->{[K|Stack],sets:add_element(K,State)} end.
check(K,Input)->unchecked(K,Input).
unchecked(K,{Stack,State}=Pair)->case sets:is_element(K,State) of true->Pair;false->{[K|Stack],sets:add_element(K,State)} end.
escape(K,{Stack,State}=Pair)->case sets:is_element(K,State) of true->Pair;false->{[K|Stack],sets:add_element(K,State)} end.
dispatch(Arg,{Tag,_}=Data) when Tag==one->direct(Arg,Data);
dispatch(Arg,{Tag,_}=Data) when Tag==two->direct(Arg,Data);
dispatch(_,Bad)->{error,{unrecognized,Bad}}.
direct(A,B)->{B,A}.
apply_all({call,M},A,L)->[M:from(E,A)||E<-L].
from(X,Y)->{X,Y}.
collect(M,L)->[M:from(E,E)||E<-L].
strict(L)->[{A,B}||{item,A,B}<:-L].
