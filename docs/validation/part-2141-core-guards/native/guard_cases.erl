-module(guard_cases).
-export([series/1,emit/1,raw/1,ending/2,report/1,pass/2,flags/1,no_fold/1,read/1]).
series(T)->C="["++lists:concat([lists:last([test]),"c"])++"] "++emit(T),pass({tag,C},[foo]).
emit(T)->erlang:atom_to_list(T).
raw(T)->C="["++lists:concat([lists:last([test]),"c"])++"] "++T,pass({tag,C},[foo]).
pass(X,Y)->{X,Y}.
ending(Reason,State)->report([{a,b,3},State|[self(),Reason]]),done.
report(L)->put(log,L).
flags(F)->A=F band 2>0,B=F band 8>0,C=F band 16>0,[{one,A},{two,B},{three,C}].
no_fold(F)->A=F band 2>0,B=F band 8>0,C=F band 16>0,[{one,C},{two,B},{three,A}].
read([Id,Choice])->P=case os:type() of {win32,_}->emit(Id);O->exit({bad,O}) end,
 Q=case Choice of {a,b,[_]}->V=lists:last([ok]),{a,b,[V]};_->Choice end,
 {ok,{state,P,Q}}.
