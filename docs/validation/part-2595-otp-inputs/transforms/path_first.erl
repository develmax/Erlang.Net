-module(path_first).
-export([parse_transform/2]).
parse_transform(Forms, Opts) -> path_helper:rewrite(Forms, Opts).
