-module(scope_visit).
-export([visit/2,stop/1,open/1]).
-record(block,{args,tail,extra}).
-record(bind,{args,tail,extra}).
-record(loop,{args,tail}).
-record(env,{names,saved}).
-define(ACTIVE(S), S#env.saved =/= off).
visit(#block{args=A}=N,S) ->
    case lists:foldl(fun collect/2,[],A) of
        [] when ?ACTIVE(S) ->
            V=names(A),
            {N,extend(V,S)};
        [] -> {N,S};
        K ->
            V=names(A),
            E=extend(V,S),
            T=add(K,E),
            #env{names=P,saved=Old}=T,
            R=T#env{names=lists:append(V,P),saved={resume,A,K,P,Old}},
            {N#block{args=[]},R}
    end;
visit(#bind{args=A}=N,S) when ?ACTIVE(S) -> {N,extend(names(A),S)};
visit(#loop{args=A}=N,S) when ?ACTIVE(S) -> {N,extend(names(A),S)};
visit(N,S) when ?ACTIVE(S) ->
    case scope_visit:stop(N) of
        true -> done;
        false ->
            case scope_visit:open(N) of
                false -> {N,S};
                true ->
                    X=key(N),
                    Y=values(N),
                    case find(X,Y,S) of
                        {Name,T} -> {make(info(N),Name),T};
                        absent -> {N,S}
                    end
            end
    end;
visit(N,S) -> {N,S}.
collect(skip,A) -> A;
collect(X,A) -> [X|A].
names(A) -> lists:reverse(A).
extend(V,S) -> S#env{names=V}.
add([H|_],S) -> S#env{names=[H]}.
stop(stop) -> true;
stop(bad) -> other;
stop(_) -> false.
open({item,_}) -> true;
open(_) -> false.
key({item,K}) -> K.
values(_) -> [].
find(skip,_,_) -> absent;
find(K,_,S) -> {K,S}.
make(A,B) -> {A,B}.
info(_) -> found.
