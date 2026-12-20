-module(disabled).
-export([value/0]).
-ifdef(ON).
value() -> wrong.
-else.
value() -> off.
-endif.
