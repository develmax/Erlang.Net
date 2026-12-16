-module(transfer_probe).
-export([closed/1, exported/2, uneven/1]).

closed(A) -> loop([A], 0).
loop([a|R], _) -> loop(R, 1);
loop([b|R], _) -> loop(R, 2);
loop([c|R], _) -> loop(R, 3);
loop(L, S) -> route(S, L).

route(0=S, L) -> keep(S,L);
route(1=S, L) -> other(S,L);
route(3=S, L) -> keep(S,L);
route(S, _) -> erlang:error({unexpected,{state,S}}).

exported(0=S, L) -> keep(S,L);
exported(1=S, L) -> other(S,L);
exported(3=S, L) -> keep(S,L);
exported(S, _) -> erlang:error({unexpected,{state,S}}).

uneven(L) -> duplicate(0, L, L).
duplicate(0=S, L, L) -> same(S,L,L);
duplicate(0=S, A, B) -> same(S,A,B);
duplicate(_, _, _) -> none.
same(S,L,L) -> {same,S,L};
same(_,_,_) -> different.

keep(S,L) -> {keep,S,L}.
other(S,L) -> {other,S,L}.
