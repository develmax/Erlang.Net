-module(closure_paths).
-export([post/1,save/2,store/2,empty/0,fold/1,run/2,child/2,reduce/2,build/2,alternate/2,fetch/1,reverse/1,probe/1,spawn_one/2,echo/1,closed/1,live/1,branch/3]).
empty()->#{}.
fold([C|Cs]) when C>=3 andalso C=<8->[C+7|Cs];
fold(L)->L.
run(N,S)->fun(X)->case X of
    0->[];
    1->[?MODULE:live(fun()->reduce(N,S-1) end)];
    _->T=?MODULE:live(fun()->reduce(N,S div X) end),?MODULE:child(X,T)
end end.
child(X,T)->{X,T}.
reduce(A,B)->{A,B}.
live(F)->F().
build(A,7)->?MODULE:echo([?MODULE:echo(A),?MODULE:empty()]);
build(A,B)->?MODULE:echo([{a,reduce(child(1,B),reduce(A,B))},{b,child(B,?MODULE:empty())},{c,reduce(A,1)}]).
alternate(A,B)->fun(X)->fun()->reduce(B,X div A) end end.
fetch(N)->case binary_to_term(<<131,97,N:8>>) of
    none->none;
    V->case hd(atom_to_list(V)) of
        90 when N>2->fetch(N-1);
        90->bad;
        _->V
    end
end.
reverse(X)->lists:reverse(X).
probe(X)->case ?MODULE:branch(k,X,[]) of
    {ok,K}->Extra=?MODULE:echo(K),{v,K,Extra};
    T->T
end.
branch(_,X,_)->X.
spawn_one(A,B)->V={data,A,B},spawn_link(fun()->echo(V) end).
echo(V)->V.
closed(X)->?MODULE:echo(?MODULE:child(?MODULE:child(1,X-2),fun(Y)->echo(Y) end)).
post(To)->To!{self(),start},save(To,[]).
save(To,Args)->{To,Args}.
store(Fd,Data)->try
    V=erlang:iolist_to_iovec(Data),
    save(Fd,[put,V])
catch error:badarg->{error,badarg} end.
