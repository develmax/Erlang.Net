-module(pair_slots).
-export([pair/1,shift/2,keep/2,wide/1,funpair/1,mixed/1,split/2,plain/1,wide2/1,recursive/1]).
pair({A,B}) -> join(A,B).
shift(P,{A,B}) -> join(P,A,B).
keep(P,{A,B}=T) -> join(P,A,B,T).
wide({rec,A,_,B}) -> join(A,B).
funpair(X) -> lists:map(fun({A,B}) -> join(A,B) end,X).
mixed({A,B}) -> join(A,B);
mixed(_) -> no.
split(P,{A,B}) -> join(P,A,B);
split(_,_) -> no.
plain({A,B}) -> lists:zip(A,B).
wide2({rec,A,_,B}) -> lists:zip(A,B);
wide2(_) -> no.
unwrap({_,Rest}) -> unwrap(Rest);
unwrap(Other) -> Other.
recursive(X) -> unwrap({start,X}).
join(A,B) -> {A,B}.
join(P,A,B) -> {P,A,B}.
join(P,A,B,T) -> {P,A,B,T}.
