{module, prefix_columns}.  %% version = 0

{exports, [{decode,2},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 15}.


{function, decode, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2365/prefix_columns.erl",3}]}.
    {func_info,{atom,prefix_columns},{atom,decode},2}.
  {label,2}.
    {select_val,{x,0},
                {f,8},
                {list,[{integer,3},
                       {f,6},
                       {integer,5},
                       {f,5},
                       {integer,7},
                       {f,4},
                       {integer,9},
                       {f,3}]}}.
  {label,3}.
    {test,is_nonempty_list,{f,8},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,3}}.
    {test,is_nonempty_list,{f,8},[{x,3}]}.
    {get_list,{x,3},{x,4},{x,3}}.
    {test,is_nonempty_list,{f,8},[{x,3}]}.
    {get_list,{x,3},{x,5},{x,3}}.
    {test,is_nil,{f,8},[{x,3}]}.
    {allocate,0,6}.
    {move,{x,4},{x,1}}.
    {move,{x,2},{x,0}}.
    {move,{x,5},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2365/prefix_columns.erl",6}]}.
    {call,3,{f,10}}. % pack/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,number},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,4}.
    {test,is_nonempty_list,{f,8},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,3}}.
    {test,is_nonempty_list,{f,8},[{x,3}]}.
    {get_list,{x,3},{x,4},{x,3}}.
    {test,is_nonempty_list,{f,8},[{x,3}]}.
    {allocate,1,5}.
    {get_list,{x,3},{x,0},{y,0}}.
    {move,{x,4},{x,1}}.
    {swap,{x,0},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2365/prefix_columns.erl",7}]}.
    {call,3,{f,10}}. % pack/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,6,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,pair},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,5}.
    {test,is_list,{f,8},[{x,1}]}.
    {allocate,0,2}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2365/prefix_columns.erl",5}]}.
    {call_ext,1,{extfunc,erlang,list_to_atom,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,name},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,6}.
    {test,is_nil,{f,7},[{x,1}]}.
    {move,{atom,done},{x,0}}.
    return.
  {label,7}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,raw},{x,1}]}}.
    return.
  {label,8}.
    {test_heap,7,2}.
    {put_tuple2,{x,0},{list,[{atom,unknown},{x,0},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,miss},{x,0}]}}.
    return.


{function, pack, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2365/prefix_columns.erl",9}]}.
    {func_info,{atom,prefix_columns},{atom,pack},3}.
  {label,10}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,prefix_columns},{atom,module_info},0}.
  {label,12}.
    {move,{atom,prefix_columns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,prefix_columns},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,prefix_columns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
