{module, branch_inputs}.  %% version = 0

{exports, [{check,1},
           {guarded,2},
           {module_info,0},
           {module_info,1},
           {open,2},
           {select,2}]}.

{attributes, []}.

{labels, 26}.


{function, select, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",3}]}.
    {func_info,{atom,branch_inputs},{atom,select},2}.
  {label,2}.
    {test,is_nil,{f,3},[{x,0}]}.
    {move,{literal,[0]},{x,0}}.
    {call_only,2,{f,2}}. % select/2
  {label,3}.
    {test,is_nil,{f,4},[{x,1}]}.
    {move,{literal,[0]},{x,1}}.
    {call_only,2,{f,2}}. % select/2
  {label,4}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",6}]}.
    {call_ext,1,{extfunc,ordsets,from_list,1}}.
    {swap,{y,0},{x,0}}.
    {call_ext,1,{extfunc,ordsets,from_list,1}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0}]}}.
    {call_ext,2,{extfunc,ordsets,intersection,2}}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,key},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",7}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,5},[{x,0},{atom,true}]}.
    {move,{atom,found},{x,0}}.
    {deallocate,1}.
    return.
  {label,5}.
    {test,is_nil,{f,6},[{y,0}]}.
    {move,{atom,none},{x,0}}.
    {deallocate,1}.
    return.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",10}]}.
    {bif,hd,
         {f,0},
         [{tr,{y,0},
              {t_union,{t_atom,any},
                       {t_cons,any,any},
                       {t_number,any},
                       {t_tuple,0,false,#{}},
                       {t_record,nil,#{}},
                       other}}],
         {x,0}}.
    {deallocate,1}.
    return.


{function, check, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",12}]}.
    {func_info,{atom,branch_inputs},{atom,check},1}.
  {label,8}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{literal,[key]},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",13}]}.
    {call_ext,2,{extfunc,lists,prefix,2}}.
    {test,is_eq_exact,{f,10},[{x,0},{atom,true}]}.
    {test,is_eq_exact,{f,9},[{y,0},{literal,[key]}]}.
    {move,{atom,one},{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {move,{atom,many},{x,0}}.
    {deallocate,1}.
    return.
  {label,10}.
    {move,{atom,miss},{x,0}}.
    {deallocate,1}.
    return.


{function, open, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",18}]}.
    {func_info,{atom,branch_inputs},{atom,open},2}.
  {label,12}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",19}]}.
    {call_fun,1}.
    {select_val,{x,0},{f,16},{list,[{atom,false},{f,14},{atom,true},{f,13}]}}.
  {label,13}.
    {move,{atom,ok},{x,0}}.
    {deallocate,1}.
    return.
  {label,14}.
    {test,is_nil,{f,15},[{y,0}]}.
    {move,{atom,empty},{x,0}}.
    {deallocate,1}.
    return.
  {label,15}.
    {move,{atom,no},{x,0}}.
    {deallocate,1}.
    return.
  {label,16}.
    {case_end,{x,0}}.


{function, guarded, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",24}]}.
    {func_info,{atom,branch_inputs},{atom,guarded},2}.
  {label,18}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{atom,key},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2340/branch_inputs.erl",25}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,19},[{x,0},{atom,true}]}.
    {test,is_eq_exact,{f,21},[{y,0},{atom,true}]}.
    {move,{atom,yes},{x,0}}.
    {deallocate,2}.
    return.
  {label,19}.
    {test,is_nil,{f,20},[{y,1}]}.
    {move,{atom,empty},{x,0}}.
    {deallocate,2}.
    return.
  {label,20}.
    {move,{atom,no},{x,0}}.
    {deallocate,2}.
    return.
  {label,21}.
    {case_end,{atom,true}}.


{function, module_info, 0, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,branch_inputs},{atom,module_info},0}.
  {label,23}.
    {move,{atom,branch_inputs},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,branch_inputs},{atom,module_info},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_inputs},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
