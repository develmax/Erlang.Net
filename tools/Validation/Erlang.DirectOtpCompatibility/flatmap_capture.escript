#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

main([Output]) ->
    "17.1.4" = erlang:system_info(version),
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    erlang:system_flag(backtrace_depth,8),
    {lists,Bytes,_} = code:get_object_code(lists),
    <<"8941092DC34F0470CD404979E1890DF514D83F2EEB3B0AA8A276553E76471262">> = Digest =
        binary:encode_hex(crypto:hash(sha256,Bytes)),
    {ok,{lists,[{exports,Exports},{locals,Locals}]}} = beam_lib:chunks(Bytes,[exports,locals]),
    true = lists:member({flatmap,2},Exports),
    true = lists:member({flatmap_1,2},Locals),
    Callbacks = [fun erlang:tuple_to_list/1,fun erlang:tuple_size/1,fun erlang:abs/1,
                 fun erlang:max/2,invalid,[]],
    Choices = [{},{left},{x,y},0,invalid],
    Triples = [[A,B,C] || A <- Choices,B <- Choices,C <- Choices],
    Alternating = lists:append(lists:duplicate(8,[{a},{b,c},{}])),
    Deep = [lists:duplicate(18,{a}),lists:duplicate(18,{a,b}),Alternating,
            Alternating ++ [invalid],Alternating ++ [1],Alternating ++ bad],
    Lists = [[],bad,{},0,#{},<<1:7>>] ++ [[I] || I <- Choices] ++ [[I|bad] || I <- Choices] ++
            Triples ++ [T ++ bad || T <- Triples] ++ Deep,
    Rows = [{flatmap,[F,L],observe(F,L)} || F <- Callbacks,L <- Lists],
    Groups = lists:foldl(fun({_,_,R},Counts) ->
        maps:update_with(category(R),fun(N) -> N+1 end,1,Counts)
    end,#{},Rows),
    1632 = length(Rows),
    36 = maps:get(value,Groups),
    Cases = term_to_binary({Digest,Rows},[deterministic,{minor_version,2}]),
    Path = filename:join(Output,"flatmap.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,Cases),
    Report = #{total => length(Rows),exceptions => length(Rows)-maps:get(value,Groups),groups => Groups,
               beamSha256 => Digest,captureSha256 => binary:encode_hex(crypto:hash(sha256,Cases))},
    ok = file:write_file(filename:join(Output,"oracle.json"),[json:encode(Report),$\n]),
    io:format("~p~n",[Report]).

observe(F,List) ->
    try lists:flatmap(F,List) of
        Result -> {value,Result}
    catch Class:Reason:Stack ->
        Frames = lists:takewhile(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Stack),
        true = Frames =/= [],
        true = lists:all(fun({M,_,_,_}) -> M =:= erlang orelse M =:= lists end,Frames),
        {exception,Class,Reason,Frames}
    end.

category({value,_}) -> value;
category({exception,error,function_clause,[{lists,flatmap,[_,_],_}|_]}) -> guard;
category({exception,error,function_clause,[{lists,flatmap_1,[_,_],_}|_]}) -> improper;
category({exception,error,badarg,[{erlang,'++',[_,_],_}|_]}) -> append;
category({exception,error,badarg,[{erlang,F,[_],_}|_]})
  when F =:= abs; F =:= tuple_size; F =:= tuple_to_list -> callback.
