{module, keyed_modules}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,2},{run,1}]}.

{attributes, []}.

{labels, 21}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     3}]}.
    {func_info,{atom,keyed_modules},{atom,run},1}.
  {label,2}.
    {move,{x,0},{x,1}}.
    {move,{atom,mode},{x,0}}.
    {call_only,2,{f,4}}. % walk/2


{function, walk, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     4}]}.
    {func_info,{atom,keyed_modules},{atom,walk},2}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_atom,[mode]}}]}}.
    {test,is_nonempty_list,{f,8},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,1}}.
    {test,is_tagged_tuple,{f,7},[{x,2},3,{atom,mode}]}.
    {get_tuple_element,{x,2},1,{x,3}}.
    {test,is_atom,{f,7},[{x,3}]}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     5}]}.
    {call_ext,1,{extfunc,erlang,module_loaded,1}}.
    {select_val,{x,0},{f,9},{list,[{atom,false},{f,6},{atom,true},{f,5}]}}.
  {label,5}.
    {move,{y,2},{x,1}}.
    {move,{atom,mode},{x,0}}.
    {call_last,2,{f,4},3}. % walk/2
  {label,6}.
    {bif,self,{f,0},[],{x,1}}.
    {get_tuple_element,{y,1},2,{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{atom,accept},{x,4}}.
    {move,{atom,selected},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     6}]}.
    {apply_last,3,3}.
  {label,7}.
    {call_only,2,{f,4}}. % walk/2
  {label,8}.
    {move,{atom,done},{x,0}}.
    return.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     5}]}.
    {case_end,{x,0}}.


{function, open, 2, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     11}]}.
    {func_info,{atom,keyed_modules},{atom,open},2}.
  {label,11}.
    {test,is_nonempty_list,{f,15},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,1}}.
    {test,is_tuple,{f,14},[{x,2}]}.
    {test,test_arity,{f,14},[{x,2},3]}.
    {get_tuple_element,{x,2},0,{x,3}}.
    {test,is_eq_exact,{f,14},[{x,3},{x,0}]}.
    {get_tuple_element,{x,2},1,{x,3}}.
    {test,is_atom,{f,14},[{x,3}]}.
    {allocate,4,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     12}]}.
    {call_ext,1,{extfunc,erlang,module_loaded,1}}.
    {select_val,{x,0},{f,16},{list,[{atom,false},{f,13},{atom,true},{f,12}]}}.
  {label,12}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,2,{f,11},4}. % open/2
  {label,13}.
    {bif,self,{f,0},[],{x,1}}.
    {get_tuple_element,{y,1},2,{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{atom,accept},{x,4}}.
    {move,{atom,selected},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     13}]}.
    {apply_last,3,4}.
  {label,14}.
    {call_only,2,{f,11}}. % open/2
  {label,15}.
    {move,{atom,done},{x,0}}.
    return.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2475/next-probe/keyed_modules.erl",
                     12}]}.
    {case_end,{x,0}}.


{function, module_info, 0, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,keyed_modules},{atom,module_info},0}.
  {label,18}.
    {move,{atom,keyed_modules},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,keyed_modules},{atom,module_info},1}.
  {label,20}.
    {move,{x,0},{x,1}}.
    {move,{atom,keyed_modules},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
