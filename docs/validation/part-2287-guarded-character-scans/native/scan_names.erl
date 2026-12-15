-module(scan_names).
-export([read/2,tail/3,skip/3]).
read(S,N) -> first(S,[],N).
first([C|S],A,N) when C>=97,C=<122 -> tail(S,[C|A],N);
first([C|S],A,N) when C>=65,C=<90 -> tail(S,[C|A],N);
first([C|S],A,N) when C>=192,C=<255,C=/=215,C=/=247 -> tail(S,[C|A],N);
first([95|S],A,N) -> tail(S,[95|A],N);
first([63|S],A,N) -> tail(S,[63|A],N);
first([32|_],_,N) -> reject(N,bad);
first([9|_],_,N) -> reject(N,bad);
first([10|_],_,N) -> reject(N,bad);
first([C|_],A,N) -> reject(N,{bad,[C|A]});
first([],_,N) -> reject(N,bad).
tail([C|S],A,N) when C>=97,C=<122 -> tail(S,[C|A],N);
tail([C|S],A,N) when C>=65,C=<90 -> tail(S,[C|A],N);
tail([C|S],A,N) when C>=48,C=<57 -> tail(S,[C|A],N);
tail([C|S],A,N) when C>=192,C=<255,C=/=215,C=/=247 -> tail(S,[C|A],N);
tail([95|S],A,N) -> tail(S,[95|A],N);
tail([32|S],A,N) -> skip(S,A,N);
tail([9|S],A,N) -> skip(S,A,N);
tail([10|S],A,N) -> skip(S,A,N+1);
tail([125|_]=S,A,N) -> done(S,A,N);
tail([C|_],A,N) -> reject(N,{bad,[C|A]});
tail([],_,N) -> reject(N,short).
skip([32|S],A,N) -> skip(S,A,N);
skip([9|S],A,N) -> skip(S,A,N);
skip([10|S],A,N) -> skip(S,A,N+1);
skip([_|_]=S,A,N) -> done(S,A,N);
skip([],_,N) -> reject(N,short).
done(S,A,N) -> {N,A,S}.
reject(N,R) -> throw({N,R}).
