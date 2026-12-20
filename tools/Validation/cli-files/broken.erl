-module(broken).
-export([value/0]).
-compile({parse_transform,merl_transform}).
value() -> merl:unknown(abc).
