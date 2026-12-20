-module(conditional).
-export([value/0]).
-define(ON, true).
-ifdef(ON).
value() -> 45.
-else.
value() -> 0.
-endif.
