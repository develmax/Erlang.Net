%% Generated modules are exercised through their public interfaces. Capture
%% in one process per module so ETS and process-dictionary state cannot leak.
library_capture(Root,Output) ->
    <<"29.2.1">> = string:trim(read(code:root_dir(),"releases/29/OTP_VERSION")),
    "17.1.4" = erlang:system_info(version),
    erlang:system_flag(backtrace_depth,8),
    ok = logger:set_primary_config(level,emergency),
    Plan = read(Root,"tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json"),
    #{<<"LibraryModules">> := Modules} = json:decode(Plan),
    11 = length(Modules),
    Captures = [library_process(Root,Row) || Row <- Modules],
    38 = lists:sum([length(Api) || {{_,_,_,Api,_,[]},_,_} <- Captures]),
    Cases = lists:append([Rows || {_,_,Rows} <- Captures]),
    Path = filename:join(Output,"library.etf"),
    ok = filelib:ensure_dir(Path),
    ok = file:write_file(Path,term_to_binary(Captures,[deterministic,{minor_version,2}])),
    Counts = lists:foldl(fun({Kind,_,_,_,_},Acc) ->
                              maps:update_with(Kind,fun(N) -> N+1 end,1,Acc)
                         end,#{},Cases),
    Errors = length([exception || {_,_,_,_,{exception,_,_,_}} <- Cases]),
    io:format("~p library modules, ~p calls, ~p exceptions, ~p~n",
              [length(Modules),length(Cases),Errors,Counts]).

library_process(Root,Row) ->
    library_process(Root,Row,fun library_cases/1).

library_process(Root,Row,Generate) ->
    Parent = self(),
    {Pid,Ref} = spawn_monitor(fun() ->
        process_flag(trap_exit,true),
        Parent ! {self(),library_module(Root,Row,Generate)}
    end),
    receive
        {Pid,Result} ->
            receive {'DOWN',Ref,process,Pid,normal} -> Result end;
        {'DOWN',Ref,process,Pid,Reason} -> error(Reason)
    after 30000 -> error({timeout,maps:get(<<"Module">>,maps:get(<<"Input">>,Row))})
    end.

library_module(Root,#{<<"Input">> := Input, <<"Closure">> := Graph,
                      <<"Functions">> := Functions},Generate) ->
    {M,Image,Sha,Exports,Imports,_} = pin(Root,Input),
    {M,Bytes,_} = code:get_object_code(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,[{attribute,_,file,{File,_}}|_]}}]}} =
        beam_lib:chunks(Bytes,[abstract_code]),
    true = list_to_binary(File) =:= maps:get(<<"StackFile">>,Input),
    ok = library_callbacks(M,Input,Bytes),
    ok = library_locals(M,Input,Graph,Bytes),
    Deps = [binary_to_atom(D) || D <- maps:get(<<"RequiredModules">>,Graph)],
    Bodies = Functions ++ maps:get(<<"PrivateFunctions">>,Graph),
    Resolved = lists:usort(lists:append([maps:get(<<"RegistryCalls">>,Fun) || Fun <- Bodies])),
    Resolved = lists:sort([mfa(Owner,F,A) || {Owner,F,A} <- library_imports(M,Imports)]),
    Cases = Generate(M),
    Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,_} <- Cases]),
    Exports = lists:usort([{F,length(Args)} || {_,_,F,Args,{value,_}} <- Cases]),
    io:format("~p ~p~n",[M,length(Cases)]),
    {{M,Image,Sha,Exports,Imports,[]},Deps,Cases}.

%% Verify release call-frame choices against LocT. Private source helpers
%% may be folded into callers. Their clause-failure locations are separate.
library_locals(M,Input,Graph,Bytes) ->
    {ok,{M,[{locals,Functions}]}} = beam_lib:chunks(Bytes,[locals]),
    Locals = lists:usort([fa(F,A) || {F,A} <- Functions]),
    ok = assembler_projections(M,Locals),
    ok = sharing_projections(M,Locals),
    ok = ssa_projections(M,Locals),
    ok = call_type_projections(M,Locals),
    Folded = maps:get(<<"Folded">>,Input,[]),
    Private = maps:get(<<"PrivateFunctions">>,Graph),
    Folded = lists:sort([Name || #{<<"Mfa">> := Name} <- Private, not lists:member(Name,Locals)]),
    Helpers = [begin
        [_,Arity] = binary:split(Name,<<"/">>),
        fa(binary_to_atom(<<"-inlined-",Name/binary,"-">>),binary_to_integer(Arity))
    end || #{<<"Mfa">> := Name, <<"ImplicitFunctionClause">> := true} <- Private,
           lists:member(Name,Folded)],
    Aliases = [fa(binary_to_atom(F),A-Free)
               || #{<<"ClauseName">> := F, <<"Arity">> := A, <<"Free">> := Free}
                    <- maps:get(<<"Callbacks">>,Input,[])],
    [] = (Aliases ++ Helpers) -- Locals,
    ok.

library_callbacks(M,Input,Bytes) ->
    case beam_lib:chunks(Bytes,["FunT",atoms]) of
        {ok,{M,[{"FunT",<<Count:32,Table/binary>>},{atoms,Atoms}]}} ->
            {ok,{M,Id}} = beam_lib:md5(Bytes),
            true = binary:encode_hex(Id) =:= maps:get(<<"CallbackFingerprint">>,Input),
            <<Old:27,_/bits>> = Id,
            Sites = maps:get(<<"Callbacks">>,Input),
            Count = length(Sites),
            Expected = [maps:with([<<"Name">>,<<"Arity">>,<<"Index">>,<<"Free">>],S) || S <- Sites],
            Expected = [begin
                           Old = Unique,
                           {N,Name} = lists:keyfind(N,1,Atoms),
                           #{<<"Name">> => atom_to_binary(Name), <<"Arity">> => Arity,
                             <<"Index">> => Index, <<"Free">> => Free}
                        end || <<N:32,Arity:32,_:32,Index:32,Free:32,Unique:32>> <= Table],
            ok;
        {error,beam_lib,{missing_chunk,_,"FunT"}} ->
            false = maps:is_key(<<"Callbacks">>,Input),
            false = maps:is_key(<<"CallbackFingerprint">>,Input),
            ok
    end.

library_imports(M,Imports) ->
    Metadata = [{erlang,get_module_info,A} || A <- [1,2]],
    {Inline,Extra} = case M of
        xmerl ->
            {[{erlang,exit,1}],[{erlang,hd,1}]};
        xmerl_validate ->
            {[{erlang,'=:=',2},{erlang,exit,1},{erlang,length,1},{erlang,throw,1}],
             [{erlang,setelement,3}]};
        xmerl_lib ->
            {[{erlang,'=:=',2},{erlang,'>=',2},{erlang,error,1}],
             [{erlang,'-',2},{erlang,setelement,3}]};
        xmerl_otpsgml -> {[],[{erlang,setelement,3}]};
        xmerl_uri -> {[{erlang,tuple_size,1}],[]};
        xmerl_xml_indent ->
            {[{erlang,'=:=',2},{erlang,error,1},{erlang,is_integer,1}],[]};
        xmerl_xpath_scan -> {[{erlang,exit,1}],[]};
        xmerl_ucs ->
            {[{erlang,'=:=',2},{erlang,'=/=',2},{erlang,'>=',2},
              {erlang,error,1},{erlang,exit,1}],[]};
        asn1ct_name -> {[{erlang,error,1},{erlang,exit,1}],[{erlang,send,2}]};
        rec_env -> {[{erlang,throw,1}],[{erlang,trunc,1}]};
        versions -> {[{erlang,error,1},{erlang,error,2}],[{erlang,tl,1}]};
        beam_call_types ->
            {[{erlang,'=:=',2},{erlang,abs,1},{erlang,'bsr',2},{erlang,error,1}],
             [{erlang,is_boolean,1},{erlang,setelement,3}]};
        beam_ssa ->
            {[{erlang,'=:=',2},{erlang,error,1}],
             [{erlang,'not',1},{erlang,setelement,3},{maps,get,3},{maps,put,3}]};
        beam_ssa_ss ->
            {[{erlang,error,1},{erlang,throw,1}],[{maps,get,3}]};
        beam_dict ->
            {[{erlang,'=:=',2},{erlang,error,1}],[{erlang,setelement,3}]};
        beam_types ->
            {[{erlang,'=/=',2},{erlang,'=:=',2},{erlang,error,1},{erlang,map_size,1},{maps,from_list,1}],
             [{erlang,'<',2},{erlang,'=<',2},{erlang,'bnot',1},{erlang,setelement,3},{erlang,tl,1}]};
        graph ->
            {[{erlang,'=:=',2},{erlang,'=/=',2},{erlang,error,1},{erlang,raise,3},{erlang,throw,1}],
             [{erlang,setelement,3},{maps,get,3}]};
        prettypr ->
            {[{erlang,'=:=',2},{erlang,error,1},{erlang,exit,1},{erlang,throw,1}],[]};
        asn1ct_eval_ext ->
            {[{erlang,error,1},{erts_internal,mc_iterator,1},{erts_internal,mc_refill,1},{maps,from_list,1}],[]};
        beam_bounds -> {[{erlang,'<',2},{erlang,'=:=',2},{erlang,'>=',2}],[]};
        core_lib -> {[{erlang,'=:=',2}],[]};
        eunit_striptests -> {[{erlang,error,1}],[{erlang,'not',1}]};
        inets_sup -> {[{erlang,'=:=',2},{erlang,error,1}],[]};
        reltool_fgraph -> {[],[{erlang,'-',2},{erlang,'/',2},{erlang,'+',2},{erlang,setelement,3}]};
        X when X =:= xmerl_sax_simple_dom; X =:= xmerl_sax_old_dom ->
            {[{erlang,throw,1}],[{erlang,setelement,3}]};
        _ -> {[],[]}
    end,
    [] = (Metadata ++ Inline) -- Imports,
    (Imports -- (Metadata ++ Inline)) ++ Extra.

library_calls(M,Inputs) ->
    [{direct,M,F,Args,call(M,F,Args)} || {F,Args} <- Inputs].

library_cases(xmerl_ucs = M) -> ucs_cases(M);
library_cases(xmerl_lib = M) -> xml_library_cases(M);
library_cases(xmerl_uri = M) -> uri_cases(M);
library_cases(xmerl_xpath_scan = M) -> xpath_cases(M);
library_cases(M) when M =:= xmerl_html; M =:= xmerl_xml; M =:= xmerl_sgml;
                      M =:= xmerl_otpsgml; M =:= xmerl_xml_indent ->
    xml_render_cases(M);
library_cases(beam_ssa_ss = M) -> sharing_cases(M);
library_cases(beam_ssa = M) -> ssa_cases(M);
library_cases(beam_dict = M) -> assembler_cases(M);
library_cases(beam_types = M) -> types_cases(M);
library_cases(graph = M) -> graph_cases(M);
library_cases(prettypr = M) -> prettypr_cases(M);
library_cases(asn1ct_eval_ext = M) ->
    Pairs = [{D,I} || D <- [asn1_NOVALUE,oid,{1,2,840}], I <- [asn1_NOVALUE,0,42]],
    Encodings = [{'octet-aligned',X} || X <- [[],[0,255],[a|b],<<>>,<<1,2>>,<<42:7>>,no]] ++
                [unknown,{'single-ASN1-type',<<1,2>>}],
    Tuples = [{'EXTERNAL',D,I,desc,Enc} || {D,I} <- Pairs, Enc <- Encodings],
    Maps = [#{'direct-reference' => D,'indirect-reference' => I,encoding => Enc,
              'data-value-descriptor' => Desc, extra => asn1_NOVALUE, preserved => ok}
            || {D,I} <- Pairs,Enc <- Encodings,Desc <- [asn1_NOVALUE,desc]],
    Additional = [maps:remove('data-value-descriptor',hd(Maps)),
                  maps:remove('direct-reference',hd(Maps)),
                  maps:merge(lists:last(Maps),maps:from_list([{K,case K rem 2 of 0 -> K; _ -> asn1_NOVALUE end}
                                                            || K <- lists:seq(1,140)]))],
    library_calls(M,[{transform_to_EXTERNAL1994,[T]} || T <- Tuples ++ samples()] ++
                    [{transform_to_EXTERNAL1994_maps,[V]} || V <- Maps ++ Additional ++ samples()]);
library_cases(beam_bounds = M) ->
    Wide = 1 bsl 270,
    Width = 1 bsl 125,
    Valid = [{0,0},{1,1},{0,3},{2,7},{4,11},{8,16},{17,33},{0,255},{1,Width},{Width,Width+1}],
    Extended = Valid ++ [{-11,-3},{-1,1},{'-inf',10},{-3,'+inf'},{'-inf','+inf'},{Wide,Wide+1},any],
    Bounds = [{bounds,[Op,R]} || Op <- [abs,'bnot',other], R <- Extended ++ samples()],
    Arithmetic = [{bounds,[Op,A,B]} || Op <- ['+','-','*','div','rem',max,min], A <- Extended,B <- Extended],
    Bits = [{bounds,[Op,A,B]} || Op <- ['band','bor','bxor','bsr','bsl'], A <- Valid,B <- Valid],
    Compare = [{F,[Op,A,B]} || F <- [relop,infer_relop_types], Op <- ['<','=<','>','>='],
                                A <- Extended,B <- Extended],
    Masks = [{is_masking_redundant,[A,B]} || A <- Extended ++ [none,{},[x]], B <- [-1,0,1,3,5,7,255,Wide-1,1.0,no]],
    Bad = [{F,[unknown,X,X]} || F <- [bounds,relop,infer_relop_types], X <- samples()],
    library_calls(M,Bounds ++ Arithmetic ++ Bits ++ Compare ++ Masks ++ Bad);
library_cases(core_lib = M) ->
    C = {c_literal,[],ok},
    V = {c_var,[],x},
    U = {c_var,[],y},
    P = {c_map_pair,[],C,V,U},
    Q = {c_record_pair,[],C,V},
    B = {c_bitstr,[],V,U,C,C,C},
    Pat = [V,U,C,{c_cons,[],U,V},{c_tuple,[],[V,U]},{c_binary,[],[B]},
           {c_map,[],C,[P],true},{c_record,[],C,C,[Q]},{c_alias,[],U,V}],
    Clauses = [{c_clause,[],[X],C,V} || X <- Pat],
    Terms = [V,U,C,{c_cons,[],U,V},{c_tuple,[],[U,V]},{c_values,[],[V,U]},
             {c_map,[],C,[P],false},P,{c_record,[],C,C,[Q]},Q,{c_binary,[],[B]},
             {c_fun,[],[U],V},{c_fun,[],[V],V},{c_let,[],[V],C,V},{c_let,[],[V],V,U},
             {c_letrec,[],[{U,V}],U},{c_seq,[],U,V},{c_apply,[],U,[C,V]},
             {c_call,[],U,C,[V]},{c_primop,[],C,[V]},{c_catch,[],V},
             {c_try,[],C,[V],V,[U],V},{c_try,[],V,[U],C,[V],V},
             {c_letrec,[],[unknown],V},{c_fun,[],[unknown],V},{c_binary,[],[unknown]},
             {c_values,[],[U|bad]},{c_tuple,[],[unknown]},{c_tuple,[],bad}] ++
             [{c_case,[],C,[Clause]} || Clause <- Clauses],
    library_calls(M,[{make_values,[X]} || X <- samples() ++ [[C],[V,U],[U|V],[unknown,V]]] ++
                  [{is_var_used,[Name,X]} || Name <- [x,y,z], X <- Terms ++ samples()]);
library_cases(sys_core_fold_lists = M) ->
    Descriptions = [{all,2},{any,2},{foreach,2},{map,2},{flatmap,2},{filter,2},{foldl,3},{foldr,3},
                    {mapfoldl,3},{mapfoldr,3},{shuffle,2},{sort,1}],
    Arguments = [{c_var,[],x},{c_literal,[ann],42},{c_tuple,[],[]}],
    Calls = [{call,[{c_call,Anno,m,f,[]},lists,F,lists:sublist(Arguments,A)]}
             || {F,A} <- Descriptions, Anno <- [[],[17],[{file,"unit.erl"},compiler_generated]]],
    library_calls(M,Calls ++ [{call,[X,other,map,[]]} || X <- samples()]);
library_cases(M) when M =:= eunit_autoexport; M =:= eunit_striptests ->
    Header = {attribute,1,module,unittest},
    Function = fun(Name,Arity) -> {function,2,Name,Arity,[]} end,
    Base = [Header,Function(alpha_test,0),Function(beta_test_,0),Function(gamma_exported_,0),
            Function(other,0),Function(eunit_wrapper_,1),Function(other_test,2)],
    Forms = [[],[Header],Base,[before|Base],tl(Base),
             [{attribute,1,module,{unit,[]}}|tl(Base)],
             [Header,{attribute,1,export,[{alpha_test,0},{other,0}]}|tl(Base)],
             Base ++ [Function(test,0)],Base ++ [Function(alpha_test,0)],
             [Header,Function(42,0)],[Header,{attribute,1,export,bad}],[Header|bad]],
    Options = [[],[{eunit_export_suffix,"_test"}],[{eunit_test_suffix,[]},{eunit_generator_suffix,"_test"}],
               [{eunit_test_suffix,no}], [{eunit_generator_suffix,42}], [unexpected]],
    library_calls(M,[{parse_transform,[Fs,Opts]} || Fs <- Forms,Opts <- Options] ++
                     [{parse_transform,[X,[]]} || X <- samples()]);
library_cases(dtls_listener_sup = M) ->
    library_listener(M);
library_cases(inets_sup = M) ->
    library_inets(M);
library_cases(reltool_fgraph = M) ->
    library_graph_cases(M);
library_cases(M) when M =:= xmerl_sax_old_dom; M =:= xmerl_sax_simple_dom ->
    library_dom(M).

library_listener(M) ->
    IP = {127,0,0,1},
    Port = 8443,
    Pair = [IP,Port],
    Start = [duplicate_start(M,start_link,[],M),lifecycle(M,start_link,[],M)] ++
            [request(M,start_child,M,[Args]) || Args <- [[hello],[],bad,[x|y],#{mode => test}]],
    Setup = library_calls(M,[{lookup_listener,Pair},{register_listener,[missing|Pair]},{init,[[]]},
                             {lookup_listener,Pair},{init,[again]}]),
    {Pid,Ref} = spawn_monitor(fun() -> ok end),
    receive {'DOWN',Ref,process,Pid,normal} -> ok end,
    Live = lists:append([begin
        Row = case Owner of
            current -> {self(),self()};
            absent -> {undefined,self()};
            dead -> {Pid,self()};
            stale -> {undefined,Pid}
        end,
        true = M:register_listener(Row,IP,Port),
        Actual = M:lookup_listener(IP,Port),
        Answer = case Actual of
            {ok,Caller} when Caller =:= self() -> {ok,current};
            {error,already_listening} when Owner =:= current -> Actual;
            undefined when Owner =:= stale -> Actual
        end,
        [{listener,M,register_listener,[Owner|Pair],{value,true}},
         {listener,M,lookup_listener,Pair,{value,Answer}}]
    end || Owner <- [current,absent,dead,stale]]),
    Tail = library_calls(M,[{lookup_listener,Pair},
                             {register_listener,[malformed|Pair]},{lookup_listener,Pair},
                             {register_listener,[{undefined,invalid}|Pair]},{lookup_listener,Pair},
                             {register_listener,[bad,[],1]},{lookup_listener,[[],1.0]},
                             {lookup_listener,[[],1]}]),
    true = ets:delete(M),
    Start ++ Setup ++ Live ++ Tail.

library_inets(M) ->
    Start = [duplicate_start(M,start_link,[],M)],
    Inputs = [[],[{httpd,site},{httpc,client}], [{httpc,one},{httpc,two},{httpc,three}],
              [{httpc,one},{httpc,{default,all}},{httpd,port,root},{httpc,two}],
              [skip,{other,ignored},{httpc},{httpd,site},{httpc,1,2}],
              bad,{},[{httpd,one}|bad],[skip|bad],[{httpc,one}|bad]],
    Before = application:get_env(inets,services),
    Configured = try [begin
            ok = application:set_env(inets,services,Services),
            {ok,Services} = application:get_env(inets,services),
            {environment,{M,[{services,Services}]},init,[[]],call(M,init,[[]])}
        end || Services <- Inputs]
    after
        case Before of
            undefined -> ok = application:unset_env(inets,services);
            {ok,Existing} -> ok = application:set_env(inets,services,Existing)
        end
    end,
    Start ++ Configured ++ library_calls(M,[{init,[X]} || X <- samples()]).

library_dom(M) ->
    Empty = M:initial_state(),
    Prefix = "d",
    Uri = "urn:demo",
    QName = {Prefix,"root"},
    Child = {[],"leaf"},
    Attrs = [{[],[],"x","1"},{Uri,Prefix,"label","two"}],
    Open = {startElement,Uri,"root",QName,Attrs},
    Nested = {startElement,[],"leaf",Child,[]},
    Close = {endElement,[],"leaf",Child},
    Events = [startDocument,{processingInstruction,"xml",[{"version","1.0"},{"encoding","UTF-8"},{"other","item"}]},
              {startPrefixMapping,[],Uri},{startPrefixMapping,Prefix,Uri},Open,{characters,"title"},
              {comment,"hello"},{processingInstruction,"display","value"},Nested,{ignorableWhitespace," "},
              {characters,[16#20AC,16#1F642]},Close,{endElement,Uri,"root",QName},
              {endPrefixMapping,Prefix},{endPrefixMapping,[]},endDocument],
    {Sequence,State} = lists:mapfoldl(fun(E,S0) ->
        {value,S1} = Result = call(M,event,[E,15,S0]),
        {{direct,M,event,[E,15,S0],Result},S1}
    end,Empty,Events),
    Parent = M:event(Open,1,M:event(startDocument,0,Empty)),
    Branch = M:event(Nested,1,Parent),
    Invalid = [{event,[{endElement,[],"wrong",{[],"wrong"}},1,Branch]},
               {event,[{startElement,Uri,bad,bad,[]},2,Empty]},
               {event,[{startElement,Uri,"root",QName,[bad]},0,Parent]},
               {event,[{startElement,Uri,"root",QName,[{[],[],[],[]} | bad]},0,Parent]},
               {event,[{processingInstruction,"xml",malformed},0,Parent]},
               {event,[{startPrefixMapping,Prefix,bad},0,Parent]},
               {event,[{startElement,Uri,"root",QName,[]},0,setelement(3,Empty,[bad])]}],
    library_calls(M,[{initial_state,[]},{get_dom,[Empty]}]) ++ Sequence ++
    library_calls(M,[{get_dom,[State]},{get_dom,[Parent]},{get_dom,[Branch]},{event,[endDocument,1,Parent]}] ++
                    Invalid ++ [{get_dom,[X]} || X <- samples()] ++
                    [{event,[E,ignored,X]} || E <- [startDocument,endDocument,unknown], X <- samples()]).

library_graph_cases(M) ->
    A = node_a,
    B = node_b,
    E = {A,B},
    Nodes = [A,B],
    Edge = {fg_e,10.0,10.0},
    Vertex = fun(X,Y,Type) -> {fg_v,{X,Y},{0.0,0.0},5.0,1.0,Type,default,undefined,false} end,
    V1 = Vertex(10.0,20.0,dynamic),
    V2 = Vertex(40.0,35.0,static),
    Inputs = [{new,[]},{is_defined,[A,[]]},{get,[A,[]]},{add,[A,first,[]]},{get,[A,[]]},
              {set,[A,second,[A]]},{is_defined,[A,[]]},{get,[A,[]]},{add,[B,third,[A]]},
              {size,[Nodes]},{foreach,[fun erlang:tuple_size/1,Nodes]},
              {foldl,[fun erlang:append_element/2,seed,Nodes]},
              {mapfoldl,[fun erlang:max/2,0,Nodes]},{get,[A,Nodes]},
              {set,[A,one,Nodes]},{set,[B,two,Nodes]},{map,[fun erlang:tuple_to_list/1,Nodes]},
              {get,[A,Nodes]},{del,[B,Nodes]},{get,[B,Nodes]},{del,[A,[A,A]]},
              {add,[A,V1,[]]},{add,[B,V2,[A]]},{add,[E,Edge,[]]},{get,[A,Nodes]},
              {step,[[],[]]},{step,[[B],[]]},{step,[Nodes,[E],{0.0,0.0}]},{get,[A,Nodes]},
              {step,[Nodes,[E],{10.0,20.0}]},{get,[A,Nodes]},{get,[B,Nodes]},{step,[Nodes,[E]]},
              {step,[Nodes,[E],bad]},{foreach,[bad,Nodes]},{map,[bad,Nodes]},{foldl,[bad,0,Nodes]},
              {mapfoldl,[bad,0,Nodes]},{foreach,[fun erlang:abs/1,Nodes]},
              {map,[fun erlang:max/2,Nodes]},{foldl,[fun erlang:tuple_size/1,0,Nodes]},
              {mapfoldl,[fun erlang:min/2,0,Nodes]},
              {set,[B,V1,Nodes]},{step,[Nodes,[E],{0.0,0.0}]},{get,[A,Nodes]},{get,[B,Nodes]},
              {del,[A,Nodes]},{del,[B,[B]]},{del,[E,[E]]}],
    library_calls(M,Inputs ++ [{size,[X]} || X <- samples()] ++
                  [{F,[bad,X]} || F <- [foreach,map], X <- [[],none,[A|bad]]]).
