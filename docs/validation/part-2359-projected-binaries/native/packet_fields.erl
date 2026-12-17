-module(packet_fields).
-export([write/3,pick/4,open/3]).
-record(packet,{kind,key}).
write(#packet{kind=ready,key=Key},A,B) ->
    send(Key,<<42,A:16/signed,B:32>>);
write(#packet{},_,_) -> {error,closed}.
pick(#packet{kind=ready,key=Key},A,B,Choice) ->
    Payload = <<9,A:16,B:16>>,
    case Choice of
        small -> send(Key,<<Payload/binary,1:16>>);
        large -> send(Key,<<Payload/binary,2:16>>);
        medium -> send(Key,<<Payload/binary,3:16>>);
        _ -> unknown
    end;
pick(#packet{},_,_,_) -> {error,closed}.
open(#packet{kind=ready,key=Key},A,B) -> send(Key,<<42,A:16,B:32>>);
open(_,_,_) -> unknown.
send(K,Bin) -> {K,Bin}.
