{module, join_columns}.  %% version = 0

{exports, [{chain,3},
           {choose,5},
           {module_info,0},
           {module_info,1},
           {put,2},
           {run,3}]}.

{attributes, []}.

{labels, 26}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     3}]}.
    {func_info,{atom,join_columns},{atom,run},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,1},3,{atom,ctx}]}.
    {allocate,2,3}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {move,{x,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     4}]}.
    {call,2,{f,11}}. % read/2
    {get_tuple_element,{y,1},1,{y,0}}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{x,0},{y,1}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     5}]}.
    {call,3,{f,13}}. % merge/3
    {swap,{y,0},{x,0}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     6}]}.
    {call,2,{f,15}}. % mask/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_union,
                         {t_atom,any},
                         {t_cons,any,any},
                         {t_number,any},
                         {t_tuple,0,false,#{}},
                         {t_record,nil,#{}},
                         other},
                     nil}}]}}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0},{y,1}]}}.
    {deallocate,2}.
    return.


{function, chain, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     8}]}.
    {func_info,{atom,join_columns},{atom,chain},3}.
  {label,4}.
    {test,is_tagged_tuple,{f,3},[{x,1},3,{atom,ctx}]}.
    {allocate,4,3}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {get_tuple_element,{x,1},1,{y,0}}.
    {move,{x,2},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     9}]}.
    {call,2,{f,11}}. % read/2
    {move,{y,1},{x,1}}.
    {call,2,{f,11}}. % read/2
    {swap,{y,3},{x,0}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     10}]}.
    {call,2,{f,11}}. % read/2
    {move,{y,0},{x,1}}.
    {move,{y,2},{x,2}}.
    {move,{x,0},{y,2}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     11}]}.
    {call,3,{f,13}}. % merge/3
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,1},{x,2}}.
    {move,{atom,put},{x,3}}.
    {move,{literal,{code,ok}},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     12}]}.
    {apply,2}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,2}}.
    {move,{x,0},{x,4}}.
    {trim,2,2}.
    {move,{y,1},{x,0}}.
    {call,5,{f,6}}. % choose/5
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0},{x,0}]}}.
    {deallocate,2}.
    return.


{function, choose, 5, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     13}]}.
    {func_info,{atom,join_columns},{atom,choose},5}.
  {label,6}.
    {test,is_nil,{f,7},[{x,0}]}.
    {allocate,0,5}.
    {move,{x,3},{x,2}}.
    {move,{x,4},{x,1}}.
    {move,{atom,put},{x,3}}.
    {move,{literal,{code,empty}},{x,0}}.
    {apply_last,2,0}.
  {label,7}.
    {allocate,2,5}.
    {move,{x,4},{y,0}}.
    {move,{x,3},{y,1}}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     15}]}.
    {call,2,{f,15}}. % mask/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_union,
                         {t_atom,any},
                         {t_cons,any,any},
                         {t_number,any},
                         {t_tuple,0,false,#{}},
                         {t_record,nil,#{}},
                         other},
                     nil}}]}}.
    {test,is_nonempty_list,{f,8},[{x,0}]}.
    {get_tl,{x,0},{x,1}}.
    {test,is_nil,
          {f,9},
          [{tr,{x,1},
               {t_list,{t_union,{t_atom,any},
                                {t_cons,any,any},
                                {t_number,any},
                                {t_tuple,0,false,#{}},
                                {t_record,nil,#{}},
                                other},
                       nil}}]}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     17}]}.
    {call,1,{f,19}}. % one/1
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,any},
                                   {t_cons,any,any},
                                   {t_number,any},
                                   {t_tuple,0,false,#{}},
                                   {t_record,nil,#{}},
                                   other}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,key},{x,0}]}}.
    {move,{y,1},{x,2}}.
    {move,{atom,put},{x,3}}.
    {move,{y,0},{x,1}}.
    {apply_last,2,2}.
  {label,8}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{atom,put},{x,3}}.
    {move,{literal,{code,none}},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     16}]}.
    {apply_last,2,2}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     15}]}.
    {case_end,{x,0}}.


{function, read, 2, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     19}]}.
    {func_info,{atom,join_columns},{atom,read},2}.
  {label,11}.
    return.


{function, merge, 3, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     20}]}.
    {func_info,{atom,join_columns},{atom,merge},3}.
  {label,13}.
    {'%',{var_info,{x,2},[{type,{t_tuple,3,true,#{1 => {t_atom,[ctx]}}}}]}}.
    {move,{x,1},{x,0}}.
    return.


{function, mask, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     21}]}.
    {func_info,{atom,join_columns},{atom,mask},2}.
  {label,15}.
    {test,is_atom,{f,16},[{x,0}]}.
    {test,is_eq_exact,{f,17},[{tr,{x,0},{t_atom,any}},{atom,long}]}.
    {move,{literal,[1,2]},{x,0}}.
    return.
  {label,16}.
    {test,is_nil,{f,17},[{x,0}]}.
    return.
  {label,17}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    return.


{function, one, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     24}]}.
    {func_info,{atom,join_columns},{atom,one},1}.
  {label,19}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_cons,
                     {t_union,
                         {t_atom,any},
                         {t_cons,any,any},
                         {t_number,any},
                         {t_tuple,0,false,#{}},
                         {t_record,nil,#{}},
                         other},
                     nil}}]}}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nil,
          {f,18},
          [{tr,{x,2},
               {t_list,{t_union,{t_atom,any},
                                {t_cons,any,any},
                                {t_number,any},
                                {t_tuple,0,false,#{}},
                                {t_record,nil,#{}},
                                other},
                       nil}}]}.
    {move,{x,1},{x,0}}.
    return.


{function, put, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2426/next-probe/join_columns.erl",
                     25}]}.
    {func_info,{atom,join_columns},{atom,put},2}.
  {label,21}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,join_columns},{atom,module_info},0}.
  {label,23}.
    {move,{atom,join_columns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,join_columns},{atom,module_info},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,join_columns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
