-module(qualified).
-export([value/0]).
-compile({no_auto_import,[is_boolean/1]}).
-doc "".
value() -> {is_boolean(true), check(false), check(other)}.
is_boolean(_) -> local.
check(X) when erlang:is_boolean(X) -> boolean;
check(_) -> other.
