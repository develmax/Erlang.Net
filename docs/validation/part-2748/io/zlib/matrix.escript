#!/usr/bin/env escript
%% SPDX-License-Identifier: Apache-2.0
%%! +S 2:2 +A 2
-mode(compile).

main([Path]) ->
    Input = bytes(66037,27,<<>>),
    Block = binary:part(Input,0,183),
    Repeat = binary:copy(<<Block/binary,0:88/unit:8>>,270),
    Body = binary:copy(<<"aabbcbbaaaabaaaba2233441122334444">>,2016),
    Examples = [<<>>,<<1>>,<<"abc">>,Body,Repeat,Input],
    Levels = [{I,L,15,8,S} || I <- lists:seq(1,length(Examples)), L <- lists:seq(0,9),
               S <- [default,filtered,huffman_only,rle]],
    Other = [{I,6,W,M,default} || I <- [4,5,6], W <- [8,9,10,11,12,13,14,15,25,30,31,-9,-13,-15],
              M <- [1,2,5,8,9]],
    Widths = [0,1,254,255,256,257,258,259,260,261,262,511,512,513,1023,
             3979,4095,4096,4097,8190,8191,8192,8193,16383,16384,16385,32767,32768,32769,65534,65535,65536],
    Inputs = Examples ++ [binary:part(Input,0,N) || N <- Widths],
    Boundaries = [{I,L,W,8,default} || I <- lists:seq(length(Examples)+1,length(Inputs)),
                   W <- [-15,15,31], L <- [0,6]],
    Cases = Levels ++ Other ++ Boundaries,
    Rows = [save(Id,Case,lists:nth(element(1,Case),Inputs)) || {Id,Case} <- lists:enumerate(Cases)],
    io:format("~p inputs ~p cases~n",[length(Inputs),length(Rows)]),
    ok = file:write_file(Path,term_to_binary({Inputs,Rows},[deterministic]),[exclusive]).

save(Id,Case={_,L,W,M,S},Input) ->
    Stream = zlib:open(),
    ok = zlib:deflateInit(Stream,L,deflated,W,M,S),
    Out = zlib:deflate(Stream,Input,finish),
    ok = zlib:deflateEnd(Stream),
    ok = zlib:close(Stream),
    File = integer_to_list(Id)++".etf",
    ok = file:write_file(File,term_to_binary(Out,[deterministic]),[exclusive]),
    {Id,Case}.

bytes(0,_,Acc) -> Acc;
bytes(N,Seed,Acc) ->
    Next = (1664525*Seed+1013904223) band 16#ffffffff,
    bytes(N-1,Next,<<Acc/binary,(Next bsr 24)>>).
