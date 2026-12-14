-module(product_probe).
-export([choose/2,suffix/1,direct/2,wrapped/1,build/2,unknown/1]).
choose(X,M) ->
    case pair(X) of
        {bad,E} -> {bad,E};
        {[7|T],A} ->
            {Z,N}=parts(T,[]),
            {Z,A,list_to_integer(N)};
        {R,A} when M==first -> {R,A,11};
        {R,A} when M==second -> {R,A,22}
    end.
pair(X) -> {X,ok}.
parts(T,A) -> {A,T}.
suffix(X) ->
    case initial(X) of
        {bad,E} -> {bad,E};
        {[],[]} -> {default,[]};
        {[4|T],A} ->
            case transform(T,[]) of
                {bad,E} -> {bad,E};
                S -> {A,[4|S]}
            end;
        {[6|T],A} ->
            case transform(T,[]) of
                {bad,E} -> {bad,E};
                S -> {A,[6|S]}
            end;
        {[],A} -> {A,[]}
    end.
initial(none) -> {[],[]};
initial(X) -> {X,keep}.
transform([],_) -> {bad,empty};
transform(T,_) -> lists:reverse(T).
direct([8,9|T],M) ->
    case triple(T,M) of
        {L,A,B} ->
            case suffix(L) of
                {bad,E} -> {bad,E};
                {Y,Z} -> {M,A,B,Y,Z}
            end;
        {bad,E} -> {bad,E}
    end;
direct(_,_) -> failed.
triple([0],_) -> {bad,zero};
triple(L,M) -> {L,M,found}.
wrapped(X) -> stage(X,extra).
stage([2|T],M) ->
    case pair(T) of
        {bad,E} -> {bad,E};
        {P,Q} ->
            case triple(P,M) of
                {L,A,B} ->
                    case initial(L) of
                        {bad,E} -> {bad,E};
                        {[],[]} -> {M,Q,A,B,none};
                        {[],Z} -> {M,Q,A,B,Z}
                    end;
                {bad,E} -> {bad,E}
            end
    end.
build(X,M) ->
    case fields(X) of
        [F,G] ->
            {U,V}=pair(F),
            {C,A,B}=triple(G,M),
            {D,P}=pair(C),
            H=tail(D),
            {M,U,V,A,B,P,H};
        [G] ->
            {C,A,B}=triple(G,M),
            {D,P}=pair(C),
            H=tail(D),
            {M,left,right,A,B,P,H}
    end.
fields(X) -> X.
tail(D) -> D.
unknown(X) -> case fields(X) of {bad,E} -> {bad,E}; {A,B} -> {B,A} end.
