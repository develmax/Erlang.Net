-module(no_entries).
-nifs([]).
-export([init/1, transform/1, apply/1, empty/0, trap/1, spawn_fun/0]).
init(Arg) -> erlang:load_nif("not-a-library",Arg).
transform(A) -> {m,A}.
apply(A) -> X=probe:foo(A),probe:bar(X).
empty() -> ok.
trap(A) -> try probe:foo(A) catch _:_->A end.
spawn_fun() -> fun(X)->X end.

