#!/usr/bin/env escript
%% SPDX-License-Identifier: Apache-2.0
%%! +S 2:2 +A 2
-mode(compile).

main([Path]) ->
    Exports = lists:sort(zlib:module_info(exports) -- [{module_info,0},{module_info,1},{on_load,0}]),
    Inputs = groups(),
    Ops = lists:usort([{F,length(Args)} || {_,Calls} <- Inputs, {F,Args} <- Calls]),
    Exports = Ops,
    Cases = [{Name,capture(Calls)} || {Name,Calls} <- Inputs],
    Result = term_to_binary({Exports,Cases},[deterministic]),
    io:format("~p functions ~p groups ~p observations ~p bytes~n",
              [length(Exports),length(Cases),lists:sum([length(C) || {_,C} <- Cases]),byte_size(Result)]),
    file:write_file(Path,Result,[exclusive]).

capture(Calls) ->
    Z = zlib:open(),
    try
        [{F,Args,invoke(F,[arg(A,Z) || A <- Args])} || {F,Args} <- Calls]
    after
        try zlib:close(Z) catch error:not_initialized -> ok end
    end.

arg('$z',Z) -> Z;
arg('$self',_) -> self();
arg(Arg,_) -> Arg.

invoke(open,[]) ->
    Z = zlib:open(),
    true = is_reference(Z),
    ok = zlib:close(Z),
    stream;
invoke(F,Args) ->
    try apply(zlib,F,Args)
    catch Kind:Reason -> {exception,Kind,Reason}
    end.

groups() ->
    Z = '$z',
    Sample = [<<>>,0,255,<<"abc">>,[4,5|<<"xy">>]|<<6,7,8>>],
    Deflated = zlib:zip(Sample),
    Compressed = zlib:compress(Sample),
    Gzip = zlib:gzip(Sample),
    Dict = <<"foobar barfoo foo bar far boo">>,
    Payload = <<"foobarbarbar">>,
    Reference = dictionary(Dict,Payload),
    Large = binary:copy(<<"message: ",0,1,"-0123456789\n">>,1792),
    Packed = zlib:compress(Large),
    Raw = zlib:zip(Large),
    Random = data(20037),
    Stored = zlib:compress(Random),
    <<First:4096/binary,Rest/binary>> = Stored,
    [{state,[{open,[]},{set_controlling_process,[Z,'$self']},{set_controlling_process,[Z,bad]},
             {deflate,[Z,[]]},{inflate,[Z,[]]},{inflateGetDictionary,[Z]},
             {deflateEnd,[Z]},{inflateEnd,[Z]},{deflateReset,[Z]},{inflateReset,[Z]},
             {deflateInit,[Z]},{deflateInit,[Z,1]},{inflateInit,[Z]},
             {deflateEnd,[Z]},{inflateInit,[Z]},{deflateInit,[Z]},
             {inflateEnd,[Z]},{inflateEnd,[Z]},{close,[Z]},{close,[Z]},
             {set_controlling_process,[Z,'$self']},{inflateInit,[Z]},{deflateInit,[Z]}]},
     {bad_options,[{deflateInit,[bad,wrong]},{deflateInit,[Z,-1]},{deflateInit,[Z,10]},
                   {deflateInit,[Z,0,other,15,8,default]},
                   {deflateInit,[Z,0,deflated,7,8,default]},
                   {deflateInit,[Z,0,deflated,15,0,default]},
                   {deflateInit,[Z,0,deflated,15,10,default]},
                   {deflateInit,[Z,0,deflated,15,8,other]},
                   {inflateInit,[bad,7]},{inflateInit,[Z,15,other]},
                   {deflateParams,[Z,bad,default]},{deflateParams,[Z,0,wrong]},
                   {deflateInit,[Z]},{deflate,[Z,<<"queued">>,wrong]},
                   {deflate,[Z,[bad]]},{deflate,[Z,[],finish]},{deflateEnd,[Z]},
                   {inflateInit,[Z]},{inflate,[Z,[],bad]},
                   {inflate,[Z,[],[{exception_on_need_dict,no}]]},{inflate,[Z,[],[noop]]},
                   {inflateSetDictionary,[Z,42]},{inflateSetDictionary,[Z,Dict]},
                   {inflate,[Z,[bad]]},{safeInflate,[Z,255]},{close,[Z]}]},
     {invalid,[{F,[V]} || F <- [compress,uncompress,zip,unzip,gzip,gunzip],
                   V <- [bad,128,[bad],<<3:2>>,[[]|bad]]]
              ++ [{F,[V]} || F <- [uncompress,unzip,gunzip], V <- [<<>>,<<120>>,<<0,1,2,3,4,5,6,7,8>>]]},
     {simple,[{F,[V]} || F <- [compress,zip,gzip], V <- [<<>>,[],Sample,[<<"abc">>|<<"def">>],Large]]
             ++ [{unzip,[Deflated]},{uncompress,[Compressed]},{gunzip,[Gzip]},
                 {uncompress,[[Compressed,Compressed]]},{unzip,[[Deflated,Deflated]]},
                 {gunzip,[[Gzip,Gzip]]},{gunzip,[[Gzip,<<"bad">>]]},
                 {uncompress,[flip(Compressed,1)]},{gunzip,[flip(Gzip,1)]},{gunzip,[flip(Gzip,8)]},
                 {gunzip,[binary:part(Gzip,0,byte_size(Gzip)-1)]},
                 {compress,[Random]},{uncompress,[Stored]}]},
     {params,[{deflateInit,[Z]},{deflate,[Z,Sample]},{deflateParams,[Z,best_speed,filtered]},
              {deflate,[Z,Sample,sync]},{deflateParams,[Z,0,default]},
              {deflate,[Z,<<"store">>,full]},{deflateParams,[Z,9,rle]},
              {deflate,[Z,<<"rrrrrrr">>,finish]},{deflateEnd,[Z]}]},
     {dictionary,[{deflateInit,[Z]},{deflateSetDictionary,[Z,Dict]},
                  {deflate,[Z,Payload,finish]},{deflateSetDictionary,[Z,Dict]},
                  {deflateEnd,[Z]},{inflateInit,[Z]},{inflateGetDictionary,[Z]},
                  {inflate,[Z,Reference]},{inflateSetDictionary,[Z,<<"wrong">>]},
                  {inflateSetDictionary,[Z,Dict]},{inflateGetDictionary,[Z]},
                  {inflate,[Z,[]]},{inflateGetDictionary,[Z]},{inflateEnd,[Z]},
                  {inflateInit,[Z]},{inflate,[Z,Reference,[{exception_on_need_dict,false}]]},
                  {inflateSetDictionary,[Z,Dict]},{inflate,[Z,[],[{exception_on_need_dict,false}]]},
                  {inflateEnd,[Z]},{inflateInit,[Z]},{safeInflate,[Z,Reference]},
                  {inflateSetDictionary,[Z,Dict]},{inflateSetDictionary,[Z,Dict]},
                  {inflateGetDictionary,[Z]},{safeInflate,[Z,[]]},{inflateEnd,[Z]}]},
     {raw_dictionary,[{deflateInit,[Z,default,deflated,-15,8,default]},{deflateSetDictionary,[Z,Dict]},
                      {deflate,[Z,Payload,finish]},{deflateEnd,[Z]},{inflateInit,[Z,-15]},
                      {inflateSetDictionary,[Z,Dict]},{inflateGetDictionary,[Z]},
                      {inflate,[Z,binary:part(Reference,6,byte_size(Reference)-10)]},{inflateEnd,[Z]}]},
     {safe,[{inflateInit,[Z]},{safeInflate,[Z,Packed]},{safeInflate,[Z,[]]},{safeInflate,[Z,[]]},
            {safeInflate,[Z,Packed]},{inflateGetDictionary,[Z]},{inflateReset,[Z]},
            {safeInflate,[Z,Packed]},{inflateReset,[Z]},{inflateGetDictionary,[Z]},
            {inflate,[Z,Packed]},{inflateEnd,[Z]},{inflateInit,[Z,-15]},
            {inflate,[Z,Raw]},{inflateEnd,[Z]}]},
     {incompressible,[{inflateInit,[Z]},{safeInflate,[Z,Stored]},{safeInflate,[Z,[]]},
                      {safeInflate,[Z,[]]},{inflateEnd,[Z]},
                      {deflateInit,[Z]},{deflate,[Z,Random,finish]},{deflateEnd,[Z]}]},
     {vectors,[{inflateInit,[Z]},{safeInflate,[Z,[First,Rest]]},{inflateGetDictionary,[Z]},
               {safeInflate,[Z,[]]},{inflateGetDictionary,[Z]},{inflateEnd,[Z]}]},
     {chunk_carry,[{deflateInit,[Z,0]},{deflate,[Z,data(32769),finish]},{deflateEnd,[Z]},
                   {deflateInit,[Z,6,deflated,-9,1,default]},
                   {deflate,[Z,[First,Rest],finish]},{deflateEnd,[Z]}]},
     {saved_progress,[{deflateInit,[Z]},{deflate,[Z,Sample]},{deflateParams,[Z,6,default]},
                      {deflate,[Z,Random,finish]},{deflateEnd,[Z]},
                      {deflateInit,[Z]},{deflateParams,[Z,best_speed,filtered]},
                      {deflate,[Z,bad]},{deflate,[Z,Sample,finish]},{deflateEnd,[Z]},
                      {deflateInit,[Z]},{deflateParams,[Z,1,default]},
                      {deflateParams,[Z,2,default]},{deflateReset,[Z]},
                      {deflate,[Z,Sample,finish]},{deflateEnd,[Z]}]},
     {queued,[{deflateInit,[Z]},{deflate,[Z,Sample,bad]},{deflate,[Z,Sample,finish]},
              {deflateEnd,[Z]},{inflateInit,[Z]},{inflate,[Z,Compressed,bad]},
              {inflate,[Z,Compressed]},{inflateEnd,[Z]}]},
     {dict_header,[{inflateInit,[Z]},{safeInflate,[Z,binary:part(Reference,0,6)]},
                   {safeInflate,[Z,[]]},{inflateSetDictionary,[Z,Dict]},
                   {inflate,[Z,binary:part(Reference,6,byte_size(Reference)-6)]},{inflateEnd,[Z]}]},
     {bad_frames,[{unzip,[<<7>>]},{unzip,[<<1,1,0,0,0>>]},{unzip,[<<3,2,0>>]},
                  {gunzip,[flip(optional(Gzip),byte_size(Gzip)-7)]},
                  {uncompress,[flip(Compressed,byte_size(Compressed)-1)]},
                  {inflateInit,[Z,-15]},{inflate,[Z,<<7>>]},{inflate,[Z,<<3,0>>]},
                  {inflateReset,[Z]},{inflate,[Z,<<3,0>>]},{inflateEnd,[Z]}]},
     {fragments,[{inflateInit,[Z,47]}] ++ [{inflate,[Z,<<C>>]} || <<C>> <= Gzip]
         ++ [{inflateEnd,[Z]},{inflateInit,[Z,32]}] ++ [{inflate,[Z,<<C>>]} || <<C>> <= Compressed]
         ++ [{inflateEnd,[Z]},{inflateInit,[Z,31]}] ++ [{inflate,[Z,<<C>>]} || <<C>> <= optional(Gzip)]
         ++ [{inflateEnd,[Z]}]},
     {windows,[{F,A} || W <- lists:seq(-16,-7)++lists:seq(7,48),
                {F,A} <- [{deflateInit,[Z,default,deflated,W,8,default]},
                          {deflateEnd,[Z]},{inflateInit,[Z,W]},{inflateEnd,[Z]}]]}]
    ++ [{{edge,Size},[{inflateInit,[Z]},{safeInflate,[Z,zlib:compress(<<0:Size/unit:8>>)]},
            {inflateGetDictionary,[Z]},{safeInflate,[Z,[]]},{inflateGetDictionary,[Z]},
            {inflateEnd,[Z]}]} || Size <- [16383,16384,16385]]
    ++ [{{end_of_stream,Behavior},[{inflateInit,[Z,31,Behavior]},
            {safeInflate,[Z,[Gzip,Gzip]]},{safeInflate,[Z,[]]},{inflateEnd,[Z]},
            {inflateInit,[Z,31,Behavior]},{inflate,[Z,[Gzip,Gzip]]},{inflateEnd,[Z]},
            {inflateInit,[Z,31,Behavior]},{inflate,[Z,Gzip]},{inflate,[Z,Gzip]},{inflateEnd,[Z]}]}
        || Behavior <- [cut,reset,error]]
    ++ [{{flush,Bits},[{deflateInit,[Z,default,deflated,Bits,8,default]},
            {deflate,[Z,[]]},{deflate,[Z,[],sync]},{deflate,[Z,[],sync]},
            {deflate,[Z,[],full]},{deflate,[Z,Sample]},{deflate,[Z,[],sync]},
            {deflate,[Z,Sample,full]},{deflate,[Z,Sample,finish]},{deflate,[Z,[],finish]},
            {deflate,[Z,[]]},{deflateReset,[Z]},{deflate,[Z,[],finish]},
            {deflateEnd,[Z]},{close,[Z]}]} || Bits <- [-15,15,31]]
    ++ [{{level,L,S},[{deflateInit,[Z,L,deflated,15,8,S]},
             {deflate,[Z,<<"aaaaaabaaaaaabaa">>,none]},{deflate,[Z,Sample,sync]},
             {deflate,[Z,<<"aaaaaabaaaaaabaa">>,finish]},{deflateEnd,[Z]}]}
        || L <- [default,none,best_speed,best_compression]++lists:seq(0,9),
           S <- [default,rle,filtered,huffman_only]]
    ++ [{{parameters,W,M},[{deflateInit,[Z,default,deflated,W,M,default]},
             {deflate,[Z,binary:copy(<<"abcdef1234">>,12),finish]},{deflateEnd,[Z]}]}
        || W <- [-15,-10,-9,8,9,10,14,15,25,29,31], M <- lists:seq(1,9)].

data(Count) -> data(Count,17,<<>>).
data(0,_,Bin) -> Bin;
data(Count,N,Bin) ->
    Next = (N*1664525+1013904223) band 16#ffffffff,
    data(Count-1,Next,<<Bin/binary,(Next bsr 24):8>>).

dictionary(Dictionary,Data) ->
    Z = zlib:open(),
    ok = zlib:deflateInit(Z),
    _ = zlib:deflateSetDictionary(Z,Dictionary),
    Result = iolist_to_binary(zlib:deflate(Z,Data,finish)),
    ok = zlib:deflateEnd(Z),
    ok = zlib:close(Z),
    Result.

flip(Bin,FromEnd) ->
    At = byte_size(Bin)-FromEnd,
    <<Head:At/binary,Byte,Tail/binary>> = Bin,
    <<Head/binary,(Byte bxor 1),Tail/binary>>.

optional(<<31,139,8,0,Base:6/binary,Payload/binary>>) ->
    Header = <<31,139,8,30,Base/binary,3:16/little,1,2,3,"name",0,"comment",0>>,
    <<Header/binary,(erlang:crc32(Header) band 65535):16/little,Payload/binary>>.
