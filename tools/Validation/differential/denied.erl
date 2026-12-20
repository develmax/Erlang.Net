-module(denied).
-export([value/0]).
-on_load(init/0).
init() -> refused.
value() -> unreachable.
