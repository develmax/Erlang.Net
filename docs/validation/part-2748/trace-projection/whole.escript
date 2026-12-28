#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).
main([Run,Output]) ->
    {ok,Input} = file:read_file(filename:join(Run,"consumer.etf")),
    {Consumer,Active,Calls,Modules} = binary_to_term(Input),
    {ok,Debug} = file:read_file(filename:join(Run,"beam_debug_info_SUITE.beam")),
    <<"3E0A14B0D964B8DD1A62A08E16304206551A31B4C0EBF43BE5BCE08447D467AE">> =
        binary:encode_hex(crypto:hash(sha256,Debug)),
    M = beam_debug_info_SUITE,
    {ok,{M,[{imports,Imports}]}} = beam_lib:chunks(Debug,[imports]),
    {M,_,_,Cases} = lists:keyfind(M,1,Modules),
    6 = length(Cases),
    Whole = {M,Debug,lists:usort([Owner || {Owner,_,_} <- Imports]),Cases},
    Full = lists:keyreplace(M,1,Modules,Whole),
    ok = file:write_file(Output,term_to_binary({Consumer,Active,Calls,Full},[deterministic])).
