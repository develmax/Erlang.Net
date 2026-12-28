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
    true = lists:member({mapfoldl,3},Exports),
    true = lists:member({mapfoldl_1,3},Locals),
    Callbacks = [fun erlang:append_element/2,fun erlang:min/2,fun erlang:max/2,
                 fun erlang:tuple_size/1,invalid,[]],
    Seeds = [zero,0,{a,b}],
    Choices = [{},{left},{x,y},0,invalid],
    Pairs = [[A,B] || A <- Choices,B <- Choices],
    Deep = [lists:duplicate(18,{a}),lists:duplicate(18,{x,y}),
            lists:duplicate(18,{a}) ++ [0],lists:duplicate(18,{a}) ++ bad,
            lists:duplicate(18,{x,y}) ++ bad],
    Lists = [[],bad,{},0,#{},<<1:7>>] ++ [[I] || I <- Choices] ++ [[I|bad] || I <- Choices] ++
            Pairs ++ [T ++ bad || T <- Pairs] ++ Deep,
    Rows = [{mapfoldl,[F,S,L],observe(F,S,L)} || F <- Callbacks,S <- Seeds,L <- Lists],
    Rows = lists:uniq(Rows),
    Groups = lists:foldl(fun({_,_,R},Counts) ->
        maps:update_with(category(R),fun(N) -> N+1 end,1,Counts)
    end,#{},Rows),
    1278 = length(Rows),
    #{value := 36,guard := 639,callback := 87,improper := 72,invalid_result := 444} = Groups,
    Cases = term_to_binary({Digest,Rows},[deterministic,{minor_version,2}]),
    Path = filename:join(Output,"mapfoldl.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,Cases),
    Report = #{total => length(Rows),exceptions => length(Rows)-maps:get(value,Groups),groups => Groups,
               beamSha256 => Digest,captureSha256 => binary:encode_hex(crypto:hash(sha256,Cases))},
    ok = file:write_file(filename:join(Output,"oracle.json"),[json:encode(Report),$\n]),
    io:format("~p~n",[Report]).

observe(F,Seed,List) ->
    try lists:mapfoldl(F,Seed,List) of
        Result -> {value,Result}
    catch Class:Reason:Stack ->
        Frames = lists:takewhile(fun({Owner,_,_,_}) -> Owner =/= ?MODULE end,Stack),
        true = Frames =/= [],
        true = lists:all(fun({M,_,_,_}) -> M =:= erlang orelse M =:= lists end,Frames),
        {exception,Class,Reason,Frames}
    end.

category({value,_}) -> value;
category({exception,error,function_clause,[{lists,mapfoldl,[_,_,_],_}|_]}) -> guard;
category({exception,error,function_clause,[{lists,mapfoldl_1,[_,_,_],_}|_]}) -> improper;
category({exception,error,{badmatch,_},[{lists,mapfoldl_1,3,_}|_]}) -> invalid_result;
category({exception,error,badarg,[{erlang,append_element,[_,_],_}|_]}) -> callback.
