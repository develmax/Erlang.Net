-module(ready).
-export([value/0]).
-on_load(init/0).
init() -> ok.
value() -> started.
