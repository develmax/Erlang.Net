{module, list_products}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,5},{run,4},{run,5}]}.

{attributes, []}.

{labels, 32}.


{function, run, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     4}]}.
    {func_info,{atom,list_products},{atom,run},4}.
  {label,2}.
    {test_heap,2,4}.
    {put_list,{x,2},nil,{x,4}}.
    {call_only,5,{f,6}}. % build/5


{function, run, 5, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     5}]}.
    {func_info,{atom,list_products},{atom,run},5}.
  {label,4}.
    {test_heap,4,5}.
    {put_list,{x,4},nil,{x,4}}.
    {put_list,{x,2},{x,4},{x,4}}.
    {call_only,5,{f,6}}. % build/5


{function, build, 5, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     6}]}.
    {func_info,{atom,list_products},{atom,build},5}.
  {label,6}.
    {'%',{var_info,{x,4},[{type,{t_cons,any,nil}}]}}.
    {select_val,{x,3},
                {f,13},
                {list,[{atom,nested},
                       {f,9},
                       {atom,one},
                       {f,8},
                       {atom,two},
                       {f,7}]}}.
  {label,7}.
    {get_list,{x,4},{x,0},{x,3}}.
    {test,is_nonempty_list,{f,14},[{x,3}]}.
    {get_list,{x,3},{x,5},{x,3}}.
    {test,is_nil,{f,14},[{tr,{x,3},{t_list,any,nil}}]}.
    {test_heap,22,6}.
    {put_tuple2,{x,0},{list,[{atom,x},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,2},{list,[{atom,a},{x,2}]}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_list,{literal,{d,2}},{x,0},{x,0}}.
    {put_list,{literal,{kind,two}},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,5},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,8}.
    {get_list,{x,4},{x,0},{x,3}}.
    {test,is_nil,{f,15},[{tr,{x,3},{t_list,any,nil}}]}.
    {test_heap,17,3}.
    {put_tuple2,{x,0},{list,[{atom,x},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{literal,{d,1}},{x,0},{x,0}}.
    {put_list,{literal,{kind,one}},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,2},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,9}.
    {get_list,{x,4},{x,3},{x,5}}.
    {test,is_tuple,{f,11},[{x,3}]}.
    {test,test_arity,{f,11},[{x,3},3]}.
    {get_tuple_element,{x,3},1,{x,6}}.
    {select_val,{x,6},{f,11},{list,[{atom,alpha},{f,10},{atom,beta},{f,10}]}}.
  {label,10}.
    {get_tuple_element,{x,3},2,{x,6}}.
    {test,is_nonempty_list,{f,11},[{x,6}]}.
    {get_list,{x,6},{x,7},{x,6}}.
    {test,is_nonempty_list,{f,11},[{x,6}]}.
    {get_list,{x,6},{x,8},{x,6}}.
    {test,is_nil,{f,11},[{x,6}]}.
    {test,is_nil,{f,11},[{tr,{x,5},{t_list,any,nil}}]}.
    {get_tuple_element,{x,3},0,{x,6}}.
    {test,is_eq,{f,11},[{x,6},{x,0}]}.
    {test,is_ne_exact,{f,11},[{x,0},{atom,none}]}.
    {test_heap,8,9}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,7},{x,8}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,11}.
    {test,is_nonempty_list,{f,12},[{x,5}]}.
    {get_list,{x,5},{x,0},{x,5}}.
    {test,is_nil,{f,16},[{tr,{x,5},{t_list,any,nil}}]}.
    {test_heap,22,4}.
    {put_tuple2,{x,0},{list,[{atom,t},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,3},{list,[{atom,h},{x,3}]}}.
    {put_list,{x,3},{x,0},{x,0}}.
    {put_list,{literal,{d,4}},{x,0},{x,0}}.
    {put_list,{literal,{kind,nested}},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,2},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,12}.
    {test_heap,17,4}.
    {put_tuple2,{x,0},{list,[{atom,h},{x,3}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{literal,{d,3}},{x,0},{x,0}}.
    {put_list,{literal,{kind,nested}},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,2},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,13}.
    {allocate_heap,0,4,2}.
    {put_list,{x,1},nil,{x,0}}.
    {put_list,{atom,bad},{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     23}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,false},{x,0}}.
    {deallocate,0}.
    return.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     14}]}.
    {badmatch,{x,4}}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     10}]}.
    {badmatch,{x,4}}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     17}]}.
    {case_end,{x,4}}.


{function, open, 5, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     25}]}.
    {func_info,{atom,list_products},{atom,open},5}.
  {label,18}.
    {call_only,5,{f,20}}. % build_open/5


{function, build_open, 5, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     26}]}.
    {func_info,{atom,list_products},{atom,build_open},5}.
  {label,20}.
    {select_val,{x,3},
                {f,24},
                {list,[{atom,nested},
                       {f,23},
                       {atom,one},
                       {f,22},
                       {atom,two},
                       {f,21}]}}.
  {label,21}.
    {test,is_nonempty_list,{f,25},[{x,4}]}.
    {get_list,{x,4},{x,0},{x,3}}.
    {test,is_nonempty_list,{f,25},[{x,3}]}.
    {get_list,{x,3},{x,5},{x,3}}.
    {test,is_nil,{f,25},[{x,3}]}.
    {test_heap,22,6}.
    {put_tuple2,{x,0},{list,[{atom,x},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,2},{list,[{atom,a},{x,2}]}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_list,{literal,{d,2}},{x,0},{x,0}}.
    {put_list,{literal,{kind,two}},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,5},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,22}.
    {test,is_nonempty_list,{f,26},[{x,4}]}.
    {get_list,{x,4},{x,0},{x,3}}.
    {test,is_nil,{f,26},[{x,3}]}.
    {test_heap,17,3}.
    {put_tuple2,{x,0},{list,[{atom,x},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{literal,{d,1}},{x,0},{x,0}}.
    {put_list,{literal,{kind,one}},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,2},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,23}.
    {test,is_nonempty_list,{f,27},[{x,4}]}.
    {get_list,{x,4},{x,2},{x,3}}.
    {test,is_nil,{f,27},[{x,3}]}.
    {test_heap,17,3}.
    {put_tuple2,{x,2},{list,[{atom,z},{x,2}]}}.
    {put_list,{x,2},nil,{x,2}}.
    {put_list,{literal,{d,3}},{x,2},{x,2}}.
    {put_list,{literal,{kind,nested}},{x,2},{x,2}}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1},{x,0},{x,2}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,24}.
    {allocate_heap,0,4,2}.
    {put_list,{x,1},nil,{x,0}}.
    {put_list,{atom,bad},{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     31}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,false},{x,0}}.
    {deallocate,0}.
    return.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     29}]}.
    {badmatch,{x,4}}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     28}]}.
    {badmatch,{x,4}}.
  {label,27}.
    {line,[{location,"artifacts/beam-local/part-2451/next-probe/list_products.erl",
                     30}]}.
    {badmatch,{x,4}}.


{function, module_info, 0, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,list_products},{atom,module_info},0}.
  {label,29}.
    {move,{atom,list_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 31}.
  {label,30}.
    {line,[]}.
    {func_info,{atom,list_products},{atom,module_info},1}.
  {label,31}.
    {move,{x,0},{x,1}}.
    {move,{atom,list_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
