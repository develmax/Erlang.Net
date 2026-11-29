-module(beam_bif_comparison_types).
-export([guard_left/2, guard_right/2, body_equals/2, guard_node1/2, same_node/2,
         equal_pid/1, guard_pid/1, ref_eq/1, unknown/2, saved/2]).
guard_left(N,X) when node() =:= N -> is_atom(X);
guard_left(_,_) -> rejected.
guard_right(N,X) when N =:= node() -> is_atom(X);
guard_right(_,_) -> rejected.
body_equals(N,X) -> case N =:= node() of true -> X; false -> rejected end.
guard_node1(P,N) when N =:= node(P) -> ok;
guard_node1(_,_) -> rejected.
same_node(P,Q) when node(P) =:= node(Q) -> ok;
same_node(_,_) -> rejected.
equal_pid(P) -> P =:= self().
guard_pid(P) when P =:= self() -> ok;
guard_pid(_) -> rejected.
ref_eq(R) -> R =:= make_ref().
unknown(_P,N) when N =:= arbitrary -> accepted;
unknown(_,_) -> rejected.
saved(N,X) -> K = node(), erlang:put(key,X), N =:= K.