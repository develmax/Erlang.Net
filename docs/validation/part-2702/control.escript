#!/usr/bin/env escript
%%! +S 2:2
main([Folder,Output]) ->
    {ok,Bin}=file:read_file(filename:join(Folder,"cases.etf")),
    {ok,Json}=file:read_file(filename:join(Folder,"contracts.json")),
    Rows = binary_to_term(Bin),
    Alter = fun
      ([proplists,get_keys,Args,{ok,[A,B]}]) when A == B -> [proplists,get_keys,Args,{ok,[A,A]}];
      ([proplists,from_map,Args,{ok,[A,B]}]) -> [proplists,from_map,Args,{ok,[A,B,B]}];
      (Other) -> Other
    end,
    Data=term_to_binary(lists:map(Alter,Rows)),
    Manifest=(json:decode(Json))#{<<"cases_sha256">> := binary:encode_hex(crypto:hash(sha256,Data))},
    ok=file:write_file(filename:join(Output,"cases.etf"),Data,[exclusive]),
    ok=file:write_file(filename:join(Output,"contracts.json"),json:encode(Manifest),[exclusive]).
