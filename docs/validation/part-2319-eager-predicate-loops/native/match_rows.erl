-module(match_rows).
-export([scan/4,choose/1,probe/2,equals/2]).
-record(item,{key,value,starts,ends,extra}).
-record(key,{algorithm,first,second,id}).
-record(algorithm,{name,extra}).
scan(_,_,_,[]) -> {error,missing};
scan(A,B,N,[#item{key=#key{algorithm=Alg}=K}=H|T]) ->
    #item{starts=Start,ends=End}=H,
    Mode=match_rows:choose(Alg#algorithm.name),
    Same=N == K#key.id,
    P=equal(match_rows:probe(Mode,A),K#key.first),
    Q=equal(match_rows:probe(Mode,B),K#key.second),
    case Same andalso P andalso Q andalso
        fresh(Start) == ok andalso valid(End) == ok of
        true -> {ok,H};
        false -> scan(A,B,N,T)
    end;
scan(A,B,N,[_|T]) -> scan(A,B,N,T).
equal(X,Y) -> match_rows:equals(X,Y).
equals(_,bad) -> other;
equals(X,Y) -> X==Y.
choose(M) -> M.
probe(M,X) -> self() ! {M,X}, X.
fresh(yes) -> ok;
fresh(_) -> {error,old}.
valid(no) -> {error,early};
valid(_) -> ok.
