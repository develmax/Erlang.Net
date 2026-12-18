-module(path_first).
-export([parse_transform/2]).
parse_transform(Forms, Opts) -> case Forms of [] -> unused:rewrite(Forms, Opts); _ -> path_helper:rewrite(Forms, Opts) end.
