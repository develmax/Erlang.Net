-module(unknown).
-compile({parse_transform,no_such_transform}).
-export([value/0]).
value() -> ok.
