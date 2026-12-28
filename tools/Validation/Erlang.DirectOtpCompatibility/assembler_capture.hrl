%% Exercise each public assembler dictionary function at its own boundary.
%% Inputs are ordinary terms, including immutable dictionary snapshots.
assembler_capture(Root, Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"CompilerModules">> := All} = json:decode(Plan),
    [Dictionary,Types] = [Row || #{<<"Input">> := #{<<"Module">> := Name}} = Row <- All,
                                Name =:= <<"beam_dict">> orelse Name =:= <<"beam_types">>],
    {{beam_dict,_,_,Exports,_,[]},Dependencies,Tests} = Dict = library_process(Root,Dictionary),
    [beam_types,binary,erlang,gb_trees,lists,maps,sofs] = Dependencies,
    24 = length(Exports),
    {{beam_types,_,_,Api,_,[]} = Pin,Required,TypeCases} = library_process(Root,Types),
    [erlang,erts_internal,lists,maps,ordsets] = Required,
    %% Select the actual dependency in the same backend and exercise every
    %% one of its public exports. Its full oracle remains in types.etf.
    Compact = [hd([Row || {direct,beam_types,N,Args,{value,_}} = Row <- TypeCases,
                            N =:= Name, length(Args) =:= Arity]) || {Name,Arity} <- Api],
    28 = length(Compact),
    Payload = [Dict,{Pin,Required,Compact}],
    Path = filename:join(Output,"assembler.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Payload,[deterministic,{minor_version,2}])),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Tests]),
    io:format("~p dictionary calls, ~p exceptions, ~p type controls~n",
              [length(Tests),Errors,length(Compact)]).

%% Comprehension ordinals include the anonymous callback preceding the
%% literal table. The six-word lambda record has no open variable in LocT.
assembler_projections(beam_dict,Locals) ->
    Expected = lists:sort([<<"-atom_table/1-lc$^0/1-0-/1">>,
                           <<"-import_table/1-lc$^0/1-0-/1">>,
                           <<"-lambda_table/1-lc$^0/1-0-/1">>,
                           <<"-lambda_table/1-lc$^1/1-1-/1">>,
                           <<"-lambda_table/1-lc$^2/1-2-/1">>,
                           <<"-line_table/1-lc$^0/1-0-/1">>,
                           <<"-line_table/1-lc$^1/1-1-/1">>,
                           <<"-literal_table/1-lc$^1/1-1-/1">>]),
    Expected = [Name || Name <- Locals, binary:match(Name,<<"-lc$">>) =/= nomatch],
    ok;
assembler_projections(_,_) -> ok.

assembler_cases(M) ->
    Blank = M:new(),
    19 = tuple_size(Blank),
    {1,Named} = M:atom(alpha,Blank),
    {1,Named} = M:atom(alpha,Named),
    Local = M:local(alpha,1,10,Named),
    Both = M:export(beta,2,20,Local),
    {0,First} = M:lambda(10,1,Both),
    {0,First} = M:lambda(10,99,First),
    {1,Lambdas} = M:lambda(20,2,First),
    {0,Imported} = M:import(alpha,beta,1,Lambdas),
    {0,Imported} = M:import(alpha,beta,1,Imported),
    {0,Strings} = M:string(<<"abcdeabc">>,Imported),
    {2,Strings} = M:string(<<"cde">>,Strings),
    {0,Strings} = M:string(<<"abc">>,Strings),
    {_,Located} = M:line([{location,"lib/a.erl",23}],Strings,line),
    {_,Execute} = M:line([{location,"lib/a.erl",23}],Located,executable_line),
    Debugged = M:debug_info(42,#{frame_size=>entry,vars=>[],calls=>[]},Execute),
    Wide = 1 bsl 120,
    Literals = [true,false,1,1.0,0.0,-0.0,-1.0,3.125,Wide,-Wide,{},<<>>,<<5:3>>,<<1,2,3>>,
                hello,[],[1|2],[a,b],{item,2},#{},#{1=>a,1.0=>b},#{k=>{7,[a,b,c]}}],
    WithTerms = lists:foldl(fun(V,D) -> element(2,M:literal(V,D)) end,Debugged,Literals),
    Types = [{t_integer,{-2,100}},{t_integer,{0,0}},{t_bitstring,256,true},
             {t_number,any},{t_atom,[false,true]},nil,pid],
    Complete = lists:foldl(fun(V,D) -> element(2,M:type(V,D)) end,WithTerms,Types),
    Many = lists:foldl(fun(I,D) ->
        Name = list_to_atom("asm_"++integer_to_list(I)),
        {_,D1} = M:import(Name,alpha,I rem 5,D),
        {_,D2} = M:literal({I,I*I},D1),
        D2
    end,Blank,lists:seq(1,40)),
    Tables = [highest_opcode,atom_table,local_table,export_table,import_table,string_table,
              lambda_table,literal_table,line_table,type_table,debug_table],
    Snapshots = [Blank,Named,Local,Both,First,Lambdas,Imported,Strings,Located,Execute,
                 Debugged,WithTerms,Complete,Many,M:opcode(7,Complete)],
    Readers = [{F,[D]} || D <- Snapshots, F <- Tables],
    Updates = lists:append([assembler_updates(D,Literals,Types,Wide) ||
                             D <- [Blank,Complete,Many]]),
    Errors = assembler_failures(M,Blank,Both,Complete,Tables),
    %% Byte-level deduplication keeps positive and negative floating zeros
    %% distinct even for data structures using numeric equality internally.
    Calls = lists:uniq(fun assembler_key/1,[{new,[]}|Readers ++ Updates ++ Errors]),
    library_calls(M,Calls).

assembler_key(Value) ->
    term_to_binary(Value,[deterministic,{minor_version,2}]).

assembler_updates(D,Literals,Types,Wide) ->
    [{opcode,[X,D]} || X <- [0,-1,7,8,1.0,Wide,undefined]] ++
    [{atom,[X,D]} || X <- [alpha,beta,omega,'å',true,false,'\x{1F60A}',42,[],#{}]] ++
    [{F,[X,A,L,D]} || F <- [local,export], {X,A,L} <- [{alpha,1,10},{beta,2,20},{alpha,4,1},
          {omega,0,0},{alpha,-1,Wide},{1,1,10},{beta,2.0,20},{beta,2,no}]] ++
    [{import,[Module,Fun,A,D]} || {Module,Fun,A} <- [{alpha,beta,1},{alpha,alpha,1},{beta,alpha,2},
          {asm_9,alpha,4},{alpha,beta,-1},{no,no,Wide},{1,beta,0},{alpha,2,1},{alpha,beta,2.0}]] ++
    [{lambda,[L,N,D]} || {L,N} <- [{10,1},{10,4},{20,2},{30,0},{Wide,-1},{not_label,no}]] ++
    [{string,[B,D]} || B <- [<<"abc">>,<<"abcdeabc">>,<<"cde">>,<<"deab">>,<<"a">>,<<"z">>,
                              <<>>,<<0:3>>,<<0,1,255>>,<<0:2048>>,undefined,[97]]] ++
    [{literal,[Value,D]} || Value <- Literals ++ [#{nested=>#{1=>[x,y]}},[binary|0.0]]] ++
    [{type,[T,D]} || T <- Types ++ [none,any,unknown,{t_bitstring,0,false},{t_integer,{Wide,Wide}}]] ++
    [{line,[Fields,D,Op]} || Fields <- [[],[skip],[x,y,{location,"lib/a.erl",23}],
                [{location,"a.erl",0}],[{location,"b.erl",Wide}],[{location,a,-7}],bad,[skip|bad]],
                Op <- [line,executable_line,debug_line,other,7]] ++
    [{fname,[F,D]} || F <- ["lib/a.erl","other.erl",[],hello,<<>>,1]] ++
    [{debug_info,[I,V,D]} || I <- [42,0,-1,Wide,bad], V <- [[],#{calls=>[1,2]}]].

assembler_failures(M,Blank,Both,Complete,Tables) ->
    Malformed = [broken,{},[],1,#{},<<>>,setelement(1,Blank,bad),
                 erlang:delete_element(tuple_size(Blank),Blank)],
    Typed = [{opcode,[3]},{atom,[a]},{export,[a,1,10]},{local,[a,1,10]},
             {import,[a,b,0]},{string,[<<"x">>]},{lambda,[10,1]},{literal,[a]},
             {fname,["a.erl"]},{type,[nil]},{debug_info,[1,#{}]}],
    Wrong = [{F,Args ++ [D]} || D <- Malformed,{F,Args} <- Typed] ++
            [{line,[[],D,line]} || D <- Malformed] ++
            [{F,[D]} || D <- Malformed,F <- Tables],
    {0,InvalidFree} = M:lambda(10,bad,Both),
    {0,ValidFirst} = M:lambda(10,0,Both),
    {1,InvalidSecond} = M:lambda(20,bad,ValidFirst),
    {0,Huge} = M:lambda(10,1 bsl 64,Both),
    {0,Missing} = M:lambda(999,-1,Both),
    Broken = [{atom_table,2},{import_table,5},{literal_table,10},{line_table,11},
              {line_table,12},{type_table,8}],
    Wrong ++ [{F,[setelement(Index,Blank,broken)]} || {F,Index} <- Broken] ++
             [{lambda_table,[D]} || D <- [InvalidFree,InvalidSecond,Huge,Missing]] ++
             [{debug_info,[42,#{},Complete]},
              {atom,[key,setelement(2,Blank,broken)]},
              {fname,[key,setelement(11,Blank,broken)]},
              {string,[<<"x">>,setelement(6,Blank,broken)]},
              {literal_table,[setelement(10,Blank,#{broken=>1})]},
              {literal_table,[setelement(10,Blank,#{[binary|bad]=>0})]},
              {line,[[{location,key,2}],setelement(12,Blank,broken),line]},
              {type,[nil,setelement(8,Blank,broken)]}].
