-module(path_subject).
-compile([{parse_transform,path_first},{parse_transform,path_last}]).
-export([value/0]).
value() -> 1.
