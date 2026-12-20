-module(bundle).
-export([value/0]).
-on_load(init/0).
init() -> case river:value() of [4,16] -> ok end.
value() -> {river:value(),worker:value(),channel:value()}.
