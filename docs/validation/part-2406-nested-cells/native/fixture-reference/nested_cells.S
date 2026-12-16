{module, nested_cells}.  %% version = 0

{exports, [{check,1},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 14}.


{function, check, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2405/next-probe/nested_cells.erl",
                     3}]}.
    {func_info,{atom,nested_cells},{atom,check},1}.
  {label,2}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    {call_only,1,{f,4}}. % scan/1


{function, scan, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2405/next-probe/nested_cells.erl",
                     4}]}.
    {func_info,{atom,nested_cells},{atom,scan},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,9},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,bs_start_match3,{f,5},2,[{x,1}],{x,2}}.
    {bs_match,{f,6},
              {x,2},
              {commands,[{ensure_at_least,8,8},
                         {integer,3,{literal,[]},8,1,{x,1}},
                         {get_tail,3,8,{x,2}}]}}.
    {test_heap,4,3}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {call_only,1,{f,4}}. % scan/1
  {label,5}.
    {test,is_nonempty_list,{f,6},[{x,1}]}.
    {test_heap,4,2}.
    {get_list,{x,1},{x,2},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {call_only,1,{f,4}}. % scan/1
  {label,6}.
    {test,is_ne,{f,7},[{x,1},{integer,7}]}.
    {test,is_eq,{f,8},[{x,1},{integer,12}]}.
  {label,7}.
    {move,{atom,blocked},{x,0}}.
    return.
  {label,8}.
    {call_only,1,{f,4}}. % scan/1
  {label,9}.
    {move,{atom,clear},{x,0}}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,nested_cells},{atom,module_info},0}.
  {label,11}.
    {move,{atom,nested_cells},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,nested_cells},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,nested_cells},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
