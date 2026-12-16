-module(byte_arms).
-export([run/1,many/1]).
run(V) ->
    B = list_to_binary(V),
    N = byte_size(B),
    if N < 3 -> [tiny,N|B];
       N < 16 -> [larger,<<5:4,N:4>>|B];
       true -> [big|send(B,7)]
    end.
many(Vs) ->
    N = length(Vs),
    {N,[begin
        B = iolist_to_binary(V),
        L = byte_size(B),
        if L < 3 -> [tiny,L,sep|B];
           L < 16 -> [larger,<<5:4,L:4>>,sep|B];
           true -> [big|send(B,7)]
        end
    end || V <- Vs]}.
send(B,A) -> {B,A}.
