-module(quartz_cove).
-export([probe/0, decode/2]).
decode(<<Size,Data:Size/binary,Tail/binary>>, #{mode := copy}=M) ->
    M#{data => Data, rest => Tail};
decode(B, _) when is_binary(B) -> malformed.
probe() ->
    #{data := <<"ok">>,rest := <<0>>} = decode(<<2,"ok",0>>,#{mode => copy}),
    malformed = decode(<<3,"ab">>,#{mode => copy}),
    malformed = decode(<<0>>,#{}),
    ok.
