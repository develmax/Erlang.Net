{module, length_copies}.  %% version = 0

{exports, [{misread,2},{module_info,0},{module_info,1},{pad,2}]}.

{attributes, []}.

{labels, 13}.


{function, pad, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",3}]}.
    {func_info,{atom,length_copies},{atom,pad},2}.
  {label,2}.
    {test,is_atom,{f,3},[{x,0}]}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",5}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",6}]}.
    {gc_bif,length,
            {f,0},
            1,
            [{tr,{x,0},{t_list,{t_integer,{0,1114111}},nil}}],
            {x,1}}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",7}]}.
    {gc_bif,'-',
            {f,0},
            2,
            [{integer,9},{tr,{x,1},{t_integer,{0,288230376151711743}}}],
            {x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {move,{integer,46},{x,1}}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",8}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,previous},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,8},1}. % consume/1
  {label,3}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, misread, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",11}]}.
    {func_info,{atom,length_copies},{atom,misread},2}.
  {label,5}.
    {test,is_atom,{f,6},[{x,0}]}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,1},{y,2}}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",13}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",14}]}.
    {gc_bif,length,
            {f,0},
            1,
            [{tr,{x,0},{t_list,{t_integer,{0,1114111}},nil}}],
            {y,1}}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",15}]}.
    {gc_bif,'-',
            {f,0},
            1,
            [{integer,9},{tr,{y,1},{t_integer,{0,288230376151711743}}}],
            {x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {move,{integer,46},{x,1}}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,2}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",16}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,previous},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,0},{y,1}]}}.
    {call_last,1,{f,8},2}. % consume/1
  {label,6}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, consume, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2370/length_copies.erl",19}]}.
    {func_info,{atom,length_copies},{atom,consume},1}.
  {label,8}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,got},{x,0}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,length_copies},{atom,module_info},0}.
  {label,10}.
    {move,{atom,length_copies},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,length_copies},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,length_copies},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
