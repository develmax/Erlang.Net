-module(quoted).
-export([value/0]).
-compile({parse_transform,merl_transform}).
value() -> merl:quote("foo").
