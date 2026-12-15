-module(reverse_tags).
-export([walk/4,other/4]).
walk(A,B,C,[D|Ds]) ->
    case next(A,B,C,D) of
        {go,_,U,F} -> walk(A,U,5,[1,F|Ds]);
        {last,V,F} -> {V,[F|Ds]};
        {done,F} -> {[F|Ds]}
    end.
next(_,{again,X},_,D) -> {go,unused,X,D};
next(_,stop,C,D) -> {last,C,D};
next(_,done,_,D) -> {done,D};
next(_,_,_,_) -> exit(no_choice).
other(A,B,C,[D|Ds]) ->
    case alt(A,B,C,D) of
        {go,_,U,F} -> other(A,U,5,[1,F|Ds]);
        {last,V,F} -> {V,[F|Ds]};
        {done,F} -> {[F|Ds]}
    end.
alt(_,{again,X},_,D) -> {go,unused,X,D};
alt(_,stop,C,D) -> {last,C,D};
alt(_,done,_,D) -> {done,D};
alt(_,_,_,D) -> {unexpected,D}.
