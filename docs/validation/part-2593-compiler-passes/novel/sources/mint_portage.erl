-module(mint_portage).
-include("common.hrl").
-export([probe/0, get/0]).
get() -> ?PICK.
probe() -> chosen = ?MODULE:get(), ok.
