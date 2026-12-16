{module, mapped_suffix}.  %% version = 0

{exports, [{live,3},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 19}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2495/next-probe/mapped_suffix.erl",
                     3}]}.
    {func_info,{atom,mapped_suffix},{atom,run},2}.
  {label,2}.
    {swap,{x,0},{x,1}}.
    {call_only,2,{f,16}}. % '-run/2-lc$^0/1-0-'/2


{function, live, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2495/next-probe/mapped_suffix.erl",
                     4}]}.
    {func_info,{atom,mapped_suffix},{atom,live},3}.
  {label,4}.
    {swap,{x,0},{x,1}}.
    {call_only,3,{f,12}}. % '-live/3-lc$^0/1-0-'/3


{function, visit, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2495/next-probe/mapped_suffix.erl",
                     5}]}.
    {func_info,{atom,mapped_suffix},{atom,visit},2}.
  {label,6}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,last},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2495/next-probe/mapped_suffix.erl",
                     6}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,mapped_suffix},{atom,module_info},0}.
  {label,8}.
    {move,{atom,mapped_suffix},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,mapped_suffix},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,mapped_suffix},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-live/3-lc$^0/1-0-', 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2495/next-probe/mapped_suffix.erl",
                     4}]}.
    {func_info,{atom,mapped_suffix},{atom,'-live/3-lc$^0/1-0-'},3}.
  {label,12}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {allocate,3,3}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {get_list,{x,0},{x,1},{y,0}}.
    {move,{y,2},{x,0}}.
    {call,2,{f,6}}. % visit/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,2}}.
    {trim,1,2}.
    {move,{x,3},{x,0}}.
    {call,3,{f,12}}. % '-live/3-lc$^0/1-0-'/3
    {'%',{var_info,{x,0},[{type,{t_list,{t_cons,any,nil},nil}}]}}.
    {test_heap,6,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{y,1},{x,1},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,13}.
    {test,is_nil,{f,14},[{x,0}]}.
    return.
  {label,14}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/2-lc$^0/1-0-', 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2495/next-probe/mapped_suffix.erl",
                     3}]}.
    {func_info,{atom,mapped_suffix},{atom,'-run/2-lc$^0/1-0-'},2}.
  {label,16}.
    {test,is_nonempty_list,{f,17},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,1},{y,0}}.
    {move,{y,1},{x,0}}.
    {call,2,{f,6}}. % visit/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,16}}. % '-run/2-lc$^0/1-0-'/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_cons,
                         {t_union,
                             {t_atom,[done]},
                             none,
                             {t_integer,{42,42}},
                             {t_tuple,2,true,#{}},
                             none,none},
                         nil},
                     nil}}]}}.
    {test_heap,4,1}.
    {put_list,{y,0},{literal,[done,42]},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    {test,is_nil,{f,18},[{x,0}]}.
    return.
  {label,18}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
