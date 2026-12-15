{module, beam_transitive_record_checks}.  %% version = 0

{exports, [{checked,1},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 9}.


{function, checked, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2338/cycle/safe/beam_transitive_record_checks.erl",
                     5}]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,checked},1}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},2,{atom,entry}]}.
    {move,{atom,stop},{x,1}}.
    {call_only,2,{f,4}}. % inspect/2


{function, inspect, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2338/cycle/safe/beam_transitive_record_checks.erl",
                     6}]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,inspect},2}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[entry]}}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_atom,[stop]}}]}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.


{function, module_info, 0, 6}.
  {label,5}.
    {line,[]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,module_info},0}.
  {label,6}.
    {move,{atom,beam_transitive_record_checks},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,beam_transitive_record_checks},{atom,module_info},1}.
  {label,8}.
    {move,{x,0},{x,1}}.
    {move,{atom,beam_transitive_record_checks},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
