%% Compare the assembler dictionary with its generated type encoder in one session.
assembler_summary(Run,Manifest) ->
    #{<<"Format">> := 10, <<"CompilerModuleCount">> := 10, <<"CompilerFunctionCount">> := 224,
      <<"CompilerHelperCount">> := 359, <<"CompilerModules">> := All} = json:decode(Manifest),
    [Dict,Types] = [M || #{<<"Input">> := #{<<"Module">> := N}} = M <- All,
                        N =:= <<"beam_dict">> orelse N =:= <<"beam_types">>],
    #{<<"Input">> := #{<<"Folded">> := [<<"my_term_to_binary/1">>],
                         <<"Callbacks">> := [#{<<"Index">> := 0,<<"Arity">> := 3,<<"Free">> := 0}]}} = Dict,
    Bytes = file(Run,"assembler.etf"),
    Captures = binary_to_term(Bytes),
    [{{beam_dict,_,_,_,_,[]},DictDeps,Direct},{{beam_types,_,_,_,_,[]},TypeDeps,Checks}] = Captures,
    [beam_types,binary,erlang,gb_trees,lists,maps,sofs] = DictDeps,
    [erlang,erts_internal,lists,maps,ordsets] = TypeDeps,
    Keys = [term_to_binary({F,A},[deterministic,{minor_version,2}]) ||
               {direct,beam_dict,F,A,_} <- Direct],
    824 = length(Keys),
    Keys = lists:uniq(Keys),
    28 = length([ok || {direct,beam_types,_,_,{value,_}} <- Checks]),
    true = lists:any(fun({direct,beam_dict,literal_table,_,
                          {exception,error,{badmap,_},[{maps,fold,[Fun,_,_],_}|_]}}) ->
                             is_function(Fun,3);
                        (_) -> false end,Direct),
    Cases = lists:sort([{M,F,length(Args),element(1,Result)}
                        || {direct,M,F,Args,Result} <- Direct ++ Checks]),
    52 = length(groups(Cases)),
    852 = length(Cases),
    Errors = length([exception || {beam_dict,_,_,exception} <- Cases]),
    313 = Errors,
    Projection = '-lambda_table/1-lc$^2/1-2-',
    [[{Projection,320},{lambda_table,321}],
     [{Projection,320},{Projection,321},{lambda_table,321}]] =
        [[{F,proplists:get_value(line,Info)} || {beam_dict,F,1,Info} <- Frames]
         || {direct,beam_dict,lambda_table,_,{exception,error,badarg,Frames}} <- Direct],
    Spec = #{prefix => "Assembler-",modules => 2,entries => 52,total => 852,errors => Errors,
             refused => 12,kinds => #{<<"direct">> => 852},
             helpers => [<<"binary">>,<<"digraph">>,<<"erlang">>,<<"erts_internal">>,
                         <<"ets">>,<<"gb_trees">>,<<"lists">>,<<"maps">>,<<"ordsets">>,
                         <<"queue">>,<<"sofs">>]},
    Modes = [callback_mode(Run,Mode,Cases,Captures,Spec) || Mode <- ["Managed","Beam","Isolated"]],
    #{privateBodies := 5,releaseCallbacks := 1} = Summary = compiler_module(Dict,Captures,Cases),
    #{privateBodies := 93,releaseCallbacks := 10} = Encoder = compiler_module(Types,Captures,Cases),
    175 = Negative = binary_to_integer(string:trim(file(Run,"compiler-rejections.txt"))),
    #{moduleCount => 2,mfaCount => 52,newMfas => 24,dictionaryCalls => 824,dependencyCalls => 28,
      privateBodies => 98,negativeGeneratorCases => Negative,directCaptureSha256 => hash(Bytes),
      modes => Modes,modules => [Summary,Encoder]}.
