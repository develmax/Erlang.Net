-module(folded_flags).
-export([run/1,open/1,escape/0,known/1]).
flag() -> true =:= false.
run(X) -> pass(flag() andalso X).
pass(B) -> split(B).
split(true) -> down(3);
split(_) -> done().
down(0) -> zero;
down(N) -> down(N-1).
done() -> default.
open(X) -> other(X).
other(true) -> up(3);
other(_) -> done().
up(0) -> full;
up(N) -> up(N-1).
known(X) -> send_to(flag() andalso X).
send_to(B) -> branch(B).
branch(true) -> keep(2);
branch(_) -> done().
keep(0) -> kept;
keep(N) -> keep(N-1).
escape() -> fun branch/1.
