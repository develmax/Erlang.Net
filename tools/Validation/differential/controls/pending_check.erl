-module(pending_check).
-on_load(init/0).
-export([value/0]).
init() ->
    {error,{load_failed,_}} = erlang:load_nif("./missing_pending_check_library",0),
    ok.
value() -> passed.
