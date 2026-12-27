%% This target only receives a path below an ordinary file.
-module(pending_name_target).
-export([marker/0, attempt/1]).
-ifdef(PENDING).
-on_load(init/0).
init() -> ok.
marker() -> pending.
-else.
marker() -> current.
-endif.

attempt(Path) -> erlang:load_nif(Path, undefined).
