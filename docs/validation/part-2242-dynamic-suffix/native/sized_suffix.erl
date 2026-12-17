-module(sized_suffix).
-export([mix/2,invalid/2]).
mix(Word,Input) ->
    N = bit_size(Input) - 16,
    <<Prefix:N/bits,A:8,B:8>> = Input,
    Lo = Word band 255,
    Hi = (Word bsr 8) band 255,
    <<Prefix:N/bits,(A bxor Hi):8,(B bxor Lo):8>>.
invalid(Word,Input) ->
    N = bit_size(Input) - 15,
    <<Prefix:N/bits,A:8,B:8>> = Input,
    Lo = Word band 255,
    Hi = (Word bsr 8) band 255,
    <<Prefix:N/bits,(A bxor Hi):8,(B bxor Lo):8>>.
