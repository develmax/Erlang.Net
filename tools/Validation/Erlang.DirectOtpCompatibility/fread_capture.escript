#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 +A 1
-mode(compile).

%% Observe the calls made by the unmodified upstream public IO tests.
main([SourceDir, Work, Root]) ->
    <<"29.2.1">> = string:trim(read(filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]))),
    "17.1.4" = erlang:system_info(version),
    true = filelib:is_dir(Work),
    Original = "src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp/",
    Path = Original ++ "io_lib_fread.beam",
    Beam = read(filename:join(Root, Path)),
    Beam = read(code:which(io_lib_fread)),
    <<"FCCEF9612CF4F6B27725460F40246B3A513DE05ABDC0427CA715A12F6095AB7B">> = hash(Beam),
    Source = read(filename:join(Root, Original ++ "io_lib_fread.erl")),
    <<"D66C2E6B4617BCBD7C497D46830947A90903851C0B1D07AD8369CA0D3004EED3">> = hash(Source),
    Suite = filename:join(SourceDir, "io_SUITE.erl"),
    <<"D0A20B52E190EA5E546156D9B7160AF64BE6D849EFBD2B8B088A8CC569D75EB7">> = hash(read(Suite)),
    {ok,io_SUITE,Binary,Warnings} = compile:file(Suite,[binary,deterministic,return_errors,return_warnings]),
    {module,io_SUITE} = code:load_binary(io_SUITE, Suite, Binary),
    {module,io_lib_fread} = code:ensure_loaded(io_lib_fread),
    {ok,{io_lib_fread,[{exports,Exports0},{imports,Imports}]}} = beam_lib:chunks(Beam,[exports,imports]),
    [{fread,2},{fread,3}] = Exports = Exports0 -- [{module_info,0},{module_info,1}],
    [erlang,lists] = lists:usort([M || {M,_,_} <- Imports]),
    Config = [{priv_dir,Work}],
    Primary = traced(fun() -> io_SUITE:cover_fread(Config) end),
    245 = length(Primary),
    Continued = traced(fun() -> io_SUITE:io_fread_newlines(Config) end),
    453 = length(Continued),
    Controls = cases(),
    1682 = length(Controls),
    Input = Primary ++ Continued ++ Controls,
    Rows = [{fread,A,call(A)} || A <- Input],
    Data = term_to_binary([{io_lib_fread,Path,binary_to_list(hash(Beam)),Exports,Imports,Rows,[erlang,lists]}],
                          [deterministic,{minor_version,2}]),
    <<"F27A4199A71F536883AF80B443515B96CBF7367CEC90405FC5376025411ED9A5">> = hash(Data),
    ok = file:write_file(filename:join(Work,"fread.etf"),Data,[exclusive]),
    Errors = length([ok || {_,_,{exception,_,_,_}} <- Rows]),
    54 = Errors,
    <<"FDCC1D14D17EE2FCCF316534C6D8893FE5D9EC3EF3DEC890804E020244A87378">> =
        hash(term_to_binary(Warnings,[deterministic])),
    Details = #{warnings => lists:sum([length(Items) || {_,Items} <- Warnings]),
                warningDigest => hash(term_to_binary(Warnings,[deterministic])), suite => length(Primary), newline => length(Continued), controls => length(Controls),
                imports => length(Imports), errors => Errors, digest => hash(Data),
                entries => [#{arity => A, calls => length([ok || {_,Args,_} <- Rows, length(Args) =:= A])}
                            || {fread,A} <- Exports]},
    ok = file:write_file(filename:join(Work,"fread.json"),[json:format(Details),"\n"],[exclusive]),
    io:format("~p~n",[Details]).

read(Path) ->
    {ok,Data} = file:read_file(Path),
    Data.

hash(Bytes) -> binary:encode_hex(crypto:hash(sha256,Bytes)).

%% Keep all OTP frames including library helpers. Exclude the replay harness.
call(Args) ->
    try apply(io_lib_fread, fread, Args) of
        V -> {value,V}
    catch C:R:S ->
        {exception,C,R,lists:takewhile(fun({M,_,_,_}) -> M =/= ?MODULE end, S)}
    end.

traced(Test) ->
    {Pid,Ref} = spawn_monitor(fun() -> receive run -> ok = Test() end end),
    Pattern = {io_lib_fread,fread,'_'},
    2 = erlang:trace_pattern(Pattern,true,[global]),
    try
        1 = erlang:trace(Pid,true,[call,set_on_spawn,{tracer,self()}]),
        1 = erlang:trace(whereis(file_server_2),true,[call,set_on_spawn,{tracer,self()}]),
        Pid ! run,
        receive
            {'DOWN',Ref,process,Pid,normal} -> ok;
            {'DOWN',Ref,process,Pid,Reason} -> error(Reason)
        after 30000 -> error(test_timeout)
        end,
        Tag = erlang:trace_delivered(all),
        drain(Tag,[])
    after
        erlang:trace(whereis(file_server_2),false,[call,set_on_spawn]),
        erlang:trace_pattern(Pattern,false,[global])
    end.

drain(Tag,Acc) ->
    receive
        {trace,_,call,{io_lib_fread,fread,Args}} -> drain(Tag,[Args|Acc]);
        {trace_delivered,all,Tag} -> lists:reverse(Acc)
    after 5000 -> error(trace_timeout)
    end.

cases() ->
    Bases = [[[$~] ++ integer_to_list(B) ++ "u~l",L] ||
                B <- lists:seq(0,38),
                L <- ["0","1A","FaZ","z1"," 9","-30","?","a!","G7",[]]],
    Based = [["~#~l",integer_to_list(B) ++ "#" ++ D] ||
                B <- [-36,-16,-10,-2,-1,0,1,2,8,10,16,27,35,36,37,99],
                D <- ["0","10","Fa","Z","3.1","-2","!"]],
    Fragments = lists:append([parts(F,S) || F <- ["~s ~d~l","~ts~l","~2c~c", "ab~d", "~*c~l", "~f ~u"],
                      S <- ["a 1\r\n45","ab42\nend","1.5\r\n9\r", [16#1f600,32,55,10,65], "a\rb\nc",[]]]),
    Edge = [[F,L] || F <- [[], "~","~l","~q","~td","~t#","~*ta","~*2ts","~0a","~c","~2c","~0c","~tc",
                           "~u","~#","~d","~f","~20d","~02s","~a","~ta","~s","~ts","~~","~-","  ~l"],
                     L <- [[],eof,[0],[10],[9,13,255],[256],[-1],[16#110000],[16#d800],[16#10ffff],
                           [1.0], " +0"," -1.25e-3.", "7z!","  \r\n", "16#0a",[$1|bad]]],
    Invalid = [[F,X] || F <- [bad,<<>>,42,[$~|bad],[$\s|bad]], X <- [[],bad,<<>>,eof,"x"]] ++
              [[State,L,"~d"] || State <- [bad,{}, {1,2,3},{[],[],0,bad},{bad,[],0,[]},{"~d",[],bad,[]}],
                                L <- [[],eof,"123\n",bad]],
    Wide = [["~d",lists:duplicate(200,$7)],["~a",lists:duplicate(256,$x)],
            ["~ts",lists:duplicate(257,16#1f600)],["~f","-0.0"],["~3d",[$+,$4,$2,$.]]],
    Bases ++ Based ++ Fragments ++ Edge ++ Invalid ++ Wide.

parts(F,S) ->
    lists:append([begin
        {P,Q} = lists:split(I,S),
        Arg = [[],P,F],
        case call(Arg) of
            {value,{more,State}} ->
                %% A valid saved continuation overrides the last argument.
                [Arg,[State,Q,F],[State,Q,ignored],[State,eof,F]];
            _ -> [Arg]
        end
    end || I <- lists:seq(0,length(S))]).
