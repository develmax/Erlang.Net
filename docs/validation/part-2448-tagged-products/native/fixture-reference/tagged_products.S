{module, tagged_products}.  %% version = 0

{exports, [{check,2},{module_info,0},{module_info,1},{run,3}]}.

{attributes, []}.

{labels, 17}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2448/next-probe/tagged_products.erl",
                     4}]}.
    {func_info,{atom,tagged_products},{atom,run},3}.
  {label,2}.
    {test,is_tuple,{f,6},[{x,2}]}.
    {test,test_arity,{f,6},[{x,2},4]}.
    {get_tuple_element,{x,2},0,{x,3}}.
    {get_tuple_element,{x,2},1,{x,4}}.
    {get_tuple_element,{x,2},2,{x,5}}.
    {get_tuple_element,{x,2},3,{x,2}}.
    {select_val,{x,3},
                {f,6},
                {list,[{atom,a},{f,5},{atom,b},{f,4},{atom,c},{f,3}]}}.
  {label,3}.
    {test_heap,28,6}.
    {put_tuple2,{x,0},{list,[{atom,gamma},{x,1}]}}.
    {put_tuple2,{x,1},{list,[{atom,value},{x,2}]}}.
    {put_list,{x,1},nil,{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,other},{x,4}]}}.
    {put_list,{x,2},{x,1},{x,1}}.
    {put_list,{literal,{k,3}},{x,1},{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,key},{x,0}]}}.
    {put_list,{x,2},{x,1},{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0},{x,5},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,4}.
    {test_heap,28,5}.
    {put_tuple2,{x,0},{list,[{atom,beta},{x,1}]}}.
    {put_tuple2,{x,1},{list,[{atom,value},{x,2}]}}.
    {put_list,{x,1},nil,{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,other},{x,4}]}}.
    {put_list,{x,2},{x,1},{x,1}}.
    {put_list,{literal,{k,2}},{x,1},{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,key},{x,0}]}}.
    {put_list,{x,2},{x,1},{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0},{x,4},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,5}.
    {test_heap,28,6}.
    {put_tuple2,{x,0},{list,[{atom,alpha},{x,1}]}}.
    {put_tuple2,{x,1},{list,[{atom,value},{x,2}]}}.
    {put_list,{x,1},nil,{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,other},{x,5}]}}.
    {put_list,{x,2},{x,1},{x,1}}.
    {put_list,{literal,{k,1}},{x,1},{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,key},{x,0}]}}.
    {put_list,{x,2},{x,1},{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0},{x,4},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,6}.
    {allocate_heap,0,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{atom,bad},{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2448/next-probe/tagged_products.erl",
                     12}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,false},{x,0}}.
    {deallocate,0}.
    return.


{function, check, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2448/next-probe/tagged_products.erl",
                     14}]}.
    {func_info,{atom,tagged_products},{atom,check},2}.
  {label,8}.
    {test,is_tuple,{f,12},[{x,1}]}.
    {test,test_arity,{f,12},[{x,1},3]}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {get_tuple_element,{x,1},1,{x,3}}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {select_val,{x,2},
                {f,12},
                {list,[{atom,a},{f,11},{atom,b},{f,10},{atom,c},{f,9}]}}.
  {label,9}.
    {test,is_list,{f,12},[{x,3}]}.
    {test_heap,3,4}.
    {put_tuple2,{x,0},{list,[{x,3},{x,1}]}}.
    return.
  {label,10}.
    {test,is_eq_exact,{f,12},[{x,1},{x,3}]}.
    {test_heap,3,4}.
    {put_tuple2,{x,0},{list,[{x,3},{x,3}]}}.
    return.
  {label,11}.
    {test,is_eq_exact,{f,12},[{x,3},{x,0}]}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.
  {label,12}.
    {allocate_heap,0,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{atom,bad},{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2448/next-probe/tagged_products.erl",
                     19}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,false},{x,0}}.
    {deallocate,0}.
    return.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,tagged_products},{atom,module_info},0}.
  {label,14}.
    {move,{atom,tagged_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,tagged_products},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,tagged_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
