-module(rpc).
-export([call/4]).
call(beam_relay_fixture, erlang, whereis, [user]) -> get(beam_relay_receiver).
