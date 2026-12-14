-module(ct_util).
-export([does_connection_exist/3]).
does_connection_exist(Name, Address, Callback) ->
    throw({observed,Name,Address,Callback}).
