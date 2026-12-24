#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([Directory]) ->
    Key = {otp_contract_audit, isolated_key},
    Cases = [{persistent_term,get,[Key,absent]},
    {persistent_term,put,[Key,{value,17}]},{persistent_term,get,[Key]},
    {persistent_term,put_new,[Key,other]},{persistent_term,get,[Key]},
    {persistent_term,erase,[Key]},{persistent_term,erase,[Key]},
    {persistent_term,put_new,[Key,other]},{persistent_term,get,[Key]},
    {persistent_term,erase,[Key]},{persistent_term,get,[Key]},
    {records,create,[otp_audit_absent,rec,#{},#{}]},{records,get,[field,not_a_record]},
    {records,get_definition,[otp_audit_absent,rec]},{records,get_field_names,[not_a_record]},
    {records,is_exported,[not_a_record]},{records,update,[not_a_record,otp_audit_absent,rec,#{}]},
    {lists,reverse,[[1,2],tail]},{binary,compile_pattern,[<<>>]},
    {records,get_name,[not_a_record]},{records,get_module,[not_a_record]},
    {erlang,apply,[erlang,abs,[-7]]},
    {erl_comment_scan,string,["% x\n"]},{error_logger,limit_term,[{ok,42}]},
    {logger,compare_levels,[info,warning]},{erlang,abs,[-5]},
    {erlang,min,[1,1.0]},{erlang,max,[1.0,1]},{erlang,min,[2,1]},{erlang,max,[1,2]},
    {erlang,is_builtin,[erlang,min,2]},{erlang,is_builtin,[erlang,max,2]},{erpc,reqids_new,[]},
    {rpc,multicall,[[],erlang,node,[]]},{erts_internal,cmp_term,[1,1.0,true,false]},
    {code,objfile_extension,[]},{lists,sort,[[3,2,1,2]]},{queue,from_list,[[1,2,3]]},
    {proplists,get_value,[a,[{a,1},{a,2}]]},{ordsets,from_list,[[b,a,a]]},
    {maps,get,[a,#{a=>1}]},{binary,split,[<<"a:b">>,<<":">>]},{math,sqrt,[4]},
    {string,uppercase,["Hello"]},{unicode,characters_to_binary,[[1040,128578]]},
    {io,printable_range,[]},{file,native_name_encoding,[]},{gen_event,behaviour_info,[callbacks]},
    {gen_statem,behaviour_info,[callbacks]},{supervisor,check_childspecs,[[]]},
    {timer,seconds,[12]},{unicode_util,spec_version,[]},{ets,info,[otp_audit_absent]},
    {dets,info,[otp_audit_absent]},{gen_server,behaviour_info,[callbacks]},
    {sys,debug_options,[[]]},{application,behaviour_info,[callbacks]},
    {binary,at,[<<1>>,1]},{lists,nth,[0,[a]]},{maps,get,[missing,#{}]},
    {math,sqrt,[-1]},{queue,head,[{[],[]}]},{ordsets,union,[[2,1],[1]]},
    {erlang,element,[2,{one}]},{unicode,characters_to_list,[<<255>>]},
    {erts_internal,cmp_term,[#{a=>1,b=>2},#{a=>2,b=>1},true,false]}],
    Left = [1,2,4],
    Right = [2,3,4],
    Sets = [{new,[]},{is_set,[Left]},{is_set,[[1,1.0]]},{size,[Left]},
            {is_empty,[[]]},{to_list,[Left]},{is_element,[1.0,Left]},
            {add_element,[3,Left]},{del_element,[1.0,Left]},
            {union,[[Left,Right]]},{union,[Left,Right]},
            {intersection,[[Left,Right]]},{intersection,[Left,Right]},
            {is_equal,[[1],[1.0]]},{is_disjoint,[Left,Right]},
            {subtract,[Left,Right]},{is_subset,[Left,Right]},
            {fold,[fun erlang:max/2,0,Left]},
            {filter,[fun erlang:is_integer/1,[1,2,b]]},
            {map,[fun erlang:abs/1,[-2,-1,1,2]]},
            {filtermap,[fun erlang:is_integer/1,[1,2,b]]}],
    Dict = [{1,-2},{3,4}],
    DictCases = [{new,[]},{is_key,[1.0,Dict]},{is_key,[2,Dict]},{to_list,[Dict]},
        {from_list,[[{3,a},{1,b},{1.0,c},{3,d}]]},{from_list,[[a]]},
        {size,[Dict]},{size,[bad]},{is_empty,[[]]},{is_empty,[Dict]},
        {fetch,[3,Dict]},{fetch,[2,Dict]},{find,[1.0,Dict]},{find,[4,Dict]},
        {fetch_keys,[Dict]},{erase,[1.0,Dict]},{erase,[4,Dict]},{take,[3,Dict]},
        {take,[2,Dict]},{store,[2,b,Dict]},{store,[1.0,a,Dict]},
        {append,[a,2,[{a,[1]}]]},{append_list,[a,[2,3],[{a,[1]}]]},
        {update,[1.0,fun erlang:abs/1,Dict]},{update,[4,fun erlang:abs/1,Dict]},
        {update,[0,fun erlang:abs/1,42,Dict]},{update,[3,fun erlang:abs/1,99,Dict]},
        {update_counter,[3,1.5,Dict]},{update_counter,[1,foo,Dict]},
        {fold,[fun erlang:insert_element/3,{},[]]},
        {fold,[fun erlang:setelement/3,42,[{1,{a}}]]},
        {map,[fun erlang:max/2,Dict]},{filter,[fun erlang:'>'/2,Dict]},
        {filter,[fun erlang:max/2,Dict]},{merge,[fun erlang:setelement/3,[{1,{a}},{3,y}],[{1.0,b},{2,x}]]},
        {merge,[bad,[],[]]},{is_key,[1,[{1,a}|bad]]}],
    All = internal_cases() ++ annotation_cases() ++ posix_cases() ++ Cases ++ base64_cases() ++ dictionary_matrix() ++ list_cases() ++ collection_cases() ++ binary_math_cases() ++ [{ordsets,F,A} || {F,A} <- Sets] ++ [{orddict,F,A} || {F,A} <- DictCases],
    Rows = [[M,F,A,try {ok,observe(M,F,A)} catch Class:Reason -> {Class,Reason} end]
            || {M,F,A} <- All ++ heap_cases()],
    Modules = lists:usort([M || {M,_,_} <- All]),
    Catalog = maps:from_list([{M, image(M)} || M <- Modules]),
    Root = code:root_dir(),
    {ok, Version} = file:read_file(filename:join([Root,"releases",erlang:system_info(otp_release),"OTP_VERSION"])),
    Data = term_to_binary(Rows),
    Manifest = #{tag => <<"OTP-", (string:trim(Version))/binary>>, modules => Catalog, sets_sha256 => maps:get(sha256,image(sets)),
                 cases_sha256 => binary:encode_hex(crypto:hash(sha256,Data))},
    ok = file:write_file(filename:join(Directory,"contracts.json"),json:encode(Manifest),[exclusive]),
    ok = file:write_file(filename:join(Directory,"cases.etf"),Data,[exclusive]).

image(M) ->
    Pattern = filename:join([code:root_dir(),"lib","*","ebin",atom_to_list(M) ++ ".beam"]),
    [Path] = filelib:wildcard(Pattern),
    {ok, Bytes} = file:read_file(Path),
    {ok, {M, [{exports, Exports}]}} = beam_lib:chunks(Bytes,[exports]),
    Names = [iolist_to_binary([atom_to_binary(N),"/",integer_to_binary(A)]) ||
             {N,A} <- Exports, N =/= module_info],
    Builtins = [iolist_to_binary([atom_to_binary(N),"/",integer_to_binary(A)]) ||
                {N,A} <- Exports, erlang:is_builtin(M,N,A)],
    #{sha256 => binary:encode_hex(crypto:hash(sha256,Bytes)), exports => lists:sort(Names),
      builtins => lists:sort(Builtins)}.

%% Keep the input construction on the oracle side. Each backend receives the same ETF terms.
collection_cases() ->
    Q = queue:from_list([a,2,b,2]),
    Pred = fun erlang:is_atom/1,
    Queue = [{F,[Q]} || F <- [daeh,drop,drop_r,get,get_r,head,init,is_empty,is_queue,
                             lait,last,len,liat,out,out_r,peek,peek_r,reverse,tail,to_list]]
        ++ [{F,[Pred,Q]} || F <- [all,any,delete_with,delete_with_r,filter,filtermap]]
        ++ [{F,[2,Q]} || F <- [cons,delete,delete_r,in,in_r,member,split]]
        ++ [{new,[]},{snoc,[Q,3]},{join,[Q,Q]},{fold,[fun erlang:max/2,0,Q]},
            {split,[5,Q]},{out,[{[],[]}]},{is_queue,[{[],bad}]}],
    P = [a,{b,2},{a,false},{a,[3]},c],
    Stages = [{aliases,[{a,z}]},{negations,[{c,d}]}],
    Props = [{F,[a,P]} || F <- [append_values,delete,get_all_values,get_bool,is_defined,lookup,lookup_all]]
        ++ [{F,[P]} || F <- [compact,get_keys,to_map,unfold]]
        ++ [{expand,[[{a,[x,y]}],P]},{from_map,[#{a=>true,b=>2}]},{get_value,[x,P,missing]},{get_keys,[[{1,a},{1.0,b},{1,a}]]},
            {normalize,[P,Stages]},{property,[{a,true}]},{property,[a,false]},{split,[P,[a,c]]},
            {substitute_aliases,[[{a,x}],P]},{substitute_negations,[[{a,z}],P]},{to_map,[P,Stages]}],
    M = #{1=>-1,2=>2},
    K = #{1=>{a}},
    Combine = fun erlang:setelement/3,
    Maps = [{F,[M]} || F <- [iterator,keys,size,to_list,values]]
        ++ [{F,[1,M]} || F <- [find,is_key,remove,take]]
        ++ [{F,[[1],M]} || F <- [with,without]]
        ++ [{F,[fun erlang:'>'/2,M]} || F <- [filter,filtermap,foreach]]
        ++ [{fold,[fun erlang:insert_element/3,{},K]},{from_keys,[[a,b,a],1]},{from_list,[[{a,1},{a,2}]]},
            {get,[3,M,none]},{groups_from_list,[Pred,[a,1,b]]},
            {groups_from_list,[Pred,fun erlang:abs/1,[-1,2]]},{intersect,[K,M]},
            {intersect_with,[Combine,K,M]},{is_iterator_valid,[maps:iterator(M)]},
            {iterator,[M,ordered]},{map,[fun erlang:max/2,M]},{merge,[M,K]},
            {merge_with,[Combine,K,M]},{new,[]},{next,[maps:iterator(M)]},{put,[3,c,M]},
            {update,[1,b,M]},{update,[3,b,M]},{update_with,[1,fun erlang:abs/1,M]},
            {update_with,[3,fun erlang:abs/1,42,M]}],
    [{queue,F,A} || {F,A} <- Queue] ++ [{proplists,F,A} || {F,A} <- Props]
        ++ [{maps,F,A} || {F,A} <- Maps].

binary_math_cases() ->
    B = <<"a:b:c">>,
    Sep = <<":">>,
    Binary = [{F,[B]} || F <- [bin_to_list,copy,decode_unsigned,encode_hex,first,last,referenced_byte_size]]
        ++ [{F,[B,Sep]} || F <- [match,matches]]
        ++ [{F,[B,Sep,[{scope,{2,3}}]]} || F <- [match,matches]]
        ++ [{F,[[B,<<"a:x:c">>]]} || F <- [longest_common_prefix,longest_common_suffix]]
        ++ [{bin_to_list,[B,{1,2}]},{bin_to_list,[B,4,-2]},{copy,[B,3]},
            {decode_hex,[<<"aaFF">>]},{decode_hex,[<<"xy">>]},{decode_unsigned,[B,little]},
            {encode_hex,[B,lowercase]},{encode_unsigned,[256]},{encode_unsigned,[513,little]},
            {join,[[B,B],Sep]},{list_to_bin,[[1,[2],B]]},{part,[B,{2,-1}]},{part,[B,1,2]},
            {replace,[B,Sep,<<"!">>]},{replace,[B,Sep,<<"!">>,[global]]},{split,[B,Sep,[global]]}],
    Math = [{F,[0]} || F <- [asin,asinh,atan,atanh,cos,cosh,erf,erfc,exp,sin,sinh,tan,tanh]]
        ++ [{F,[1]} || F <- [acos,acosh,log,log10,log2]]
        ++ [{pi,[]},{tau,[]},{ceil,[-1.75]},{floor,[-1.75]},{pow,[2,5]},{atan2,[0,1]},
            {fmod,[7,2]},{log,[0]},{pow,[-1,0.5]}],
    [{binary,F,A} || {F,A} <- Binary] ++ [{math,F,A} || {F,A} <- Math].

list_cases() ->
    L = [1,2,3],
    R = [2,4,6],
    P = [{1,a},{2,b}],
    Q = [{2,c},{3,d}],
    Pred = fun erlang:is_integer/1,
    Less = fun erlang:'=<'/2,
    Add = fun erlang:'+'/2,
    Insert = fun erlang:insert_element/3,
    Rows = [{F,[L]} || F <- [droplast,enumerate,last,max,min,reverse,sum,uniq,usort]]
        ++ [{F,[Pred,[1,a,3]]} || F <- [all,any,dropwhile,filter,filtermap,foreach,partition,search,splitwith,takewhile,zf]]
        ++ [{F,[2,L]} || F <- [delete,enumerate,member,nth,nthtail,split]]
        ++ [{F,[L,R]} || F <- [append,merge,prefix,subtract,suffix,umerge,zip]]
        ++ [{F,[[L,R]]} || F <- [append,flatlength,flatten,merge,umerge]]
        ++ [{F,[2,1,P]} || F <- [keydelete,keyfind,keymember,keysearch,keytake]]
        ++ [{F,[2,1,P,{2,x}]} || F <- [keyreplace,keystore]]
        ++ [{F,[1,P,Q]} || F <- [keymerge,ukeymerge]]
        ++ [{F,[1,lists:reverse(P),lists:reverse(Q)]} || F <- [rkeymerge,rukeymerge]]
        ++ [{F,[Add,0,L]} || F <- [foldl,foldr]]
        ++ [{F,[fun lists:split/2,L,[1,1]]} || F <- [mapfoldl,mapfoldr]]
        ++ [{F,[Less,L,R]} || F <- [merge,umerge]]
        ++ [{F,[Less,[2,1,2]]} || F <- [sort,usort]]
        ++ [{F,[L,R,[3,7]]} || F <- [merge3,umerge3,zip3]]
        ++ [{F,[lists:reverse(L),lists:reverse(R)]} || F <- [rmerge,rumerge]]
        ++ [{F,[Less,lists:reverse(L),lists:reverse(R)]} || F <- [rmerge,rumerge]]
        ++ [{F,[lists:reverse(L),lists:reverse(R),[7,3]]} || F <- [rmerge3,rumerge3]]
        ++ [{F,[1,lists:reverse(P)]} || F <- [keysort,ukeysort]]
        ++ [{concat,[[a,12,"z"]]},{duplicate,[3,a]},{enumerate,[1,2,L]},
            {flatmap,[fun erlang:tuple_to_list/1,P]},{flatten,[[L,R],tail]},{join,[x,L]},
            {keymap,[fun erlang:abs/1,1,P]},{map,[fun erlang:abs/1,[-1,2]]},
            {seq,[1,4]},{seq,[5,1,-2]},{sublist,[L,2]},{sublist,[L,2,2]},
            {uniq,[fun erlang:abs/1,[1,-1,2]]},{unzip,[P]},{unzip3,[[{a,b,c}]]},
            {zip,[L,[a],trim]},{zip3,[L,R,[a],trim]},
            {zipwith,[Add,L,R]},{zipwith,[Add,L,[1],trim]},
            {zipwith3,[Insert,[1],[{}],[a]]},{zipwith3,[Insert,[1],[{}],L,trim]}],
    [{lists,F,A} || {F,A} <- Rows].
%% Include malformed tails and exact-distinct keys which compare equal numerically.
dictionary_matrix() ->
    Domains = [[], [{1,a}], [{1,2},{3,4}], [{1,[a]}], [{1,[a|b]}],
               [{1,a}|bad], [bad], bad, [{#{a=>1},2}], [{1.0,a},{1,b}]],
    Calls = fun(K,D) ->
        [{F,[K,D]} || F <- [is_key,fetch,find,erase,take]]
        ++ [{store,[K,x,D]},{append,[K,x,D]},{append_list,[K,[x,y],D]},
            {update,[K,fun erlang:abs/1,D]},{update,[K,fun erlang:abs/1,zero,D]},
            {update_counter,[K,1,D]}]
    end,
    [{orddict,F,A} || D <- Domains, K <- [0,1,1.0,2,3,4,#{a=>1}], {F,A} <- Calls(K,D)]
    ++ [{orddict,F,[D]} || D <- Domains, F <- [from_list,is_empty,to_list,size,fetch_keys]]
    ++ [{orddict,merge,[fun erlang:setelement/3,L,R]} || L <- Domains, R <- Domains].

base64_cases() ->
    Data = [<<>>,<<"M">>,<<"Ma">>,<<"Man">>,<<251,255,0,1>>,list_to_binary(lists:seq(0,255))],
    Options = [#{},#{mode=>urlsafe},#{padding=>false},#{mode=>urlsafe,padding=>false}],
    Enc = [encode,encode_to_string],
    Dec = [decode,decode_to_string,mime_decode,mime_decode_to_string],
    [{base64,F,[<<"TWFu">>]} || F <- Enc ++ Dec]
    ++ [{base64,F,[I,O]} || D <- Data, O <- Options, I <- [D,binary_to_list(D)], F <- Enc]
    ++ [{base64,F,[I,O]} || D <- Data, O <- Options, B <- [base64:encode(D,O)],
                            I <- [B,binary_to_list(B)], F <- Dec]
    ++ [{base64,F,[I]} || F <- Dec, I <- [<<"A">>,<<"AA">>,<<"AAA">>,<<"AA=">>,
        <<" T W\rF\nu ">>,<<"AA==A">>,<<"T!W=F#u">>,<<"AAAA====">>,<<"====">>,<<"?abc">>,bad]]
    ++ [{base64,F,[I,O]} || F <- Dec, O <- [#{},#{padding=>false}],
        B <- [<<"AA=A">>,<<"AA==">>,<<"!">>,<<"=A==">>,<<"A=AA">>,<<"A===">>,
              <<"T=WFu">>,<<"TQ=A=">>,<<"TQ= = !!!">>,<<"??">>,<<"A??=">>,<<"A A A A">>],
        I <- [B,binary_to_list(B)]]
    ++ [{base64,F,[I]} || F <- Enc ++ Dec, I <- [[bad],[1|tail],<<1:1>>]]
    ++ [{base64,format_error,[Reason,[]]} || Reason <- [missing_padding,badarg]].

annotation_cases() ->
    Values = [0,42,{3,4},-8,[],bad,{1,0},[{location,1}],
              [{text,"a\\nb"},{location,{3,2}}],[{location,7},{generated,true},{record,true}],
              [{location,2},{text,"z\\n"},{end_location,{6,2}}],[{file,<<"a">>}],
              [{location,{1,2}},{location,4}],[{location,8},{generated,false}],
              [{location,4,extra}],[{location,2},{text,undefined}],
              [{generated,true,extra}],[{location,5},{text,"x\ny\n"}],
              [{location,{3,4}},{text,[16#1F642,13,10,9]}],1 bsl 100],
    Updates = [{set_file,"demo.erl"},{set_file,<<"src">>},{set_file,bad},
               {set_text,"hello"},{set_text,bad},{set_generated,true},{set_generated,false},
               {set_record,true},{set_record,false},{set_line,7},{set_line,-1},
               {set_location,{5,9}},{set_location,1},{set_end_location,{8,3}},{set_end_location,bad}],
    [{erl_anno,F,[V]} || V <- Values, F <- [new,from_term,to_term,is_anno,location,
                                            line,column,generated,text,record,file,end_location]]
    ++ [{erl_anno,F,[A,V]} || V <- Values, {F,A} <- Updates].

posix_cases() ->
    Codes = [e2big,eacces,eaddrinuse,eaddrnotavail,eadv,eafnosupport,eagain,ealign,
             ealready,ebade,ebadf,ebadfd,ebadmsg,ebadr,ebadrpc,ebadrqc,
             ebadslt,ebfont,ebusy,echild,echrng,ecomm,econnaborted,econnrefused,
             econnreset,edeadlk,edeadlock,edestaddrreq,edirty,edom,edotdot,edquot,
             eduppkg,eexist,efault,efbig,eftype,ehostdown,ehostunreach,eidrm,
             einit,einprogress,eintr,einval,eio,eisconn,eisdir,eisnam,
             elbin,el2hlt,el2nsync,el3hlt,el3rst,elibacc,elibbad,elibexec,
             elibmax,elibscn,elnrng,eloop,emfile,emlink,emsgsize,emultihop,
             enametoolong,enavail,enet,enetdown,enetreset,enetunreach,enfile,enoano,
             enobufs,enocsi,enodata,enodev,enoent,enoexec,enolck,enolink,
             enomem,enomsg,enonet,enopkg,enoprotoopt,enospc,enosr,enostr,
             enosym,enosys,enotblk,enotconn,enotdir,enotempty,enotnam,enotsock,
             enotsup,enotty,enotuniq,enxio,eopnotsupp,eoverflow,eperm,epfnosupport,
             epipe,eproclim,eprocunavail,eprogmismatch,eprogunavail,eproto,eprotonosupport,eprototype,
             erange,erefused,eremchg,eremdev,eremote,eremoteio,eremoterelease,erofs,
             erpcmismatch,erremote,eshutdown,esocktnosupport,espipe,esrch,esrmnt,estale,
             esuccess,etime,etimedout,etoomanyrefs,etxtbsy,euclean,eunatch,eusers,
             eversion,ewouldblock,exdev,exfull,nxdomain,exbadport,exbadseq],
    [{erl_posix_msg,message,[Code]} || Code <- Codes ++ [unknown,'ошибка',1,[]]].

%% Derive positive inputs from the reference BEAM, including wildcard clauses.
internal_cases() ->
    Pairs = literal_clauses(erl_internal),
    Predicates = [bif,guard_bif,new_type_test,old_type_test,type_test,is_type,
                  arith_op,bool_op,comp_op,list_op,send_op,op_type],
    Module = {attribute,1,module,demo},
    Callback = {attribute,2,callback,{{handle,1},[]}},
    Optional = {attribute,3,optional_callbacks,[{handle,1}]},
    Forms = [[Module],[Module,Callback,Optional],[Module,Callback,Callback],
             [Module,Callback,{attribute,4,optional_callbacks,[{bad,-1}]}],
             [Module,{attribute,2,callback,bad}],[],bad],
    Keys = lists:usort([Args || {_,_,Args} <- Pairs]),
    Pairs ++ literal_clauses(otp_internal)
    ++ [{erl_internal,F,A} || F <- Predicates, A <- [[abs,1],[foo,0],[is_atom,1],
        [integer,1],[foo,-1],[abs,1 bsl 100],[42,1],[a,b]]]
    ++ [{erl_internal,bif,[erlang|A]} || A <- Keys]
    ++ [{erl_internal,type_test,A} || {_,F,A} <- Pairs, F == new_type_test orelse F == old_type_test]
    ++ [{erl_internal,guard_bif,A} || {_,new_type_test,A} <- Pairs]
    ++ [{erl_internal,bif,[other,abs,1]},{erl_internal,bif,[bad,bad,bad]}]
    ++ [{erl_internal,add_predefined_functions,[L]} || L <- Forms]
    ++ [{otp_internal,F,A} || F <- [obsolete,obsolete_type,obsolete_callback],
                              A <- [[unknown,nothing,0],[random,42,bad],[foo,bar,1 bsl 70]]].

literal_clauses(M) ->
    {module,M} = code:ensure_loaded(M),
    {ok,{M,[{abstract_code,{raw_abstract_v1,Forms}}]}} =
        beam_lib:chunks(code:which(M),[abstract_code]),
    [{M,F,[literal(P) || P <- Args]} || {function,_,F,N,Clauses} <- Forms,
        erlang:function_exported(M,F,N), {clause,_,Args,[],_} <- Clauses,
        lists:all(fun({atom,_,_}) -> true; ({integer,_,_}) -> true;
                     ({var,_,'_'}) -> true; (_) -> false end, Args)].

literal({var,_,'_'}) -> wildcard;
literal({_,_,V}) -> V.

heap_cases() ->
    Min = min_heap_size, Bin = min_bin_vheap_size,
    Query = [{erlang,system_info,[K]} || K <- [Min,Bin,max_heap_size]],
    Changes = [{erlang,system_flag,[K,V]} || K <- [Min,Bin], V <- [-1,bad,0,1,234,1000]],
    Children = [{erlang,F,[timer,sleep,[10000],Opts]} || F <- [spawn_opt,spawn_request],
        Opts <- [[],[{Min,0},{Bin,0}],[{Min,234},{Bin,50000}],
                 [{Min,50000},{Min,234},{fullsweep_after,9}],[{Min,-1}]]],
    Max = max_heap_size,
    Flags = [{erlang,system_flag,[Max,#{size=>0,kill=>false}]},
             {erlang,system_flag,[Max,#{size=>0,error_logger=>false}]},
             {erlang,system_flag,[Max,0]}],
    Extra = [{erlang,F,[timer,sleep,[10000],[{Max,V}]]} || F <- [spawn_opt,spawn_request],
             V <- [100,100000,#{size=>200000,kill=>false,error_logger=>false,include_shared_binaries=>true},
                   0,#{size=>0,include_shared_binaries=>true},#{size=>0,kill=>true}]],
    [{erlang,process_flag,[Max,V]} || V <- [100,100000,#{size=>200000,kill=>false},0,#{size=>0,kill=>true}]] ++
    Query ++ Children ++ Changes ++ Flags ++ Query ++ Children ++ Extra ++
        [{erlang,system_flag,[Max,#{size=>0,kill=>true,error_logger=>true}]}] ++
        [{erlang,process_info,[audit_self,[Min,Bin,max_heap_size]]},
         {erlang,system_flag,[Min,233]},{erlang,system_flag,[Bin,46422]}].

observe(erlang,process_info,[audit_self,Keys]) -> process_info(self(),Keys);
observe(erlang,F,[timer,sleep,_,_]=A) when F == spawn_opt; F == spawn_request ->
    case apply(erlang,F,A) of
        P when is_pid(P) -> child_policy(P);
        Ref -> receive
            {spawn_reply,Ref,ok,Child} -> child_policy(Child);
            {spawn_reply,Ref,error,Reason} -> {error,Reason}
        after 5000 -> error(no_spawn_reply) end
    end;
observe(M,F,A) -> apply(M,F,A).

child_policy(P) ->
    try process_info(P,[min_heap_size,min_bin_vheap_size,max_heap_size,fullsweep_after,garbage_collection])
    after exit(P,kill) end.
