-module(absent).
-export([value/0]).
value() -> try no_such_lib:read() catch error:undef -> unavailable end.
