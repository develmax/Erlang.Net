-module(beam_user_probe).
-export([start/0]).
start() -> put(user_started,true), ok.
