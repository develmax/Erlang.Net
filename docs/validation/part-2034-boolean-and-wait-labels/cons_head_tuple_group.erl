-module(cons_head_tuple_group).
-export([step/2, one_arity/2, repeated/2, guarded_head/2, aliased_payload/2, known_boolean/1, open_boolean/2]).

step([{alpha, {value,N}} | Tail], Key) when is_integer(N) -> {erlang:put(Key,N), Tail};
step([{beta=Tag,N} | Tail], _) -> {Tag,N,Tail};
step([{long,N,M} | Tail], _) -> {N,M,Tail};
step([Head | Tail], _) -> {fallback,Head,Tail};
step([], _) -> empty.

one_arity([{alpha,N} | Tail], Key) -> {erlang:put(Key,N), Tail};
one_arity([{beta,N} | Tail], _) -> {beta,N,Tail};
one_arity([Head | Tail], _) -> {fallback,Head,Tail};
one_arity([], _) -> empty.

repeated([{alpha,{value,N}} | Tail], _) when is_integer(N) -> {checked,N,Tail};
repeated([{alpha,Value} | Tail], _) -> {second,Value,Tail};
repeated([{beta,Value} | Tail], _) -> {beta,Value,Tail};
repeated([Head | Tail], _) -> {fallback,Head,Tail};
repeated([], _) -> empty.

guarded_head([{alpha,[N]} | Tail], true) -> {alpha,N,Tail};
guarded_head([{beta,[]} | Tail], _) -> {beta,Tail};
guarded_head([_ | Tail], _) -> {fallback,Tail};
guarded_head([], _) -> empty.

aliased_payload([{alpha,Keep=[N]} | Tail], true) -> {alpha,Keep,N,Tail};
aliased_payload([{beta,[]} | Tail], _) -> {beta,Tail};
aliased_payload([_ | Tail], _) -> {fallback,Tail};
aliased_payload([], _) -> empty.

known_boolean(Keys) -> closed_boolean([{alpha,[5]}], lists:keymember(key, 1, Keys)).
closed_boolean([{alpha,[N]} | Tail], false) -> {alpha,N,Tail};
closed_boolean([{beta,[]} | Tail], _) -> {beta,Tail};
closed_boolean([_ | Tail], _) -> {fallback,Tail};
closed_boolean([], _) -> empty.

open_boolean([{alpha,[N]} | Tail], false) -> {alpha,N,Tail};
open_boolean([{beta,[]} | Tail], _) -> {beta,Tail};
open_boolean([_ | Tail], _) -> {fallback,Tail};
open_boolean([], _) -> empty.
