-module(tuple_cases).
-export([fetch/1,retry/1,choose/1,shape/1,identity/1,wrap/1,rows/3,lookup/4,scan/1,leave/1,record/2,split/2,tag/2,update/1,raise_it/1]).
fetch({A,B}=X) when (A bor B) band bnot 15 =:= 0->tag(X,pair);
fetch({A,B,C}=X) when (A bor B bor C) band bnot 255 =:= 0->tag(X,triple);
fetch(X) when is_list(X)->case ?MODULE:retry(X) of {ok,I}->identity(I);_->bad end;
fetch(X) when is_atom(X)->fetch(atom_to_list(X));
fetch(_)->bad.
tag(D,{_,_})->D;
tag(X,K)->{K,X}.
retry(X)->{ok,X}.
choose({q,A,B,C})->
    V=case C of #{key:=yes}->yes;_->no end,
    {q,{kind,V},A,B,C}.
shape(X)->wrap(X).
wrap(X)->record(X,[]).
record(X,Y)->{X,Y}.
identity(X)->X.
rows(K,T,D)->?MODULE:leave([]),case ?MODULE:tag(D,{T,K}) of
    []->false;
    [{_,Value,[H|Rest]}]->lookup(H,Value,Rest,T)
end.
lookup(X,Y,Z,T)->{X,Y,Z,T}.
scan([{{mark,{A,B}}=K,V}|T])->
    try lists:map(fun identity/1,V) of
        R->[{K,R}|scan(T)]
    catch C:E:S->io:format("~w/~w~n",[A,B]),erlang:raise(C,E,S) end;
scan([])->[].
leave(V)->V.
split(I,L)->{Before,[H|After]}=lists:split(I-1,L),[H|Before]++After.
update(M)->?MODULE:identity(maps:without([x],M)).
raise_it(F)->try F() catch _:R:S->erlang:raise(error,R,S) end.
