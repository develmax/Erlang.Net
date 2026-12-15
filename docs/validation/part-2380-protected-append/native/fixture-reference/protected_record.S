{module, protected_record}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{notice,4},{pairs,1},{rows,1}]}.

{attributes, []}.

{labels, 19}.


{function, pairs, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     4}]}.
    {func_info,{atom,protected_record},{atom,pairs},1}.
  {label,2}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,17},0,0,{x,1},{list,[]}}.
    {move,{x,0},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     5}]}.
    {call_ext_only,3,{extfunc,lists,foldl,3}}.


{function, rows, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     12}]}.
    {func_info,{atom,protected_record},{atom,rows},1}.
  {label,4}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,12},0,0,{x,1},{list,[]}}.
    {move,{x,0},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     13}]}.
    {call_ext_only,3,{extfunc,lists,foldl,3}}.


{function, notice, 4, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     26}]}.
    {func_info,{atom,protected_record},{atom,notice},4}.
  {label,6}.
    {test,is_nonempty_list,{f,5},[{x,3}]}.
    {get_list,{x,3},{x,4},{x,5}}.
    {test,is_nil,{f,5},[{x,5}]}.
    {move,{x,4},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,protected_record},{atom,module_info},0}.
  {label,8}.
    {move,{atom,protected_record},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,protected_record},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,protected_record},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-rows/1-fun-0-', 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     13}]}.
    {func_info,{atom,protected_record},{atom,'-rows/1-fun-0-'},2}.
  {label,12}.
    {test,is_tagged_tuple,{f,14},[{x,0},3,{atom,row}]}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {test,is_eq_exact,{f,14},[{x,2},{atom,ready}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {allocate,3,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {'try',{y,2},{f,13}}.
    {move,{atom,item},{x,1}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     15}]}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {try_end,{y,2}}.
    {test_heap,6,1}.
    {put_tuple2,{x,0},{list,[{atom,output},{y,0},{x,0}]}}.
    {put_list,{x,0},{y,1},{x,0}}.
    {deallocate,3}.
    return.
  {label,13}.
    {try_case,{y,2}}.
    {move,{y,1},{x,0}}.
    {deallocate,3}.
    return.
  {label,14}.
    {allocate,2,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{literal,[enabled]},{x,1}}.
    {move,{atom,enabled},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     20}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,15},[{x,0},{atom,true}]}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     21}]}.
    {bif,element,{f,0},[{integer,1},{y,0}],{x,0}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,3}}.
    {move,{atom,level},{x,1}}.
    {move,{literal,"test"},{x,2}}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{atom,location},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     21}]}.
    {call_ext,4,{extfunc,protected_record,notice,4}}.
  {label,15}.
    {move,{y,1},{x,0}}.
    {deallocate,2}.
    return.


{function, '-pairs/1-fun-0-', 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     5}]}.
    {func_info,{atom,protected_record},{atom,'-pairs/1-fun-0-'},2}.
  {label,17}.
    {test,is_tuple,{f,16},[{x,0}]}.
    {test,test_arity,{f,16},[{x,0},2]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {allocate,3,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {'try',{y,2},{f,18}}.
    {move,{atom,item},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2380/next-probe/protected_record.erl",
                     7}]}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {try_end,{y,2}}.
    {test_heap,6,1}.
    {put_tuple2,{x,0},{list,[{atom,output},{y,0},{x,0}]}}.
    {put_list,{x,0},{y,1},{x,0}}.
    {deallocate,3}.
    return.
  {label,18}.
    {try_case,{y,2}}.
    {move,{y,1},{x,0}}.
    {deallocate,3}.
    return.
