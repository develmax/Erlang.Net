-module(dbg_wx_win).
-export([confirm/2]).
confirm(_Window, _Message) -> put(confirmation_called,true), get(confirmation).
