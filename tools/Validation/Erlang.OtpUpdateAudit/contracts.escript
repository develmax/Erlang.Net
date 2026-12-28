#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
-include("calendar_cases.hrl").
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
    Calendar = calendar_cases() ++ calendar_local_cases() ++
               [{calendar,F,[]} || F <- [iso_week_number,local_time,universal_time]],
    All = Calendar ++ invalid_target_cases() ++ service_cases() ++ boundary_cases() ++ table_cases() ++ scalar_cases() ++ text_cases() ++ internal_cases() ++ annotation_cases() ++ posix_cases() ++ Cases ++ base64_cases() ++ dictionary_matrix() ++ list_cases() ++ collection_cases() ++ binary_math_cases() ++ [{ordsets,F,A} || {F,A} <- Sets] ++ [{orddict,F,A} || {F,A} <- DictCases],
    Rows = [[M,F,A,try {ok,observe(M,F,A)} catch Class:Reason -> {Class,Reason} end]
            || {M,F,A} <- All ++ heap_cases()],
    Modules = lists:usort([M || {M,_,_} <- All]),
    [] = [{M,F,length(A)} || [M,F,A,_] <- Rows, not lists:member({F,length(A)},M:module_info(exports))],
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
    [{erlang,hibernate,[]},{erlang,self,[]},{erlang,is_alive,[]},{erlang,node,[]},
     {erlang,node,[audit_self]},{erlang,node,[bad]},{erlang,is_process_alive,[audit_self]},
     {erlang,is_process_alive,[bad]},{erlang,is_record,[{a,1}]},{erlang,is_record,[bad]},
     {erlang,process_info,[bad]},{erlang,statistics,[otp_contract_invalid]},
     {erlang,system_flag,[fullsweep_after,-1]},{erlang,system_flag,[fullsweep_after,65536]},
     {erlang,system_flag,[fullsweep_after,65535]},{erlang,system_flag,[min_heap_size,233]},
     {erlang,system_flag,[min_bin_vheap_size,46422]}] ++ Query ++ Children ++ spawn_forms() ++ Changes ++ Flags ++ Query ++ Children ++ Extra ++ spawn_forms() ++
        [{erlang,system_flag,[Max,#{size=>0,kill=>true,error_logger=>true}]}] ++
        [{erlang,process_info,[audit_self,[Min,Bin,max_heap_size]]},
         {erlang,system_flag,[Min,233]},{erlang,system_flag,[Bin,46422]}].

spawn_forms() ->
    Wait = fun erlang:hibernate/0,
    Max = max_heap_size,
    Policies = [[],[{min_heap_size,4096},{min_bin_vheap_size,50000},{fullsweep_after,7}],
        [{Max,#{size=>100000,include_shared_binaries=>true,kill=>false}}],
        [{Max,0},{Max,#{size=>200000,error_logger=>false}}],
        [{Max,1}],[{Max,#{size=>0,kill=>invalid}}],[{min_heap_size,-1}],
        [{min_bin_vheap_size,bad}],[{fullsweep_after,65536}]],
    [{erlang,F,A} || F <- [spawn_opt,spawn_request], Opts <- Policies,
        A <- [[Wait,Opts],[node(),Wait,Opts],[node(),timer,sleep,[10000],Opts]]].

calendar_clock(local_time) -> erlang:localtime();
calendar_clock(universal_time) -> erlang:universaltime();
calendar_clock(iso_week_number) -> calendar:iso_week_number(element(1, erlang:localtime())).

observe(calendar,F,[]) ->
    Before = calendar_clock(F),
    Actual = apply(calendar,F,[]),
    After = calendar_clock(F),
    {Before =< Actual, Actual =< After};
observe(erlang,self,[]) -> erlang:self() =:= self();
observe(erlang,F,[audit_self]) when F == node; F == is_process_alive -> apply(erlang,F,[self()]);
observe(erlang,hibernate,[]) ->
    self() ! audit_wake,
    Value = apply(erlang,hibernate,[]),
    receive audit_wake -> {Value,audit_wake} after 1000 -> error(consumed_message) end;
observe(erlang,process_info,[audit_self,Keys]) -> process_info(self(),Keys);
observe(erlang,F,A) when F == spawn_opt; F == spawn_request ->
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

text_cases() ->
    Legacy = [{centre,["ab",5]},{centre,["ab",5,$.]},{chars,[$x,3]},{chars,[$x,2,"ab"]},
        {chr,["abc",$b]},{concat,["ab","cd"]},{copies,["abc",2]},{cspan,["aab","b"]},
        {join,[["ab","cd"],":"]},{left,["abc",2]},{left,["abc",5,$.]},{len,["abc"]},
        {list_to_float,["-1.25tail"]},{list_to_integer,["+42!"]},{rchr,["abb",$b]},
        {right,["abc",2]},{right,["abc",5,$.]},{rstr,["abab","ab"]},{span,["aba","ab"]},
        {str,["abc","bc"]},{strip,["  a "]},{strip,["  a ",left]},{strip,["xaa",left,$x]},
        {sub_string,["abcd",2]},{sub_string,["abcd",2,3]},{sub_word,["a b",2]},
        {sub_word,["a,b",2,$,]},{substr,["abcd",2]},{substr,["abcd",2,2]},
        {tokens,["a,,b",","]},{words,[" a b "]},{words,["a,b",$,]},
        {to_lower,["ABC"]},{to_upper,["abc"]}],
    Modern = [{F,[S]} || F <- [casefold,chomp,is_empty,length,lowercase,next_codepoint,
                 next_grapheme,reverse,titlecase,trim,uppercase], S <- [[],<<"Abc">>,[101,769,223]]]
        ++ [{F,[S,Arg]} || S <- ["ab ab",<<"ab ab">>],
                {F,Arg} <- [{equal,"ab ab"},{find,"ab"},{lexemes," "},{pad,7},{prefix,"ab"},
                            {slice,2},{split," "},{take,"ab"},{trim,both}]]
        ++ [{equal,["a","A",true]},{equal,[[101,769],[233],false,nfc]},
            {find,["abab","ab",trailing]},{jaro_similarity,["abcd","abdc"]},
            {nth_lexeme,["ab cd",2," "]},{pad,["ab",4,both]},{pad,["ab",4,both,$.]},
            {replace,["abc","ab","x"]},{replace,["abab","ab","x",all]},
            {slice,["abcd",1,2]},{split,["a:b:c",":",all]},{take,["abc","a",true]},
            {take,["abc","c",false,trailing]},{trim,["abc",leading,"a"]}],
    Unicode = [{F,[S]} || F <- [characters_to_nfc_binary,characters_to_nfc_list,
        characters_to_nfd_binary,characters_to_nfd_list,characters_to_nfkc_binary,
        characters_to_nfkc_list,characters_to_nfkd_binary,characters_to_nfkd_list],
        S <- [[],[101,769,16#fb01],<<195,169>>]]
        ++ [{F,[C]} || F <- [category,is_id_continue,is_id_start,is_whitespace], C <- [32,65,769,128578]]
        ++ [{F,[S,E]} || F <- [characters_to_binary,characters_to_binary_int,
             characters_to_list,characters_to_list_int], {S,E} <- [{<<255>>,latin1},{<<195,169>>,utf8},{<<255>>,utf8}]]
        ++ [{characters_to_binary,[[233],unicode,{utf16,little}]},
            {bin_is_7bit,[<<"abc">>]},{bin_is_7bit,[<<255>>]},
            {bom_to_encoding,[<<239,187,191,65>>]},{encoding_to_bom,[utf8]}],
    [{string,F,A} || {F,A} <- Legacy ++ Modern] ++ [{unicode,F,A} || {F,A} <- Unicode]
        ++ [{timer,hms,[1,2,3]},{timer,hours,[2]},{timer,minutes,[9]},
            {timer,now_diff,[{2,0,1},{1,999999,999999}]},{timer,sleep,[0]}].

scalar_cases() ->
    Strings = [{string,to_integer,["-12x"]},{string,to_float,["3.5x"]},
               {string,to_graphemes,[[101,769,97]]}],
    U = [{unicode_util,F,[N]} || F <- [category,get_case,is_letter_not_pattern_syntax,
          is_other_id_continue,is_other_id_start,is_whitespace,is_wide,lookup],
          N <- [32,65,769,128578]]
        ++ [{unicode_util,F,[S]} || F <- [casefold,cp,gc,lowercase,nfc,nfd,nfkc,nfkd,
              titlecase,uppercase], S <- [[],[101,769,97],<<"abc">>]]
        ++ [{unicode_util,pattern_whitespace,[]}],
    P = [{F,[V]} || F <- [is_atom,is_binary,is_bitstring,is_boolean,is_float,is_function,
                 is_integer,is_list,is_map,is_number,is_pid,is_port,is_reference,is_tuple],
                 V <- [true,abc,42,1.0,[],[1|2],#{},<<1>>,{a}]],
    A = [{F,[X,Y]} || F <- ['+','-','*','/','div','rem','band','bor','bxor','bsl','bsr',
            '==','/=','=:=','=/=','<','>','=<','>='], {X,Y} <- [{17,3},{-17,0},{1.0,1},{bad,2}]]
        ++ [{F,[X]} || F <- ['+','-','bnot',ceil,floor,round,trunc,float], X <- [-2.5,5,bad]]
        ++ [{F,[X,Y]} || F <- ['and','or','xor'], {X,Y} <- [{true,false},{bad,true}]]
        ++ [{'not',[true]},{'not',[bad]}],
    T = [{F,[V]} || F <- [length,hd,tl,list_to_tuple,tuple_to_list,tuple_size,map_size,
           byte_size,bit_size,size,iolist_size,iolist_to_binary,list_to_binary,list_to_bitstring],
           V <- [[],[1,2],{x,y},#{x=>1},<<1,2>>,bad]]
        ++ [{F,[[1,2],[2,3]]} || F <- ['++','--',append,subtract]]
        ++ [{make_tuple,[3,x]},{make_tuple,[3,x,[{2,y}]]},{setelement,[1,{x,y},z]},
            {append_element,[{x},y]},{insert_element,[1,{x},y]},{delete_element,[2,{x,y}]},
            {is_map_key,[a,#{a=>1}]},{map_get,[a,#{a=>1}]},{is_record,[{a,1},a]},
            {is_record,[{a,1},a,2]},{is_function,[bad,2]},{is_integer,[1,0,2]},
            {binary_part,[<<1,2,3>>,{1,2}]},{binary_part,[<<1,2,3>>,2,-2]},
            {split_binary,[<<1,2,3>>,1]},{bitstring_to_list,[<<1,2>>]},
            {binary_to_list,[<<1,2>>]},{binary_to_list,[<<1,2,3>>,2,3]}],
    C = [{F,[N,Base]} || F <- [integer_to_binary,integer_to_list], N <- [-100,0,1 bsl 80], Base <- [2,16,36,37]]
        ++ [{F,[N]} || F <- [integer_to_binary,integer_to_list], N <- [42,-1,bad]]
        ++ [{list_to_integer,["-42"]},{list_to_integer,["2a",16]},
            {binary_to_integer,[<<"-42">>]},{binary_to_integer,[<<"2a">>,16]},
            {binary_to_float,[<<"-1.25">>]},{list_to_float,["1.25"]},
            {atom_to_binary,[ok]},{atom_to_binary,[ok,utf8]},{atom_to_list,[ok]},
            {binary_to_atom,[<<"ok">>]},{binary_to_atom,[<<"ok">>,latin1]},
            {binary_to_existing_atom,[<<"ok">>]},{binary_to_existing_atom,[<<"ok">>,utf8]},
            {list_to_atom,["ok"]},{list_to_existing_atom,["ok"]},
            {float_to_binary,[1.25]},{float_to_list,[1.25]},
            {float_to_binary,[1.25,[{decimals,2}]]},{float_to_list,[1.25,[{decimals,2}]]},
            {convert_time_unit,[-1,millisecond,second]},
            {universaltime_to_posixtime,[{{1970,1,1},{0,0,0}}]},{posixtime_to_universaltime,[0]},
            {term_to_binary,[{1,2}]},{term_to_binary,[[1,2],[deterministic]]},
            {binary_to_term,[term_to_binary({1,2})]},{binary_to_term,[term_to_binary({1,2}),[safe]]},
            {external_size,[{1,2}]},{external_size,[[1,2],[]]}],
    Strings ++ U ++ [{erlang,F,Args} || {F,Args} <- P ++ A ++ T ++ C].

table_cases() ->
    T = otp_contract_ordered, R = otp_contract_renamed,
    Objects = [{3,30},{1,10},{2,20}],
    All = [{'_',[],['$_']}], Match = {'$1','$2'}, Yes = [{{'$1','$2'},[],[true]}],
    Ops = [{whereis,[T]},{new,[T,[named_table,ordered_set,private]]},{insert,[T,Objects]},
        {insert_new,[T,{2,200}]},{info,[T,size]},{info,[T,type]},{info,[T,keypos]},
        {member,[T,2]},{lookup,[T,1]},{lookup,[T,5]},{lookup_element,[T,2,2]},
        {lookup_element,[T,4,2,absent]},{first,[T]},{last,[T]},{next,[T,1]},{prev,[T,3]},
        {first_lookup,[T]},{last_lookup,[T]},{next_lookup,[T,1]},{prev_lookup,[T,3]},
        {match,[T,Match]},{match_object,[T,Match]},{select,[T,All]},{select_reverse,[T,All]},
        {select_count,[T,Yes]},{tab2list,[T]},{slot,[T,0]},
        {foldl,[fun erlang:max/2,{},T]},{foldr,[fun erlang:max/2,{},T]},
        {update_counter,[T,1,3]},{update_counter,[T,4,2,{4,0}]},
        {update_element,[T,1,{2,11}]},{update_element,[T,5,{2,55},{5,0}]},
        {safe_fixtable,[T,true]},{safe_fixtable,[T,false]},{setopts,[T,{protection,protected}]},
        {take,[T,5]},{delete_object,[T,{4,2}]},{delete,[T,3]},{match_delete,[T,{1,'_'}]},
        {select_delete,[T,Yes]},{info,[T,size]},{insert,[T,Objects]},{delete_all_objects,[T]},
        {rename,[T,R]},{delete,[R]},{whereis,[R]},{is_compiled_ms,[bad]},
        {select,['$end_of_table']},{select_reverse,['$end_of_table']},
        {match,['$end_of_table']},{match_object,['$end_of_table']}],
    Requests = [{M,F,Args} || M <- [gen_server,gen_statem,erpc,gen_event],
        {F,Args} <- [{reqids_new,[]},{reqids_size,[#{}]},{reqids_to_list,[#{}]},
                      {reqids_size,[bad]},{reqids_to_list,[bad]}], M =/= erpc orelse F =/= reqids_new],
    More = [{erl_comment_scan,scan_lines,["% first\na. % second\n"]},
        {erl_comment_scan,join_lines,[[{2,1,0,"one"},{3,1,0,"two"}]]},
        {sys,behaviour_info,[callbacks]},{sys,get_log,[[]]},{sys,get_debug,[log,[],none]},
        {gen_server,abcast,[[],absent,hello]},{gen_server,multi_call,[[],absent,hello]},
        {gen_server,multi_call,[[],absent,hello,0]},
        {rpc,multicall,[[],erlang,node,[],100]},{rpc,abcast,[[],absent,hello]},
        {erpc,multicall,[[],erlang,node,[]]},{erpc,multicall,[[],erlang,node,[],100]},
        {erpc,multicast,[[],erlang,node,[]]},
        {code,get_mode,[]},{code,which,[otp_contract_absent]},{code,is_loaded,[otp_contract_absent]},
        {code,get_object_code,[otp_contract_absent]},{code,module_status,[otp_contract_absent]},
        {file,format_error,[enoent]},{file,format_error,[eacces]}],
    [{ets,F,A} || {F,A} <- Ops] ++ Requests ++ More.

boundary_cases() ->
    Key = {audit, dictionary, 17},
    [{lists,flatten,[[[a],[],[b,[c]]],[d]]},{lists,zip3,[[a,b],[1,2],[true,false]]},
     {erlang,element,[2,{a,b}]},{erlang,apply,[fun erlang:abs/1,[-13]]},
     {erlang,get,[Key]},{erlang,put,[Key,[a,42]]},{erlang,get,[Key]},
     {erlang,get_keys,[[a,42]]},{erlang,put,[Key,other]},{erlang,erase,[Key]},
     {erlang,erase,[Key]},{erlang,get_keys,[[a,42]]},
     {erlang,whereis,[otp_audit_absent]},{erlang,whereis,[17]},
     {erlang,fun_info_mfa,[fun erlang:abs/1]},{erlang,fun_info,[fun erlang:abs/1,arity]},
     {erlang,fun_info,[fun erlang:abs/1,type]},{erlang,fun_info,[fun erlang:abs/1,module]},
     {erlang,function_exported,[erlang,abs,1]},{erlang,function_exported,[erlang,otp_audit_absent,1]},
     {erlang,garbage_collect,[]},{erlang,garbage_collect,[bad]},
     {erlang,garbage_collect,[bad,[]]},{erlang,iolist_to_iovec,[[1,<<2,3>>,4]]},
     {erlang,iolist_to_iovec,[[256]]},{erlang,term_to_iovec,[{ok,42}]},
     {erlang,term_to_iovec,[{ok,42},[]]},{erlang,term_to_iovec,[ok,[bad]]},
     {erlang,adler32,[<<"123456789">>]},{erlang,adler32,[1,[1,2,3]]},
     {erlang,adler32_combine,[1,1,0]},{erlang,crc32,[<<"123456789">>]},
     {erlang,crc32,[0,[1,2,3]]},{erlang,crc32_combine,[0,0,0]},
     {erlang,phash2,[{ok,42}]},{erlang,phash2,[[1,2],256]},
     {erlang,phash2,[a,0]},{erlang,phash,[ok,256]},
     {erlang,decode_packet,[1,<<2,1,2,3>>,[]]},{erlang,decode_packet,[2,<<0,3,1>>,[]]},
     {erlang,decode_packet,[4,<<0,0,0,8>>,[{packet_size,4}]]},
     {binary,at,[<<0,255>>,1]},{binary,at,[<<0>>,-1]},
     {binary,bin_to_list,[bad]},{binary,bin_to_list,[<<1>>,{1,1}]},
     {binary,bin_to_list,[<<1>>,0,-1]},{binary,copy,[bad]},{binary,copy,[<<1>>,-1]},
     {binary,decode_unsigned,[bad]},{binary,decode_unsigned,[<<1>>,bad]},
     {binary,encode_unsigned,[-1]},{binary,encode_unsigned,[17,bad]},
     {binary,encode_hex,[bad]},{binary,encode_hex,[<<255>>,bad]},
     {binary,first,[<<>>]},{binary,last,[<<>>]},{binary,join,[[<<>>,bad],<<>>]},
     {binary,list_to_bin,[[256]]},{binary,longest_common_prefix,[[]]},
     {binary,longest_common_suffix,[[]]},{binary,part,[<<1>>,{0,2}]},
     {binary,part,[<<1>>,1,1]},{binary,referenced_byte_size,[bad]}]
    ++ [{binary,F,A} || F <- [match,matches,split],
          A <- [[<<1>>,<<>>],[<<1>>,<<1>>,[{scope,{0,2}}]]]]
    ++ [{binary,replace,[<<1>>,<<>>,<<2>>]},{binary,replace,[<<1>>,<<1>>,<<2>>,[bad]]}].

service_cases() ->
    Absent = otp_audit_absent,
    [{ets,F,[Absent,'_',1]} || F <- [match,match_object,select,select_reverse]]
    ++ [{ets,select_replace,[Absent,[]]},{ets,match_spec_compile,[bad]},
        {ets,match_spec_run,[[a,b],bad]},{ets,give_away,[Absent,invalid,none]},
        {ets,init_table,[Absent,bad]},{ets,fun2ms,[bad]}]
    ++ [{dets,F,[Absent]} || F <- [first,sync,delete_all_objects]]
    ++ [{dets,F,[Absent,42]} || F <- [delete,delete_object,lookup,member,next,slot,insert,insert_new,
                                      info,match,match_object,match_delete,select,select_delete]]
    ++ [{dets,F,[Absent,'_',2]} || F <- [match,match_object,select]]
    ++ [{dets,lookup_keys,[Absent,[a,b]]},{dets,update_counter,[Absent,key,1]},
        {dets,safe_fixtable,[Absent,true]}]
    ++ [{timer,F,Args} || F <- [apply_after,apply_interval,apply_repeatedly],
                          Args <- [[-1,fun erlang:node/0],[-1,fun erlang:abs/1,[-1]],[-1,erlang,abs,[-1]]]]
    ++ [{timer,F,Args} || F <- [send_after,send_interval,exit_after],
                          Args <- [[-1,hello],[-1,Absent,hello]]]
    ++ [{timer,kill_after,[-1]},{timer,kill_after,[-1,Absent]},{timer,cancel,[bad]}]
    ++ [{M,F,A} || M <- [gen_server,gen_statem,gen_event,erpc],
                   {F,A} <- [{reqids_add,[bad,label,#{}]},{check_response,[message,bad]},
                             {check_response,[message,#{},true]},{wait_response,[#{},0,true]},
                             {receive_response,[#{},0,true]}]]
    ++ [{erlang,F,[bad]} || F <- [cancel_timer,read_timer,unalias,demonitor,link,unlink,
         spawn_request_abandon,ref_to_list,pid_to_list,port_to_list,unregister,resume_process,suspend_process]]
    ++ [{erlang,F,[bad,[]]} || F <- [cancel_timer,read_timer,demonitor,link,suspend_process]]
    ++ [{erlang,F,[-1,Absent,hello]} || F <- [send_after,start_timer]]
    ++ [{erlang,F,[-1,Absent,hello,[]]} || F <- [send_after,start_timer]]
    ++ [{erlang,send,[42,msg]},{erlang,send,[42,msg,[]]},{erlang,send_nosuspend,[42,msg]},
        {erlang,send_nosuspend,[42,msg,[]]},{erlang,'!',[42,msg]},{erlang,register,[Absent,42]},
        {erlang,monitor,[bad,42]},{erlang,monitor,[bad,42,[]]},{erlang,alias,[[bad]]},
        {erlang,load_nif,[42,[]]},{erlang,make_fun,[bad,bad,-1]}].

invalid_target_cases() ->
    Missing = otp_audit_absent,
    [{erlang,F,Args} || F <- [spawn,spawn_link,spawn_monitor],
                        Args <- [[42],[42,42],[42,42,42],[42,42,42,42]]]
    ++ [{erlang,F,[42]} || F <- [spawn_request,port_close,port_info,check_old_code,
          module_loaded,get_module_info,processes_next,has_prepared_code_on_load]]
    ++ [{erlang,F,["bad"]} || F <- [list_to_pid,list_to_port,list_to_ref]]
    ++ [{erlang,F,[bad]} || F <- [monotonic_time,system_time,time_offset,unique_integer,
          memory,system_monitor]]
    ++ [{erlang,F,[42,42]} || F <- [port_call,port_command,port_connect,port_info,open_port,
          check_process_code,get_module_info,group_leader,monitor_node,process_display,
          system_monitor,system_profile]]
    ++ [{erlang,F,[42,42,[]]} || F <- [port_call,port_command,port_control,check_process_code,monitor_node]]
    ++ [{erlang,process_flag,[42,trap_exit,true]},{erlang,fun_info,[42]},
        {erlang,fun_to_list,[42]},{erlang,fun_info_mfa,[42]},
        {erlang,fun_info,[42,arity]},{erlang,apply,[42,[]]},{erlang,apply,[42,42,[]]},
        {erlang,raise,[invalid,bad,[]]},{erlang,raise,[error,bad,invalid]},
        {erlang,nif_error,[missing]},{erlang,nif_error,[missing,[]]},
        {erlang,error,[example]},{erlang,error,[example,[]]},{erlang,error,[example,[],[]]},
        {erlang,nodes,[]},{erlang,nodes,[connected]},{erlang,nodes,[connected,#{}]},
        {erlang,module_loaded,[Missing]},{erlang,check_old_code,[Missing]},
        {erlang,md5,[<<"abc">>]},{erlang,md5_update,[bad,<<>>]},{erlang,md5_final,[bad]}]
    ++ [{file,F,[42]} || F <- [close,datasync,read_line,sync,truncate]]
    ++ [{file,F,[42,A]} || {F,A} <- [{position,bof},{pread,[]},{pwrite,[]},{read,1},{write,<<>>}]]
    ++ [{file,F,[42,0,A]} || {F,A} <- [{allocate,1},{pread,1},{pwrite,<<>>}]]
    ++ [{file,advise,[42,0,1,normal]}]
    ++ [{logger,get_process_metadata,[]},{logger,set_process_metadata,[#{audit=>1}]},
        {logger,get_process_metadata,[]},{logger,update_process_metadata,[#{other=>2}]},
        {logger,get_process_metadata,[]},{logger,unset_process_metadata,[]},
        {logger,get_process_metadata,[]}].
