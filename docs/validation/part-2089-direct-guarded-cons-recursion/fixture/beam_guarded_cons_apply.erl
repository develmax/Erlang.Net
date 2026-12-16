-module(beam_guarded_cons_apply).
-export([walk/1, partial/1]).
walk([P|Ps]) when is_pid(P); is_atom(P) -> [P|walk(Ps)];
walk([{M,Arg}|Ps]) when is_atom(M) -> [M:atom_to_list(Arg)|walk(Ps)];
walk([]) -> [].
partial([P|Ps]) when is_atom(P) -> [P|partial(Ps)];
partial([{M,Arg}|Ps]) when is_atom(M) -> [M:atom_to_list(Arg)|partial(Ps)];
partial([]) -> [].
