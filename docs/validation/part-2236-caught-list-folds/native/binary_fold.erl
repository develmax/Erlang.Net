-module(binary_fold).
-export([run/2,apply_one/3]).
-record(info,{id,mod,args,version}).
run(#info{}=C,L) when length(L) >= 0 -> catch collect(C,L,0,[]).
collect(_,[],N,S) -> {N,lists:reverse(S)};
collect(#info{mod=M,args=A,version=V}=C,[X|T],N,S) ->
    case catch M:apply_one(A,V,X) of
        {ready,B} when is_binary(B) -> collect(C,T,N+byte_size(B),[B|S]);
        {'EXIT',{undef,_}} -> throw({failure,missing});
        {failure,missing}=D -> throw(D);
        {failure,R} -> note(C#info.id),throw({failure,{M,apply_one,[A,X],R}});
        Other -> note(C#info.id),throw({failure,{M,apply_one,[A,X],Other}})
    end.
apply_one(_,_,X) -> X.
note(X) -> put(event,X).
