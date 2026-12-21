using System.Diagnostics;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    private const string ErlangModuleName = "erlang";

    private const string RuntimeVersion = "17.1";

    private static object Dyn(string module, string function, object[] arguments)
    {
        // apply/3 is used to fold pure calls and to invoke known source functions.
        // A missing callee raises undef so the OTP fold can retain the call.
        if (!PassExports.HasModule(module))
        {
            try
            {
                return Builtin(module, function, arguments);
            }
            catch (MissingPrimitiveException)
            {
                throw Failure(ErlangErrorReasons.UndefinedFunction);
            }
        }

        return PassExports.Call(module, function, arguments);
    }

    private sealed class MissingPrimitiveException(string module, string function, int arity) : NotSupportedException(PassDiagnostics.MissingPrimitive(module, function, arity));

    public static object Builtin(string mod, string f, object[] args)
    {
        try
        {
            return InvokePrimitive(mod, f, args);
        }
        catch (ErlangException error)
        {
            // An ordinary Erlang exception is visible to the pass's try/catch.
            // Failed constant evaluation must keep the original runtime call.
            throw new Fault(ToValue(error.Reason));
        }
    }

    private static object InvokePrimitive(string mod, string f, object[] args)
    {
        object a = args.Length > 0 ? args[0] : Empty, b = args.Length > 1 ? args[1] : Empty, c = args.Length > 2 ? args[2] : Empty;
        switch (mod)
        {
            case "io" when f is "format" or "fwrite" && args.Length == 2 && Local.Caught is { } fault:
                // The OTP error path prints the current function and re-raises.
                // Attach the context to that exception without writing to the
                // caller's console or masking the actual compiler failure.
                fault.Data[PassDiagnostics.FunctionContext] = Chars(a) + Show(b);

                return "ok";
            case "lists":
                return ListFunction(f, args);
            case "maps":
                return Maps(f, args);
            case ErlangModuleName:
                break;
            case "binary" when f == "encode_unsigned":
                if (Big(a) < 0)
                {
                    throw Failure(ErlangErrorReasons.BadArgument);
                }

                return new BitString(Big(a).ToByteArray(true, true));
            case "binary" when f == "compile_pattern":
                return new BinaryPatterns(a);
            case "binary" when f == "match":
                return (b as BinaryPatterns ?? new BinaryPatterns(b)).Match(Bits(a));
            case "binary" when f == "part":
                return args.Length == 3
                    ? ErlangIoData.Part(ToTerm(a), ToTerm(b), ToTerm(c))
                    : ErlangIoData.Part(ToTerm(a), ToTerm(Element(b, 1)), ToTerm(Element(b, 2)));
            case "erts_internal" when f == "cmp_term":
                return (long)Math.Sign(Cmp(a, b, true));
            case "zlib" when f == "compress":
                return Compressed(a);
            case "unicode" when f == "characters_to_binary":
                if (b is "latin1")
                {
                    return new BitString(Encoding.UTF8.GetBytes(Encoding.Latin1.GetString(Io(a))));
                }

                return IoUnicodeCharacters.Encode(ToTerm(a));
            case "unicode" when f == "characters_to_list":
                return Text(IoUnicodeCharacters.Text(ToTerm(a)));
            case "io" when f == "printable_range":
                return "latin1";
            case "code" when f == "ensure_modules_loaded":
                object missing = From(Each(a).Where(module => module is not "unicode" && !PassExports.HasModule((string)module))
                    .Select(module => new object[] { module, "nofile" }));

                return missing == Empty ? "ok" : new object[] { "error", missing };
            case "math":
                return FoldMath(f, args);
            case "persistent_term" when f == "put":
                Local.Persistent[a] = b;

                return "ok";
            case "persistent_term" when f == "get":
                if (Local.Persistent.TryGetValue(a, out var saved))
                {
                    return saved;
                }

                return args.Length == 2 ? b : throw Failure(ErlangErrorReasons.BadArgument);
            // There are no shell arguments or environment overrides in the release
            // compiler. In particular, erl_features must never enable its test table.
            case "os" when f == "getenv":
                return "false";
            case "epp" when f == "default_encoding":
                return "utf8";
            case "os" when f == "type":
                return new object[] { "win32", "nt" };
            case "file" when f == "native_name_encoding":
                return "utf8";
            case "file" when f == "get_cwd" && args.Length == 0:
                return new object[] { "ok", Text(Local.WorkingDirectory) };
            case "file" when f == "get_cwd" && args.Length == 1:
                // A build profile describes one working drive. filename:absname_vr/3
                // handles the missing per-drive directory by using the volume root.
                return Local.WorkingDirectory.StartsWith(Chars(a), StringComparison.OrdinalIgnoreCase)
                    ? new object[] { "ok", Text(Local.WorkingDirectory) }
                    : new object[] { "error", "eacces" };
            case "code" when f == "lib_dir" && a is string library && Local.Files is { } paths:
                return paths.LibraryDirectory(library);
            case "io" when f is "getopts" or "setopts" or "scan_erl_form" && a is PassSourceFiles.Input device:
                return device.Io(f, args);
            case "file" when Local.Files is { } files:
                return files.FileOperation(f, args);
            case "init" when f == "get_arguments":
                return Empty;
            case "rand" when f == "export_seed":
                return Local.Random.Export();
            case "rand" when f == "seed" && a is "exsplus":
                return Local.Random.Seed(b);
            case "rand" when f == "uniform" && a is long limit:
                return Local.Random.Uniform(limit);
            case "ets":
                return TableOperation(f, args);
            default:
                throw new MissingPrimitiveException(mod, f, args.Length);
        }

        switch (f)
        {
            case "list_to_integer" or "binary_to_integer" or "list_to_float" or "binary_to_float":
                return ParseNumber(f, args);
            case "integer_to_binary" or "integer_to_list" or "float_to_binary" or "float_to_list":
                return FormatNumber(f, args);
            case "is_builtin" or "function_exported":
                if (a is not string module || b is not string function ||
                    c is not long arity || arity < ErlangFunctionParameters.MinimumQueryArity || arity > ErlangFunctionParameters.MaximumQueryArity)
                {
                    throw Failure(ErlangErrorReasons.BadArgument);
                }

                int queryArity = unchecked((int)arity);

                return Bool(NativeBuiltinCatalog.Contains(module, function, queryArity) ||
                    f == "function_exported" && PassExports.IsExported(module, function, queryArity));
            case "process_info" when ReferenceEquals(a, Local.Pid) && b is "current_stacktrace":
                return new object[] { b, CurrentStackTrace() };
            case "system_info" when a is "machine":
                return Text("BEAM");
            case "system_info" when a is "otp_release":
                return Text("29");
            case "system_info" when a is "version":
                return Text(RuntimeVersion);
            case "apply" when args.Length == 2:
                return Apply(a, Each(b).ToArray());
            case "apply":
                if (a is not string moduleName || b is not string func)
                {
                    throw Failure(ErlangErrorReasons.BadArgument);
                }

                return Dyn(moduleName, func, Each(c).ToArray());
            case "make_fun":
                if (a is not string owner || b is not string method)
                {
                    throw Failure(ErlangErrorReasons.BadArgument);
                }

                return new Closure(
                    Int(c),
                    values => Dyn(owner, method, values),
                    owner,
                    method
                )
                {
                    Export = true
                };
            case "fun_info":
                if (a is not Closure fun)
                {
                    throw Failure(ErlangErrorReasons.BadArgument);
                }

                object Info(object key) => new object[]
                {
                    key,
                    key switch
                    {
                        "name" => fun.Name ?? "anonymous",
                        "module" => fun.Module ?? "anonymous",
                        "arity" => (long)fun.Arity,
                        "type" => fun.Export ? "external" : "local",
                        _ => "undefined"
                    }
                };

                return args.Length == 2 ? Info(b) : From(new[] { "module", "name", "arity", "type" }.Select(Info));
            case "phash":
                return (long)ErlangPortableHash.Phash(ToTerm(a), checked((uint)Big(b)));
            case "throw":
                throw new Fault(a, ErlangExceptionClasses.Throw);
            case "error":
                throw new Fault(a);
            case "exit":
                throw new Fault(a, ErlangExceptionClasses.Exit);
            case "raise":
                if (Local.Caught is Fault ex && ex.Reason == b && ex.Kind.Equals(a) && ex.Trace == c)
                {
                    ExceptionDispatchInfo.Capture(ex).Throw();
                }

                throw new Fault(b, (string)a, c);
            case "process_flag" when a is "trap_exit":
                bool previous = Local.TrapExit;
                Local.TrapExit = Truth(b);

                return Bool(previous);
            case "monitor" when a is "process" && b is Session watched:
                return watched.Inbox.MonitorProcess(Local, watched);
            case "demonitor" when a is ProcessMonitor monitor:
                return Bool(monitor.Target.Inbox.Demonitor(monitor, Each(b).Contains("flush")));
            case "spawn_monitor" when args.Length == 1:
                return Spawn(a, monitor: true);
            case "spawn" when args.Length == 1:
                return Spawn(a);
            case "self":
                return Local.Pid;
            case "spawn_link":
                return RunLinked(a);
            case "get":
                return Local.Dict.GetValueOrDefault(a, "undefined");
            case "put":
                object prev = Local.Dict.GetValueOrDefault(a, "undefined");
                Local.Dict[a] = b;

                return prev;
            case "erase":
                return Local.Dict.Remove(a, out object? removed) ? removed : "undefined";
            case "monotonic_time":
                return Stopwatch.GetTimestamp();
            case "is_atom":
                return Bool(a is string);
            case "is_boolean":
                return Bool(a is "true" or "false");
            case "is_binary":
                return Bool(a is BitString { IsBinary: true });
            case "is_bitstring":
                return Bool(a is BitString);
            case "is_float":
                return Bool(a is double);
            case "is_integer":
                return Bool(a is long or BigInteger && (args.Length == 1 || Cmp(a, b) >= 0 && Cmp(a, c) <= 0));
            case "is_number":
                return Bool(a is long or BigInteger or double);
            case "is_list":
                return Bool(a == Empty || a is Link);
            case "is_map":
                return Bool(a is Table);
            case "is_tuple":
                return Bool(a is object[]);
            case "is_map_key":
                return Bool(ExpectMap(b).Find(a, out _));
            case "is_function":
                return Bool(a is Closure cl && (args.Length == 1 || cl.Arity == Int(b)));
            case "is_record" when args.Length == 3:
                return Bool(b is string tag && IsRecord(a, tag, Int(c)));
            case "is_record" when args.Length == 2:
                return Bool(a is object[] { Length: > 0 } fields && b is string name && name.Equals(fields[0]));
            case "is_record":
                return Bool(a is object[] { Length: > 0 } tupleRecord && tupleRecord[0] is string);
            case "is_pid":
                return Bool(a is Session);
            case "is_reference":
                return Bool(a is ProcessMonitor);
            case "is_port":
                return "false";
            case "map_size":
                return (long)ExpectMap(a).Count;
            case "map_get":
                return ExpectMap(b).Get(a);
            case "hd":
                return a is Link cell ? cell.Head : throw Failure(ErlangErrorReasons.BadArgument);
            case "tl":
                return a is Link rest ? rest.Tail : throw Failure(ErlangErrorReasons.BadArgument);
            case "length":
                return Each(a).LongCount();
            case "element":
                return Element(b, Int(a));
            case "tuple_size":
                return (long)Tup(a).Length;
            case "setelement":
                var tuple = (object[])Tup(b).Clone();
                int k = Int(a) - 1;
                if (k < 0 || k >= tuple.Length)
                {
                    throw Failure(ErlangErrorReasons.BadArgument);
                }

                tuple[k] = c;

                return tuple;
            case "make_tuple":
                return Enumerable.Repeat(b, Int(a)).ToArray();
            case "list_to_tuple":
                return Each(a).ToArray();
            case "tuple_to_list":
                return ListOn(Empty, Tup(a));
            case "size":
                return a is object[] t ? (long)t.Length : a is BitString { IsBinary: true } bb ? (long)bb.BitLength / BitsPerByte : throw Failure(ErlangErrorReasons.BadArgument);
            case "byte_size":
                return (long)(Bits(a).BitLength + 7) / BitsPerByte;
            case "bit_size":
                return (long)Bits(a).BitLength;
            case "iolist_to_binary":
                return new BitString(Io(a));
            case "list_to_binary" or "list_to_bitstring":
                return ErlangIoData.Flatten(ToTerm(a), allowBits: f == "list_to_bitstring", requireList: true);
            case "iolist_size":
                return (long)Io(a).Length;
            case "bitstring_to_list" or "binary_to_list" when args.Length == 1:
                return ToValue(ErlangIoData.ToList(ToTerm(a), f == "bitstring_to_list"));
            case "binary_to_list":
                return ToValue(ErlangIoData.SliceList(args.Select(ToTerm).ToArray()));
            case "binary_part" when args.Length == 3:
                return ErlangIoData.Part(ToTerm(a), ToTerm(b), ToTerm(c));
            case "binary_part":
                return b is object[] { Length: 2 } pair
                    ? ErlangIoData.Part(ToTerm(a), ToTerm(pair[0]), ToTerm(pair[1]))
                    : throw Failure(ErlangErrorReasons.BadArgument);
            case "split_binary":
                return ToValue(ErlangIoData.Split(ToTerm(a), ToTerm(b)));
            case "md5":
                return new BitString(MD5.HashData(Io(a)));
            case "term_to_binary":
                return Encode(a, b);
            case "atom_to_list":
                return a is string atom ? Text(atom) : throw Failure(ErlangErrorReasons.BadArgument);
            case "atom_to_binary":
                return EncodeAtom(a, b);
            case "binary_to_existing_atom":
                return DecodeAtom(a, b, existing: true);
            case "binary_to_atom":
                return DecodeAtom(a, b, existing: false);
            case "list_to_existing_atom":
                return AtomName(Chars(a), existing: true);
            case "list_to_atom":
                return AtomName(Chars(a), existing: false);
            case "float":
                return Finite(Num(a));
            case "abs":
                return a is double d ? (object)Math.Abs(d) : Narrow(BigInteger.Abs(Big(a)));
            case "trunc":
            case "ceil":
            case "floor":
            case "round":
                if (a is long or BigInteger)
                {
                    return a;
                }

                double num = Num(a);

                return Narrow(new BigInteger(f switch
                {
                    "trunc" => Math.Truncate(num),
                    "ceil" => Math.Ceiling(num),
                    "floor" => Math.Floor(num),
                    _ => Math.Round(num, MidpointRounding.AwayFromZero)
                }));
            case "min":
                return Cmp(a, b) <= 0 ? a : b;
            case "max":
                return Cmp(a, b) >= 0 ? a : b;
            case "+" or "-" or "not" or "bnot" when args.Length == 1:
                return Unary(f, a);
            case "+" or "-" or "*" or "/" or "rem" or "div" or "bsl" or "bsr" or "band" or "bor" or "bxor" or "xor" or "and" or "or" or "==" or "=:=" or "=/=" or "/=" or "<" or ">" or "=<" or ">=" or "++" or "--":
                return Binary(f, a, b);
        }

        throw new MissingPrimitiveException(ErlangModuleName, f, args.Length);
    }
}
