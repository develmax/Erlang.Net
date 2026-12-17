-module(terminal_fun).
-export([forward/2,guarded/1,selected/2,recursive/1,opaque/1,typed/1,skip/1,store/1]).
forward(A,B) when is_pid(B) -> collect(A,B,fun id/1).
guarded(A) when is_list(A) -> use(fun() -> A end);
guarded(_) -> none.
selected(A,B) -> both(B,fun(X) -> {A,X} end).
recursive(A) when is_list(A) -> lists:flatmap(fun recursive/1,A);
recursive(A) -> [A].
opaque(A) when is_list(A) -> both(fun decode/1,A);
opaque(A) -> A.
typed(A) when is_list(A) -> both(fun id_pair/1,A);
typed(A) -> A.
skip(A) when is_pid(A) -> none;
skip(A) -> both(A,fun id/1).
store(A) -> both(A,fun(X) -> {A,X} end).
id_pair(A) -> {key,A}.
id(A) -> A.
decode(A) -> try unicode:characters_to_list(A) catch _:_ -> error end.
use(F) -> F().
collect(A,B,F) -> {A,B,F}.
both(A,B) -> {A,B}.
