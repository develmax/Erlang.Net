-module(tuple_origins).
-export([read/1,open/1,tag/1,nested/1,known/1,external/1,leak/0]).
read(X) -> {A,[B],_}=product(X), {A,B}.
tag(X) -> {ok,[B],_}=product(X), B.
open(X) -> {A,[B],_}=unknown(X), {A,B}.
nested(X) -> {A,[B],_}=relay(X), {A,B}.
relay(X) -> case X of {} -> {other,[],false}; _ -> product(X) end.
product(X) -> {X,[X],other}.
unknown(X) -> case X of false -> none; _ -> {X,[X],other} end.
known(X) -> field(product(X)).
field({_,_,V}) -> V.
external({_,_,V}) -> V.
leak() -> fun escaped/1.
escaped({_,_,V}) -> V.
