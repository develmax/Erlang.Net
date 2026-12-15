-module(nested_cursor).
-export([decode/2,body/2,walk/5]).
decode(S,L) -> walk(S,L,unused,none,[]).
walk([33,33|T],L,D,S,A) -> walk(T,L,D,S,[33|A]);
walk([33,40|T],L,D,S,A) -> walk(T,L,D,S,[40|A]);
walk([33,41|T],L,D,S,A) -> walk(T,L,D,S,[41|A]);
walk([40,33|T],L,D,S,A) -> finish(T,L,D,S,A);
walk([10=C|T],L,D,S,A) -> walk(T,L+1,D,S,[C|A]);
walk([C|T],L,D,S,A) -> walk(T,L,D,S,[C|A]);
walk([],_,_,_,A) -> A.
finish(T,L,D,S,A) -> {T,L,D,S,A}.
body(T,L) -> scan(T,[],L,0).
scan([33,33|T],A,L,N) -> scan(T,[33,33|A],L,N);
scan([33,41|T],A,L,N) -> scan(T,[41,33|A],L,N);
scan([33,40|T],A,L,N) -> scan(T,[40,33|A],L,N);
scan([40,33|T],A,L,N) -> scan(T,[33,40|A],L,N+1);
scan([41|T],A,L,0) -> {lists:reverse(A),T,L};
scan([41|T],A,L,N) -> scan(T,[41|A],L,N-1);
scan([10=C|T],A,L,N) -> scan(T,[C|A],L+1,N);
scan([C|T],A,L,N) -> scan(T,[C|A],L,N);
scan([],_,_,_) -> throw(short).
