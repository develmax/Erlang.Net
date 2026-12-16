{module, effect_results}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{other,1},{run,1}]}.

{attributes, []}.

{labels, 29}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     3}]}.
    {func_info,{atom,effect_results},{atom,run},1}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {test,test_arity,{f,1},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_atom,{f,1},[{x,1}]}.
    {test_heap,4,2}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,2},{list,[{x,1},{atom,event},{integer,2}]}}.
    {test,is_atom,{f,3},[{x,0}]}.
    {test,is_eq_exact,{f,4},[{tr,{x,0},{t_atom,any}},{atom,absent}]}.
    {move,{atom,saved},{x,0}}.
    return.
  {label,3}.
    {test,is_nil,{f,4},[{x,0}]}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     8}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,12}}. % finish/1
    {'%',{var_info,{x,0},[{type,{t_atom,[saved]}}]}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     9}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,12}}. % finish/1
    {'%',{var_info,{x,0},[{type,{t_atom,[saved]}}]}}.
    {move,{atom,done},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     10}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call_last,1,{f,12},0}. % finish/1
  {label,4}.
    {test,is_nonempty_list,{f,5},[{x,0}]}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     12}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,12}}. % finish/1
    {'%',{var_info,{x,0},[{type,{t_atom,[saved]}}]}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     13}]}.
    {call,2,{f,9}}. % log/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[error]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[error]},2 => {t_atom,[stop]}}}},
                      {{2,{t_atom,[ok]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[ok]},
                             2 =>
                                 {t_tuple,3,true,
                                     #{1 => {t_atom,any},
                                       2 => {t_atom,[event]},
                                       3 => {t_integer,{2,2}}}}}}}],
                     none,none}}]}}.
    {call,1,{f,12}}. % finish/1
    {'%',{var_info,{x,0},[{type,{t_atom,[saved]}}]}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     14}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,12}}. % finish/1
    {'%',{var_info,{x,0},[{type,{t_atom,[saved]}}]}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,2,0}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     15}]}.
    {call,2,{f,9}}. % log/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[error]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[error]},2 => {t_atom,[stop]}}}},
                      {{2,{t_atom,[ok]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[ok]},
                             2 =>
                                 {t_tuple,3,true,
                                     #{1 => {t_atom,any},
                                       2 => {t_atom,[event]},
                                       3 => {t_integer,{2,2}}}}}}}],
                     none,none}}]}}.
    {call,1,{f,12}}. % finish/1
    {'%',{var_info,{x,0},[{type,{t_atom,[saved]}}]}}.
    {move,{atom,done},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     16}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call_last,1,{f,12},0}. % finish/1
  {label,5}.
    {allocate_heap,0,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     17}]}.
    {call,1,{f,15}}. % convert/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,any},
                       2 =>
                           {t_cons,
                               {t_union,
                                   {t_atom,any},
                                   none,
                                   {t_number,any},
                                   {t_tuple,0,false,#{}},
                                   {t_record,nil,#{}},
                                   other},
                               nil}}}}]}}.
    {call_last,1,{f,2},0}. % run/1


{function, log, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     20}]}.
    {func_info,{atom,effect_results},{atom,log},1}.
  {label,7}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done]},
                     none,none,
                     {t_tuple,3,true,
                         #{1 => {t_atom,any},
                           2 => {t_atom,[event]},
                           3 => {t_integer,{2,2}}}},
                     none,none}}]}}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,latest},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0}]}}.
    {deallocate,1}.
    return.


{function, log, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     21}]}.
    {func_info,{atom,effect_results},{atom,log},2}.
  {label,9}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,any}}]}}.
    {test,is_tagged_tuple,
          {f,10},
          [{tr,{x,0},
               {t_tuple,3,true,
                        #{1 => {t_atom,any},
                          2 => {t_atom,[event]},
                          3 => {t_integer,{2,2}}}}},
           3,
           {atom,stop}]}.
    {move,{literal,{error,stop}},{x,0}}.
    return.
  {label,10}.
    {allocate_heap,1,3,2}.
    {move,{x,0},{y,0}}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1}]}}.
    {move,{atom,data},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     22}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0}]}}.
    {deallocate,1}.
    return.


{function, finish, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     23}]}.
    {func_info,{atom,effect_results},{atom,finish},1}.
  {label,12}.
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,none,none,none,
         [{{2,{t_atom,[error]}},
           {t_tuple,2,true,#{1 => {t_atom,[error]},2 => {t_atom,[stop]}}}},
          {{2,{t_atom,[ok]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[ok]},
              2 =>
               {t_union,
                {t_atom,[done]},
                none,none,
                {t_tuple,3,true,
                 #{1 => {t_atom,any},
                   2 => {t_atom,[event]},
                   3 => {t_integer,{2,2}}}},
                none,none}}}}],
         none,none}}]}}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {test,is_eq_exact,{f,13},[{x,0},{atom,ok}]}.
    {move,{atom,saved},{x,0}}.
    return.
  {label,13}.
    {move,{atom,stop},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     24}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.


{function, convert, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     25}]}.
    {func_info,{atom,effect_results},{atom,convert},1}.
  {label,15}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,any},
                       2 =>
                           {t_union,
                               {t_atom,any},
                               none,
                               {t_number,any},
                               {t_tuple,0,false,#{}},
                               {t_record,nil,#{}},
                               other}}}}]}}.
    {test_heap,5,1}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.


{function, other, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     26}]}.
    {func_info,{atom,effect_results},{atom,other},1}.
  {label,17}.
    {test,is_tuple,{f,16},[{x,0}]}.
    {test,test_arity,{f,16},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_atom,{f,16},[{x,1}]}.
    {allocate_heap,2,4,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {get_tuple_element,{x,0},1,{y,1}}.
    {put_tuple2,{y,0},{list,[{x,1},{atom,event},{integer,2}]}}.
    {test,is_atom,{f,18},[{y,1}]}.
    {test,is_eq_exact,{f,19},[{tr,{y,1},{t_atom,any}},{atom,absent}]}.
    {jump,{f,20}}.
  {label,18}.
    {test,is_nil,{f,19},[{y,1}]}.
    {init_yregs,{list,[{y,1}]}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     30}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,23}}. % wrong/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done]},
                     none,none,
                     {t_tuple,3,true,
                         #{1 => {t_atom,any},
                           2 => {t_atom,[event]},
                           3 => {t_integer,{2,2}}}},
                     none,none}}]}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0}]}}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,23}}. % wrong/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done]},
                     none,none,
                     {t_tuple,3,true,
                         #{1 => {t_atom,any},
                           2 => {t_atom,[event]},
                           3 => {t_integer,{2,2}}}},
                     none,none}}]}}.
    {move,{atom,done},{x,0}}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,23}}. % wrong/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done]},
                     none,none,
                     {t_tuple,3,true,
                         #{1 => {t_atom,any},
                           2 => {t_atom,[event]},
                           3 => {t_integer,{2,2}}}},
                     none,none}}]}}.
    {jump,{f,20}}.
  {label,19}.
    {test,is_nonempty_list,{f,21},[{y,1}]}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     31}]}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,23}}. % wrong/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done]},
                     none,none,
                     {t_tuple,3,true,
                         #{1 => {t_atom,any},
                           2 => {t_atom,[event]},
                           3 => {t_integer,{2,2}}}},
                     none,none}}]}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {call,2,{f,9}}. % log/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[error]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[error]},2 => {t_atom,[stop]}}}},
                      {{2,{t_atom,[ok]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[ok]},
                             2 =>
                                 {t_tuple,3,true,
                                     #{1 => {t_atom,any},
                                       2 => {t_atom,[event]},
                                       3 => {t_integer,{2,2}}}}}}}],
                     none,none}}]}}.
    {call,1,{f,23}}. % wrong/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done,saved]},
                     none,none,
                     {t_tuple,3,true,
                         #{1 => {t_atom,any},
                           2 => {t_atom,[event]},
                           3 => {t_integer,{2,2}}}},
                     none,none}}]}}.
    {move,{atom,done},{x,0}}.
    {call,1,{f,7}}. % log/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,[ok]},
                       2 =>
                           {t_union,
                               {t_atom,[done]},
                               none,none,
                               {t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[event]},
                                     3 => {t_integer,{2,2}}}},
                               none,none}}}}]}}.
    {call,1,{f,23}}. % wrong/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done]},
                     none,none,
                     {t_tuple,3,true,
                         #{1 => {t_atom,any},
                           2 => {t_atom,[event]},
                           3 => {t_integer,{2,2}}}},
                     none,none}}]}}.
  {label,20}.
    {move,{atom,saved},{x,0}}.
    {deallocate,2}.
    return.
  {label,21}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{y,1}]}}.
    {trim,2,0}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     32}]}.
    {call,1,{f,15}}. % convert/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_atom,any},
                       2 =>
                           {t_cons,
                               {t_union,
                                   {t_atom,any},
                                   none,
                                   {t_number,any},
                                   {t_tuple,0,false,#{}},
                                   {t_record,nil,#{}},
                                   other},
                               nil}}}}]}}.
    {call_last,1,{f,17},0}. % other/1


{function, wrong, 1, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2449/next-probe/effect_results.erl",
                     35}]}.
    {func_info,{atom,effect_results},{atom,wrong},1}.
  {label,23}.
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,none,none,none,
         [{{2,{t_atom,[error]}},
           {t_tuple,2,true,#{1 => {t_atom,[error]},2 => {t_atom,[stop]}}}},
          {{2,{t_atom,[ok]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[ok]},
              2 =>
               {t_union,
                {t_atom,[done]},
                none,none,
                {t_tuple,3,true,
                 #{1 => {t_atom,any},
                   2 => {t_atom,[event]},
                   3 => {t_integer,{2,2}}}},
                none,none}}}}],
         none,none}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,24},[{x,1},{atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.
  {label,24}.
    {move,{atom,saved},{x,0}}.
    return.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,effect_results},{atom,module_info},0}.
  {label,26}.
    {move,{atom,effect_results},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,effect_results},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,effect_results},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
