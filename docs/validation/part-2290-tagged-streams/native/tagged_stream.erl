-module(tagged_stream).
-export([check/1,convert/4,chain/5]).
-record(row,{line,id,data}).
check([{K,D}|T]) when is_atom(K),is_list(D) -> check(T);
check([{K,D}|T]) when is_atom(K),is_function(D,2) -> check(T);
check([X|_]) -> report(invalid,[X,7]),exit(wrong);
check([]) -> ok.
report(Tag,Details) -> put(Tag,Details).
convert([#row{line=N,data=V}=R|T],Defs,Env,Where) ->
    [R#row{data=change(V,N,Defs,Env,Where)}|convert(T,Defs,Env,Where)];
convert([X|T],Defs,Env,Where) -> [X|convert(T,Defs,Env,Where)];
convert([],_,_,_) -> [].
change(V,N,D,E,W) -> [V,N,D,E,W].
chain(S,L,D,E,A) ->
    {Key,S1,L1}=head(S,L),
    {Item,S2,L2}=read(S1,L1),
    A1=merge(Key,Item,L,D,E,A),
    end_stream(S2,L2,D,E,A1).
head([K|T],L) -> {K,T,L+1}.
read(T,L) -> get({T,L}).
merge(K,I,L,D,E,A) -> [K,I,L,D,E|A].
end_stream(S,L,D,E,A) -> {S,L,D,E,A}.
