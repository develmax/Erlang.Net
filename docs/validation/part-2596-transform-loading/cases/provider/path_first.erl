-module(path_first).
-on_load(init/0).
-export([parse_transform/2]).
parse_transform(Forms, Opts) -> path_helper:rewrite(Forms, Opts).

init() -> path_boot:ready().
