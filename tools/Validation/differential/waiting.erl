-module(waiting).
-export([value/0]).
value() -> receive never -> wrong after 0 -> expired end.
