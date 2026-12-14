-module(capture_fields).
-export([pair/3,run/3,send/3,checked/3]).
run(Parent,Receiver,Input) ->
    F = fun({Item,Name,Size}) ->
            {Box,Entry}=pair(Parent,Name,Size),
            _ = ?MODULE:send(Receiver,Box,[shared]),
            {Entry,Item}
        end,
    F(Input).
pair(Parent,Name,Size) -> {{Parent,Name},Size}.
send(fail,_,_) -> throw(rejected);
send(K,B,Options) -> put(K,{B,Options}).
checked(Parent,Receiver,Input) ->
    F = fun({Item,Name,Size}) ->
            {Box,Entry}=?MODULE:pair(Parent,Name,Size),
            _ = ?MODULE:send(Receiver,Box,[shared]),
            {Entry,Item}
        end,
    F(Input).
