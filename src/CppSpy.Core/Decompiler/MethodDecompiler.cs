using System.Collections.Concurrent;
using System.Diagnostics;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class MethodDecompiler
{
    private sealed record Cached(LoweringContext? Ctx, List<Node>? Nodes, string? Error, bool TimedOut = false);

    private const int MaxCachedMethods = 1024;

    private readonly BoundedCache<int, Lazy<Cached>> _cache = new(MaxCachedMethods);
    private readonly Lazy<DecompilerEnvironment> _env;
    private readonly Lazy<MethodLifter> _lifter;
    [ThreadStatic] private static long _deadlineTicks;
    [ThreadStatic] private static int _maxBytes;
    [ThreadStatic] private static TimeSpan _methodLimit;
    [ThreadStatic] private static CancellationToken _cancellation;
    private readonly ConcurrentDictionary<int, bool> _slow = new();

    public int MaxBytesInTypeView { get; set; } = 12 * 1024;

    public Il2CppProgram Program { get; }

    public MethodDecompiler(Il2CppProgram program) : this(program, new Lazy<DecompilerEnvironment>(() => new DecompilerEnvironment(program))) { }

    private MethodDecompiler(Il2CppProgram program, Lazy<DecompilerEnvironment> environment)
    {
        Program = program;
        _env = environment;
        _lifter = new Lazy<MethodLifter>(() => new MethodLifter(_env.Value));
    }

    public DecompilerEnvironment Environment => _env.Value;

    public ICollection<int> SlowMethods => _slow.Keys;

    public MethodDecompiler Separate() => new(Program, _env);

    public void BeginDocument(TimeSpan budget, int maxBytes = 0, CancellationToken cancellationToken = default)
    {
        _methodLimit = budget < DecompileBudget.PerMethod ? budget : DecompileBudget.PerMethod;
        _cancellation = cancellationToken;
        _deadlineTicks = Stopwatch.GetTimestamp() + (long)(budget.TotalSeconds * Stopwatch.Frequency);
        _maxBytes = maxBytes > 0 ? maxBytes : MaxBytesInTypeView;
    }

    public void EndDocument() { _deadlineTicks = 0; _maxBytes = 0; _cancellation = default; }

    public Action<int>? BodyNotWritten { get; set; }

    public VariableRenames Renames { get; set; } = new();

    public void Invalidate()
    {
        _cache.Clear();
        _nativeCache.Clear();
        _slow.Clear();
    }

    private bool OverBudget() => _deadlineTicks != 0 && Stopwatch.GetTimestamp() > _deadlineTicks;

    private bool IsDelegateBoilerplate(MethodInfo method) =>
        method.Name is ".ctor" or "Invoke" or "BeginInvoke" or "EndInvoke"
        && Environment.Model.Ancestors(method.TypeIndex).Any(t => Environment.Model.IsSystemType(t, "MulticastDelegate"));

    private sealed record StateMachine(string Kind, string Name, MethodInfo? MoveNext);

    private StateMachine? FindStateMachine(MethodInfo method)
    {
        var typeDef = Program.Meta.Types[method.TypeIndex];
        string prefix = "<" + method.Name + ">d__";
        for (int i = 0; i < typeDef.NestedTypeCount; i++)
        {
            int idx = typeDef.NestedTypesStart + i;
            if (idx < 0 || idx >= Program.Meta.NestedTypes.Length) break;
            int nested = Program.Meta.NestedTypes[idx];
            if (nested < 0 || nested >= Program.Types.Length || !Program.Types[nested].RawName.StartsWith(prefix, StringComparison.Ordinal)) continue;
            if (StateMachineKind(nested) is not { } kind) continue;
            var moveNext = Program.TypeMethods(nested)
                .Where(m => m >= 0 && m < Program.Methods.Length)
                .Select(m => Program.Methods[m])
                .FirstOrDefault(m => m.Name == "MoveNext" || m.Name.EndsWith(".MoveNext", StringComparison.Ordinal));
            return new StateMachine(kind, Program.Types[nested].RawName, moveNext is { Address: not 0 } ? moveNext : null);
        }
        return null;
    }

    private string? StateMachineKind(int typeIndex)
    {
        var typeDef = Program.Meta.Types[typeIndex];
        for (int k = 0; k < typeDef.InterfacesCount; k++)
        {
            int ii = typeDef.InterfacesStart + k;
            if (ii < 0 || ii >= Program.Meta.Interfaces.Length) break;
            var interfaceType = Program.TypeTable.Get(Program.Meta.Interfaces[ii]);
            if (interfaceType.TypeDef < 0) continue;
            string name = Program.Types[interfaceType.TypeDef].Name;
            if (name == "IAsyncStateMachine") return "async";
            if (name == "IEnumerator") return "iterator";
        }
        return null;
    }

    private bool WriteStateMachineHeader(ref MethodInfo method, SourceBuilder builder, bool compileSafe)
    {
        if (FindStateMachine(method) is not { } machine) return false;
        if (machine.MoveNext is null)
        {
            if (machine.Kind != "async") return false;
            Stub(builder, $"async method: the code is in {machine.Name}.MoveNext()", compileSafe);
            return true;
        }
        builder.Line($"// {machine.Kind} method: this is the body of {machine.Name}.MoveNext()");
        method = machine.MoveNext;
        return false;
    }

    public bool WriteBody(MethodInfo method, SourceBuilder builder, CSharpWriter writer)
    {
        if (method.Address == 0) return false;
        bool compileSafe = writer.CompileSafe;
        if (IsDelegateBoilerplate(method)) { Stub(builder, "implemented by the runtime (delegate member)"); return true; }
        if (WriteStateMachineHeader(ref method, builder, compileSafe)) return true;
        bool wholeType = _deadlineTicks != 0;
        if (wholeType)
        {
            ulong size = Program.Image.FunctionAt(method.Address)?.Size ?? 0;
            if (size > (ulong)(_maxBytes > 0 ? _maxBytes : MaxBytesInTypeView)) { BodyNotWritten?.Invoke(method.Index); Stub(builder, $"method is large ({size:N0} bytes of code); open it on its own to decompile it", compileSafe); return true; }
            if (_slow.ContainsKey(method.Index)) { BodyNotWritten?.Invoke(method.Index); Stub(builder, SlowMessage, compileSafe); return true; }
            if (OverBudget() && !_cache.Contains(method.Index)) { BodyNotWritten?.Invoke(method.Index); Stub(builder, "decompilation time budget for this view was used up; open the method on its own", compileSafe); return true; }
        }

        var cached = Get(method.Index);
        if (cached.Ctx is null || cached.Nodes is null)
        {
            BodyNotWritten?.Invoke(method.Index);
            Stub(builder, "cannot decompile: " + cached.Error, compileSafe);
            return true;
        }
        try
        {
            var emitter = new BodyEmitter(cached.Ctx, writer, builder, renames: Renames.ForMethod(method.Index));
            WithLimit(() => { emitter.WriteBody(cached.Nodes); return true; });
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException or InvalidCastException)
        {
            if (exception is DecompileTimeoutException) _slow.TryAdd(method.Index, true);
            BodyNotWritten?.Invoke(method.Index);
            Stub(builder, "cannot write the body: " + exception.Message, compileSafe);
        }
        return true;
    }

    public bool WriteBodyCpp(MethodInfo method, SourceBuilder builder)
    {
        if (method.Address == 0) return false;
        if (IsDelegateBoilerplate(method)) { Stub(builder, "implemented by the runtime (delegate member)"); return true; }
        if (WriteStateMachineHeader(ref method, builder, false)) return true;
        if (_deadlineTicks != 0)
        {
            ulong size = Program.Image.FunctionAt(method.Address)?.Size ?? 0;
            if (size > (ulong)(_maxBytes > 0 ? _maxBytes : MaxBytesInTypeView)) { Stub(builder, $"method is large ({size:N0} bytes of code); open it on its own to decompile it"); return true; }
            if (_slow.ContainsKey(method.Index)) { Stub(builder, SlowMessage); return true; }
            if (OverBudget() && !_cache.Contains(method.Index)) { Stub(builder, "decompilation time budget for this view was used up; open the method on its own"); return true; }
        }

        var cached = Get(method.Index);
        if (cached.Ctx is null || cached.Nodes is null) { Stub(builder, "cannot decompile: " + cached.Error); return true; }
        try
        {
            var emitter = new BodyEmitter(cached.Ctx, null, builder, cpp: true, renames: Renames.ForMethod(method.Index));
            WithLimit(() => { emitter.WriteBody(cached.Nodes); return true; });
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException or InvalidCastException)
        {
            if (exception is DecompileTimeoutException) _slow.TryAdd(method.Index, true);
            Stub(builder, "cannot write the body: " + exception.Message);
        }
        return true;
    }

    private static void Stub(SourceBuilder builder, string reason, bool compileSafe = false)
    {
        builder.Line("{");
        builder.Indent();
        builder.Line("// " + reason.Replace('\r', ' ').Replace('\n', ' '));
        if (compileSafe) builder.Line("throw new global::System.NotSupportedException(\"" + Constants.EscapeString(reason) + "\");");
        builder.Unindent();
        builder.Line("}");
    }

    private const string SlowMessage = "it takes too long to decompile here; open the method on its own";

    private static T WithLimit<T>(Func<T> action) => _deadlineTicks == 0 ? action() : DecompileBudget.Run(_methodLimit, _cancellation, action);

    private Cached Get(int methodIndex)
    {
        while (true)
        {
            var lazy = _cache.GetOrAdd(methodIndex, mi => new Lazy<Cached>(() => Build(mi)));
            Cached cached;
            try { cached = WithLimit(() => lazy.Value); }
            catch (OperationCanceledException)
            {
                _cache.Remove(methodIndex);
                throw;
            }
            if (!cached.TimedOut) return cached;
            _cache.Remove(methodIndex);
            if (_deadlineTicks == 0) continue;
            _slow.TryAdd(methodIndex, true);
            return cached;
        }
    }

    private Cached Build(int methodIndex)
    {
        var cached = BuildMethod(methodIndex);
        return cached.Error is not null && DecompileBudget.Expired ? new Cached(null, null, SlowMessage, TimedOut: true) : cached;
    }

    private Cached BuildMethod(int methodIndex)
    {
        try
        {
            var lowered = _lifter.Value.Lower(methodIndex);
            if (!lowered.IsOk) return new Cached(null, null, lowered.Error);
            var context = lowered.Value!;
            if (Backend.DuplicateSmallReturns(context.Fn)) { CfgEdit.Simplify(context.Fn); new Optimizer(context.Fn).Run(); }
            Backend.EliminatePhis(context.Fn);
            Backend.Inline(context.Fn);
            Backend.MergeConditions(context.Fn);
            var nodes = new Structurer(context.Fn).Run();
            ForEachRecovery.Run(nodes, context);
            return new Cached(context, nodes, null);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException or InvalidCastException)
        {
            return new Cached(null, null, exception.Message);
        }
    }

    private readonly BoundedCache<ulong, Lazy<Cached>> _nativeCache = new(MaxCachedMethods);

    public bool WriteNative(Function function, SourceBuilder builder, CSharpWriter? writer) => WriteNativeCore(function, builder, writer, cpp: false);

    public bool WriteNativeCpp(Function function, SourceBuilder builder) => WriteNativeCore(function, builder, null, cpp: true);

    private bool WriteNativeCore(Function function, SourceBuilder builder, CSharpWriter? writer, bool cpp)
    {
        var cached = _nativeCache.GetOrAdd(function.Addr, _ => new Lazy<Cached>(() => BuildNative(function))).Value;
        if (cached.Ctx is null || cached.Nodes is null) { builder.Line("// cannot decompile: " + cached.Error); return false; }
        builder.Line("// Native function with no managed signature: the parameters are guesses from the registers it reads.");
        var used = new HashSet<Var>();
        void Scan(IEnumerable<Node> nodes)
        {
            foreach (var n in nodes)
            {
                switch (n)
                {
                    case StmtNode statementNode: foreach (var op in statementNode.Stmt.Operands()) ExprUtil.Visit(op, e => { if (e is VarRef r) used.Add(r.Var); }); break;
                    case IfNode ifNode: ExprUtil.Visit(ifNode.Cond, e => { if (e is VarRef r) used.Add(r.Var); }); Scan(ifNode.Then); if (ifNode.Else is not null) Scan(ifNode.Else); break;
                    case WhileNode whileNode: if (whileNode.Cond is not null) ExprUtil.Visit(whileNode.Cond, e => { if (e is VarRef r) used.Add(r.Var); }); Scan(whileNode.Body); break;
                    case ForEachNode forEachNode: ExprUtil.Visit(forEachNode.Collection, e => { if (e is VarRef r) used.Add(r.Var); }); Scan(forEachNode.Body); break;
                    case DoWhileNode doWhileNode: ExprUtil.Visit(doWhileNode.Cond, e => { if (e is VarRef r) used.Add(r.Var); }); Scan(doWhileNode.Body); break;
                    case ForNode forNode: Scan(forNode.Init); ExprUtil.Visit(forNode.Cond, e => { if (e is VarRef r) used.Add(r.Var); }); Scan(forNode.Step); Scan(forNode.Body); break;
                    case SwitchNode switchNode: ExprUtil.Visit(switchNode.Value, e => { if (e is VarRef r) used.Add(r.Var); }); foreach (var switchCase in switchNode.Cases) Scan(switchCase.Body); if (switchNode.Default is not null) Scan(switchNode.Default); break;
                    case TryNode tryNode: Scan(tryNode.Body); Scan(tryNode.Handler); break;
                    case ReturnNode returnNode when returnNode.Value is not null: ExprUtil.Visit(returnNode.Value, e => { if (e is VarRef rr) used.Add(rr.Var); }); break;
                }
            }
        }
        Scan(cached.Nodes);
        var returnValues = cached.Ctx.Fn.Blocks
            .Select(block => block.Term)
            .OfType<Return>()
            .Select(term => term.Value)
            .Where(value => value is not null)
            .Cast<Expr>()
            .ToArray();
        string returnType = InferNativeReturnType(returnValues, cached.Ctx, cpp);
        string arguments = string.Join(", ", cached.Ctx.ParamVars
            .Where(used.Contains)
            .Select(parameter =>
            {
                CsType inferred = cached.Ctx.Types.TryGetValue(parameter, out var type) ? type : parameter.Type;
                return NativeParameterType(parameter, inferred, cpp) + " " + parameter.Name;
            }));
        builder.Write(returnType + " ");
        builder.Ref(function.DisplayName.Length > 0 ? Il2CppLowering.Sanitize(function.DisplayName) : CppSpy.Core.Naming.NativeNames.Unnamed(function.Addr), RefKind.Address, 0);
        builder.Line($"({arguments})");
        try
        {
            new BodyEmitter(cached.Ctx, writer, builder, cpp).WriteBody(cached.Nodes);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException or InvalidCastException)
        {
            Stub(builder, "cannot write the body: " + exception.Message);
        }
        return true;
    }

    private static string NativeParameterType(Var parameter, CsType type, bool cpp)
    {
        if (parameter.Class == RegClass.Float)
            return type.Kind == CsKind.Double || parameter.Bits > 32 ? "double" : "float";

        return type.Kind switch
        {
            CsKind.Bool => "bool",
            CsKind.Int when type.Name == "IntPtr" => cpp ? "void*" : "IntPtr",
            CsKind.Int => type.Bits <= 32 ? (type.Signed ? "int" : "uint") : (type.Signed ? "long" : "ulong"),
            CsKind.Pointer or CsKind.Ref => cpp ? "void*" : "IntPtr",
            CsKind.Struct when !string.IsNullOrWhiteSpace(type.Name) => type.Name,
            CsKind.Float => "float",
            CsKind.Double => "double",
            _ => parameter.Bits <= 32 ? "int" : "long",
        };
    }

    private static string InferNativeReturnType(IReadOnlyList<Expr> values, LoweringContext context, bool cpp)
    {
        if (values.Count == 0) return "void";

        string? inferred = null;
        foreach (var value in values)
        {
            string? current = NativeExpressionType(value, context, cpp);
            if (current is null || (inferred is not null && inferred != current))
                return "long";
            inferred = current;
        }

        return inferred ?? "long";
    }

    private static string? NativeExpressionType(Expr expression, LoweringContext context, bool cpp)
    {
        return expression switch
        {
            FBin binary => binary.IsDouble ? "double" : "float",
            FUn unary => unary.IsDouble ? "double" : "float",
            Load { IsFloat: true, Bytes: 4 } => "float",
            Load { IsFloat: true, Bytes: 8 } => "double",
            Cmp or BoolAnd or BoolOr or BoolNot or BoolConst => "bool",
            Const constant => constant.Width <= 32 ? "int" : "long",
            Bin binary => binary.Width <= 32 ? "int" : "long",
            VarRef reference => NativeTypeName(
                context.Types.TryGetValue(reference.Var, out var type) ? type : reference.Var.Type,
                reference.Var,
                cpp),
            Select select => NativeExpressionType(select.IfTrue, context, cpp) is { } left
                && NativeExpressionType(select.IfFalse, context, cpp) == left ? left : null,
            _ => null,
        };
    }

    private static string? NativeTypeName(CsType type, Var variable, bool cpp)
    {
        if (!type.IsKnown)
            return variable.Class == RegClass.Float
                ? (variable.Bits > 32 ? "double" : "float")
                : (variable.Bits <= 32 ? "int" : "long");

        return type.Kind switch
        {
            CsKind.Bool => "bool",
            CsKind.Int when type.Name == "IntPtr" => cpp ? "void*" : "IntPtr",
            CsKind.Int => type.Bits <= 32 ? (type.Signed ? "int" : "uint") : (type.Signed ? "long" : "ulong"),
            CsKind.Pointer or CsKind.Ref => cpp ? "void*" : "IntPtr",
            CsKind.Struct when !string.IsNullOrWhiteSpace(type.Name) => type.Name,
            CsKind.Float => "float",
            CsKind.Double => "double",
            _ => null,
        };
    }

    private Cached BuildNative(Function function)
    {
        try
        {
            var lowered = _lifter.Value.LowerNative(function.Addr, function.Size);
            if (!lowered.IsOk) return new Cached(null, null, lowered.Error);
            var context = lowered.Value!;
            Backend.EliminatePhis(context.Fn);
            Backend.Inline(context.Fn);
            Backend.MergeConditions(context.Fn);
            return new Cached(context, new Structurer(context.Fn).Run(), null);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException or InvalidCastException)
        {
            return new Cached(null, null, exception.Message);
        }
    }

    public string DumpIr(int methodIndex)
    {
        var lowered = _lifter.Value.Lower(methodIndex);
        return lowered.IsOk ? IrPrinter.Print(lowered.Value!.Fn) : "// " + lowered.Error;
    }
}
