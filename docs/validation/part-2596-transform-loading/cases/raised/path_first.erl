-module(path_first).
-export([parse_transform/2]).
parse_transform(Forms, Opts) -> M = case Forms of [] -> missing; _ -> path_helper end, M:rewrite(Forms, Opts).
