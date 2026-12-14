-module(capture_fields).
-export([pair/3,run/3,send/3,checked/3]).
run(Receiver,Window,Input) ->
    F = fun({Item,Name,Size}) ->
            {Box,Entry}=pair(Window,Name,Size),
            _ = ?MODULE:send(Receiver,Box,[shared]),
            {Entry,Item}
        end,
    F(Input).
pair(Window,Name,Size) -> {{Window,Name},Size}.
send(fail,_,_) -> throw(rejected);
send(K,B,Options) -> put(K,{B,Options}).
checked(Receiver,Window,Input) ->
    F = fun({Item,Name,Size}) ->
            {Box,Entry}=?MODULE:pair(Window,Name,Size),
            _ = ?MODULE:send(Receiver,Box,[shared]),
            {Entry,Item}
        end,
    F(Input).
