{module, shared_columns}.  %% version = 0

{exports, [{choose,2},
           {fallback,2},
           {module_info,0},
           {module_info,1},
           {reverse,2},
           {run,2}]}.

{attributes, []}.

{labels, 25}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2442/next-probe/shared_columns.erl",
                     3}]}.
    {func_info,{atom,shared_columns},{atom,run},2}.
  {label,2}.
    {select_val,{x,0},{f,6},{list,[{atom,custom},{f,4},{atom,plain},{f,3}]}}.
  {label,3}.
    {test,is_eq_exact,{f,6},[{x,1},{integer,3}]}.
    {jump,{f,5}}.
  {label,4}.
    {test,is_eq_exact,{f,6},[{x,1},{integer,4}]}.
  {label,5}.
    {move,{atom,same},{x,0}}.
    return.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2442/next-probe/shared_columns.erl",
                     5}]}.
    {call_ext_only,2,{extfunc,shared_columns,fallback,2}}.


{function, choose, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2442/next-probe/shared_columns.erl",
                     6}]}.
    {func_info,{atom,shared_columns},{atom,choose},2}.
  {label,8}.
    {select_val,{x,0},{f,12},{list,[{atom,off},{f,10},{atom,on},{f,9}]}}.
  {label,9}.
    {test,is_eq_exact,{f,12},[{x,1},{literal,"first"}]}.
    {jump,{f,11}}.
  {label,10}.
    {test,is_eq_exact,{f,12},[{x,1},{literal,"second"}]}.
  {label,11}.
    {move,{literal,"yes"},{x,0}}.
    return.
  {label,12}.
    {move,nil,{x,0}}.
    return.


{function, fallback, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2442/next-probe/shared_columns.erl",
                     9}]}.
    {func_info,{atom,shared_columns},{atom,fallback},2}.
  {label,14}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, reverse, 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2442/next-probe/shared_columns.erl",
                     10}]}.
    {func_info,{atom,shared_columns},{atom,reverse},2}.
  {label,16}.
    {select_val,{x,0},{f,20},{list,[{atom,k},{f,18},{atom,v},{f,17}]}}.
  {label,17}.
    {test,is_eq_exact,{f,20},[{x,1},{integer,3}]}.
    {jump,{f,19}}.
  {label,18}.
    {test,is_eq_exact,{f,20},[{x,1},{integer,2}]}.
  {label,19}.
    {move,{atom,yes},{x,0}}.
    return.
  {label,20}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2442/next-probe/shared_columns.erl",
                     12}]}.
    {call_ext_only,2,{extfunc,shared_columns,fallback,2}}.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,shared_columns},{atom,module_info},0}.
  {label,22}.
    {move,{atom,shared_columns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,shared_columns},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,shared_columns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
