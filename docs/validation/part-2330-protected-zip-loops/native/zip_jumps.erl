-module(zip_jumps).
-export([reduce/6,walk/3]).
reduce(_,[],[],4,[1|Xs],_) -> lists:reverse(Xs);
reduce(A,Xs,Ys,0,Acc,M) ->
    reduce(A,Xs,Ys,4,[1|Acc],M);
reduce(A,[X|Xs],[Y|Ys],N,Acc,_) ->
    case catch read(A,X,Y,N,Acc) of
        {'EXIT',B} -> exit(B);
        {true,R,B} when length(Xs) =:= 0 ->
            finish(Ys,insert(R,B));
        {Tag,R,B} ->
            reduce(A,Xs,Ys,R,B,Tag);
        {true,B} when length(Xs) =:= 0 ->
            finish(Ys,B);
        {Tag,B} ->
            reduce(A,Xs,Ys,4,[1|B],Tag)
    end;
reduce(A,[[]],Y,N,B,F) when length(Y)>0 ->
    exit({empty,{A,Y,N,B,F}});
reduce(A,[],Y,N,B,false) when length(Y)>0 ->
    exit({short,{A,Y,N,B}}).
read(_,stop,_,_,_) -> exit(stop);
read(_,finish,Y,_,B) -> {true,Y,B};
read(_,done,_,_,B) -> {true,B};
read(_,more,_,_,B) -> {false,B};
read(_,_,_,N,B) -> {false,N,B}.
insert(R,B) -> [R|B].
finish(Y,B) -> {Y,B}.
walk(X,Y,N) -> step(X,Y,1,N).
step([],[],_,_) -> [];
step([H|T],[V|Vs],I,N) ->
    case catch classify(H,V,N-V,
                        length(T)) of
        {'EXIT',{R,Info}} -> exit({R,{I,Info}});
        none ->
            step(T,Vs,I+1,N-V);
        {add,X} ->
            [X|step(T,Vs,I+1,N-V)];
        {stop,X} -> [X];
        Else -> exit({other,Else})
    end;
step(L,[],I,N) -> exit({missing,{L,I,N}});
step(L,V,I,N) -> exit({bad,{L,V,I,N}}).
classify(skip,_,_,_) -> none;
classify(last,V,_,_) -> {stop,V};
classify(error,V,_,_) -> exit({fail,V});
classify(other,_,_,_) -> invalid;
classify(_,_,N,_) -> {add,N}.
