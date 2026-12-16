{module, finite_projection}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,3},{run,3}]}.

{attributes, []}.

{labels, 25}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     4}]}.
    {func_info,{atom,finite_projection},{atom,run},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,2},3,{atom,row}]}.
    {select_val,{x,1},{f,1},{list,[{atom,brief},{f,3},{atom,long},{f,3}]}}.
  {label,3}.
    {call_only,3,{f,5}}. % choose/3


{function, choose, 3, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     5}]}.
    {func_info,{atom,finite_projection},{atom,choose},3}.
  {label,5}.
    {'%',{var_info,{x,1},[{type,{t_atom,[brief,long]}}]}}.
    {'%',{var_info,{x,2},[{type,{t_tuple,3,true,#{1 => {t_atom,[row]}}}}]}}.
    {test,is_eq_exact,{f,7},[{x,0},{atom,target}]}.
    {test,is_eq_exact,{f,6},[{x,1},{atom,long}]}.
    {allocate,2,3}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,2},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     7}]}.
    {call,1,{f,14}}. % first/1
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {call,1,{f,16}}. % last/1
    {test_heap,6,1}.
    {get_tuple_element,{y,1},2,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,1}}.
    {move,{literal,"~p ~p ~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},2}.
  {label,6}.
    {move,nil,{x,0}}.
    return.
  {label,7}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     9}]}.
    {call,1,{f,18}}. % show/1
    {move,{x,0},{x,1}}.
    {move,{integer,63},{x,2}}.
    {move,{integer,6},{x,0}}.
    {call,3,{f,20}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_integer,{6,6}},
                                     3 => {t_integer,{63,63}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     10}]}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.


{function, open, 3, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     11}]}.
    {func_info,{atom,finite_projection},{atom,open},3}.
  {label,9}.
    {test,is_eq_exact,{f,12},[{x,0},{atom,target}]}.
    {select_val,{x,1},{f,12},{list,[{atom,brief},{f,11},{atom,long},{f,10}]}}.
  {label,10}.
    {test,is_tagged_tuple,{f,12},[{x,2},3,{atom,row}]}.
    {allocate,2,3}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,2},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     13}]}.
    {call,1,{f,14}}. % first/1
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {call,1,{f,16}}. % last/1
    {test_heap,6,1}.
    {get_tuple_element,{y,1},2,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,1}}.
    {move,{literal,"~p ~p ~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},2}.
  {label,11}.
    {move,nil,{x,0}}.
    return.
  {label,12}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     15}]}.
    {call,1,{f,18}}. % show/1
    {move,{x,0},{x,1}}.
    {move,{integer,63},{x,2}}.
    {move,{integer,6},{x,0}}.
    {call,3,{f,20}}. % wrap/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_integer,{6,6}},
                                     3 => {t_integer,{63,63}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     16}]}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.


{function, first, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     17}]}.
    {func_info,{atom,finite_projection},{atom,first},1}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[row]}}}}]}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.


{function, last, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     18}]}.
    {func_info,{atom,finite_projection},{atom,last},1}.
  {label,16}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[row]}}}}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    return.


{function, show, 1, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     19}]}.
    {func_info,{atom,finite_projection},{atom,show},1}.
  {label,18}.
    return.


{function, wrap, 3, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2417/next-probe/finite_projection.erl",
                     20}]}.
    {func_info,{atom,finite_projection},{atom,wrap},3}.
  {label,20}.
    {'%',{var_info,{x,0},[{type,{t_integer,{6,6}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{63,63}}}]}}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{integer,6},{x,1},{integer,63}]}}.
    return.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,finite_projection},{atom,module_info},0}.
  {label,22}.
    {move,{atom,finite_projection},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,finite_projection},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,finite_projection},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
