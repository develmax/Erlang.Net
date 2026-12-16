{module, group_update}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,3}]}.

{attributes, []}.

{labels, 13}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2416/next-probe/group_update.erl",
                     4}]}.
    {func_info,{atom,group_update},{atom,run},3}.
  {label,2}.
    {test,is_nonempty_list,{f,4},[{x,1}]}.
    {get_list,{x,1},{x,3},{x,4}}.
    {test,is_tuple,{f,1},[{x,3}]}.
    {test,test_arity,{f,1},[{x,3},2]}.
    {get_tuple_element,{x,3},0,{x,5}}.
    {get_tuple_element,{x,3},1,{x,3}}.
    {test,is_tuple,{f,1},[{x,3}]}.
    {test,test_arity,{f,1},[{x,3},2]}.
    {get_tuple_element,{x,3},0,{x,6}}.
    {test,is_tagged_tuple,{f,1},[{x,2},4,{atom,store}]}.
    {allocate,7,7}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,6},{y,2}}.
    {move,{x,5},{y,3}}.
    {move,{x,4},{y,4}}.
    {move,{x,2},{y,5}}.
    {move,{x,0},{y,6}}.
    {get_tuple_element,{x,3},1,{x,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2416/next-probe/group_update.erl",
                     5}]}.
    {call,2,{f,6}}. % decode/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[unknown]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[unknown]},
                             2 =>
                                 {t_union,
                                     {t_atom,any},
                                     {t_cons,any,any},
                                     {t_number,any},
                                     {t_tuple,0,false,#{}},
                                     {t_record,nil,#{}},
                                     other}}}},
                      {{2,{t_atom,[value]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[value]},2 => {t_list,any,nil}}}}],
                     none,none}}]}}.
    {move,{x,0},{y,1}}.
    {test,is_tagged_tuple,
        {f,3},
        [{tr,{x,0},
             {t_union,none,none,none,
                 [{{2,{t_atom,[unknown]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[unknown]},
                         2 =>
                             {t_union,
                                 {t_atom,any},
                                 {t_cons,any,any},
                                 {t_number,any},
                                 {t_tuple,0,false,#{}},
                                 {t_record,nil,#{}},
                                 other}}}},
                  {{2,{t_atom,[value]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[value]},2 => {t_list,any,nil}}}}],
                 none,none}},
         2,
         {atom,value}]}.
    {get_tuple_element,{y,5},2,{y,0}}.
    {move,{y,0},{x,1}}.
    {move,nil,{x,2}}.
    {move,{y,6},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2416/next-probe/group_update.erl",
                     7}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {move,{y,0},{x,1}}.
    {move,{y,6},{x,2}}.
    {move,{x,0},{y,0}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2416/next-probe/group_update.erl",
                     8}]}.
    {call_ext,2,{extfunc,proplists,delete,2}}.
    {test_heap,18,1}.
    {get_tuple_element,{y,1},1,{x,1}}.
    {put_tuple2,{x,1},{list,[{y,2},{x,1}]}}.
    {put_tuple2,{x,1},{list,[{y,3},{x,1}]}}.
    {put_list,{x,1},{y,0},{x,1}}.
    {put_tuple2,{x,1},{list,[{y,6},{x,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {update_record,{atom,copy},
                   4,
                   {tr,{y,5},{t_tuple,4,true,#{1 => {t_atom,[store]}}}},
                   {x,2},
                   {list,[3,{tr,{x,0},{t_cons,any,any}}]}}.
    {move,{y,4},{x,1}}.
    {move,{y,6},{x,0}}.
    {call_last,3,{f,2},7}. % run/3
  {label,3}.
    {deallocate,7}.
    return.
  {label,4}.
    {test,is_nil,{f,1},[{x,1}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{atom,done},{x,2}]}}.
    return.


{function, decode, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2416/next-probe/group_update.erl",
                     13}]}.
    {func_info,{atom,group_update},{atom,decode},2}.
  {label,6}.
    {'%',{var_info,{x,1},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,7},[{x,0}]}.
    {test_heap,2,2}.
    {get_list,{x,0},{x,2},{x,0}}.
    {put_list,{x,2},{x,1},{x,1}}.
    {call_only,2,{f,6}}. % decode/2
  {label,7}.
    {test,is_nil,{f,8},[{x,0}]}.
    {allocate,0,2}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2416/next-probe/group_update.erl",
                     14}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,value},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,8}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,unknown},{x,0}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,group_update},{atom,module_info},0}.
  {label,10}.
    {move,{atom,group_update},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,group_update},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,group_update},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
