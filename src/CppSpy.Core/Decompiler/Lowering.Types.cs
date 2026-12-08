using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public static partial class Il2CppLowering
{
    public static CsType TypeOf(LoweringContext context, Expr expression)
    {
        switch (expression)
        {
            case VarRef v: return context.Types.TryGetValue(v.Var, out var t) ? t : v.Var.Type;
            case StringLit: return context.Model.StringCs;
            case NewObject no: return context.Model.ToCs(context.P.TypeTable.Get(no.TypeIndex));
            case NewWithCtor nc: return context.Model.ToCs(context.P.TypeTable.Get(nc.TypeIndex));
            case NewArray na: return context.Model.ToCs(context.P.TypeTable.Get(na.ElementTypeIndex));
            case FieldAccess fieldAccess: return FieldTypeOf(context, fieldAccess);
            case StaticFieldAccess sf: return FieldType(context, sf.FieldIndex);
            case NewValue nv: return nv.Type;
            case ArrayElem ae:
                {
                    var arrayType = TypeOf(context, ae.Array);
                    return arrayType.Ref is { Element: { } el } ? context.Model.ToCs(el) : ElemOfSize(ae.ElemBytes, ae.IsFloat);
                }
            case ArrayLength or StringLength: return CsType.Int32;
            case UnboxValue uv: return uv.IsFloat ? (uv.Bytes == 8 ? CsType.Double : CsType.Single) : IntOfSize(uv.Bytes, uv.Signed);
            case StringChar: return CsType.Char;
            case CallExpr callExpression: return CallType(context, callExpression);
            case IsInstOf io: return context.Model.ToCs(context.P.TypeTable.Get(io.TypeIndex));
            case BoxOf: return CsType.Object;
            case DefaultOf d: return d.Type;
            case MakeStruct ms: return ms.Type;
            case StructPart sp: return sp.IsDouble ? CsType.Double : CsType.Single;
            case Cmp or BoolAnd or BoolOr or BoolNot or BoolConst: return CsType.Bool;
            case Select { IfTrue: Const { Value: 1 }, IfFalse: Const { Value: 0 } }: return CsType.Bool;
            case Select s:
                {
                    var a = TypeOf(context, s.IfTrue);
                    return a.IsKnown ? a : TypeOf(context, s.IfFalse);
                }
            case FBin fb: return fb.IsDouble ? CsType.Double : CsType.Single;
            case FUn fu: return fu.IsDouble ? CsType.Double : CsType.Single;
            case FConst fc: return fc.IsDouble ? CsType.Double : CsType.Single;
            case Cvt cv:
                return cv.Kind switch
                {
                    CvtKind.SIntToFloat or CvtKind.UIntToFloat or CvtKind.BitsToFloat or CvtKind.FloatToFloat => cv.ToBits == 64 ? CsType.Double : CsType.Single,
                    CvtKind.FloatToSInt => cv.ToBits == 64 ? CsType.Int64 : CsType.Int32,
                    CvtKind.FloatToUInt => cv.ToBits == 64 ? CsType.UInt64 : CsType.UInt32,
                    _ => cv.ToBits == 64 ? CsType.Int64 : CsType.Int32,
                };
            case Load l: return l.IsFloat ? (l.Bytes == 8 ? CsType.Double : CsType.Single) : l.Bytes == 8 ? CsType.Unknown : IntOfSize(l.Bytes, l.Signed);
            case Trunc t2:
                {
                    var inner = TypeOf(context, t2.A);
                    if (inner.IsKnown && inner.Bits == t2.Width) return inner;
                    if (inner.IsInteger && t2.Width is 8 or 16 or 32 or 64) return IntOfSize(t2.Width / 8, inner.Signed);
                    return t2.Width switch { 8 => CsType.UInt8, 16 => CsType.Int16, 32 => CsType.Int32, _ => CsType.Unknown };
                }
            case Ext x:
                {
                    var inner = TypeOf(context, x.A);
                    if (inner.Kind == CsKind.Bool) return x.FromBits <= 32 ? CsType.Int32 : CsType.Int64;
                    return IntOfSize(8, x.Signed);
                }
            case Bin b:
                {
                    var ta = TypeOf(context, b.A);
                    var tb = TypeOf(context, b.B);
                    if (ta.IsInteger && ta.Bits == b.Width && (b.B is Const || !tb.IsKnown)) return ta;
                    if (tb.IsInteger && tb.Bits == b.Width && (b.A is Const || !ta.IsKnown)) return tb;
                    if (ta.IsInteger && tb.IsInteger && ta.Bits == b.Width && tb.Bits == b.Width && ta.Signed == tb.Signed) return ta;
                    bool signed = b.Op is not (BinOp.UDiv or BinOp.LShr);
                    return b.Width is 8 or 16 or 32 or 64 ? IntOfSize(b.Width / 8, signed) : CsType.Unknown;
                }
            case Un u: return u.Width is 8 or 16 or 32 or 64 ? IntOfSize(u.Width / 8, true) : CsType.Unknown;
        }
        return CsType.Unknown;
    }

    private static CsType IntOfSize(int bytes, bool signed) => bytes switch
    {
        1 => signed ? CsType.Int8 : CsType.UInt8,
        2 => signed ? CsType.Int16 : CsType.UInt16,
        4 => signed ? CsType.Int32 : CsType.UInt32,
        _ => signed ? CsType.Int64 : CsType.UInt64,
    };

    private static CsType ElemOfSize(int bytes, bool isFloat) => isFloat ? (bytes == 8 ? CsType.Double : CsType.Single) : IntOfSize(bytes, true);

    private static CsType FieldType(LoweringContext context, int fieldIndex)
    {
        if (fieldIndex < 0 || fieldIndex >= context.P.Meta.Fields.Length) return CsType.Unknown;
        return context.Model.ToCs(context.P.TypeTable.Get(context.P.Meta.Fields[fieldIndex].TypeIndex));
    }

    internal static TypeRef[] ReceiverClassArgs(LoweringContext context, Expr receiver, int declaringTypeDef)
    {
        var t = TypeOf(context, receiver).Ref;
        for (int guard = 0; t is not null && t.TypeDef >= 0 && guard < 16; guard++)
        {
            if (t.TypeDef == declaringTypeDef) return t.Args;
            int parent = context.P.Meta.Types[t.TypeDef].ParentIndex;
            if (parent < 0) break;
            t = context.Model.Subst(context.P.TypeTable.Get(parent), t.Args, Array.Empty<TypeRef>());
        }
        return Array.Empty<TypeRef>();
    }

    internal static MethodSig SigFor(LoweringContext context, int methodIndex, GenericMethodInfo? genericMethod, Expr? receiver)
    {
        var signature = context.Model.Sig(methodIndex, genericMethod);
        if (receiver is null || signature.IsStatic) return signature;
        var open = context.Model.Sig(methodIndex);
        if (!Il2CppModel.IsOpen(open.Return) && !open.Params.Any(p => Il2CppModel.IsOpen(p.Type))) return signature;
        bool sharedOnly = genericMethod is null || genericMethod.ClassArgs.All(a => a.Code is Et.Class or Et.String or Et.Object or Et.SzArray or Et.Array or Et.Var or Et.MVar);
        if (!sharedOnly) return signature;
        var args = ReceiverClassArgs(context, receiver, signature.DeclaringType);
        return args.Length > 0 ? context.Model.SigInstantiated(methodIndex, args, genericMethod?.MethodArgs) : signature;
    }

    private static CsType FieldTypeOf(LoweringContext context, FieldAccess fieldAccess)
    {
        if (fieldAccess.FieldIndex < 0 || fieldAccess.FieldIndex >= context.P.Meta.Fields.Length) return CsType.Unknown;
        var ft = context.P.TypeTable.Get(context.P.Meta.Fields[fieldAccess.FieldIndex].TypeIndex);
        if (Il2CppModel.IsOpen(ft))
        {
            var args = ReceiverClassArgs(context, fieldAccess.Object, context.P.Index.FieldOwner(fieldAccess.FieldIndex));
            if (args.Length > 0) ft = context.Model.Subst(ft, args, Array.Empty<TypeRef>());
        }
        return context.Model.ToCs(ft);
    }

    private static CsType CallType(LoweringContext context, CallExpr callExpression)
    {
        int mi;
        GenericMethodInfo? genericMethod = null;
        switch (callExpression.Target)
        {
            case ManagedTarget mt: mi = mt.MethodIndex; genericMethod = mt.GenericIndex >= 0 ? context.Env.GenericOf(mt.GenericIndex) : null; break;
            case VirtualTarget vt: mi = vt.MethodIndex; break;
            default: return CsType.Unknown;
        }
        var signature = SigFor(context, mi, genericMethod, callExpression.Args.Count > 0 ? callExpression.Args[0] : null);
        return context.Model.ToCs(signature.Return);
    }

    public static bool InferTypes(LoweringContext context)
    {
        bool any = false;
        for (int pass = 0; pass < 8; pass++)
        {
            bool changed = false;
            foreach (var block in context.Fn.Blocks)
            {
                foreach (var phi in block.Phis)
                {
                    var merged = MergeTypes(context, phi.Inputs.Values.Select(i => TypeOf(context, i)));
                    changed |= Set(context, phi.Dst, merged);
                }
                foreach (var statement in block.Stmts)
                {
                    if (statement is Assign assignment) changed |= Set(context, assignment.Dst, TypeOf(context, assignment.Value));
                    if (statement is Return { Value: VarRef rv } && !context.IsNative) changed |= Set(context, rv.Var, context.Model.ToCs(context.Sig.Return));
                    foreach (var operand in statement.Operands()) changed |= LearnFromUses(context, operand);
                }
            }
            any |= changed;
            if (!changed) break;
        }
        return any;
    }

    public static bool InferFlagVars(LoweringContext context)
    {
        var tested = new HashSet<Var>();
        void Scan(Expr expression) => ExprUtil.Visit(expression, node =>
        {
            if (node is Bin { Op: BinOp.And, B: Const { Value: 1 }, A: var a } && StripToVar(a) is { } v) tested.Add(v);
        });
        foreach (var block in context.Fn.Blocks)
        {
            foreach (var statement in block.Stmts) foreach (var operand in statement.Operands()) Scan(operand);
            foreach (var phi in block.Phis) foreach (var input in phi.Inputs.Values) Scan(input);
        }
        tested.RemoveWhere(v => context.Types.TryGetValue(v, out var t) && t.IsKnown && t.Kind != CsKind.Int);
        if (tested.Count == 0) return false;

        var inputs = new Dictionary<Var, List<Expr>>();
        foreach (var inputBlock in context.Fn.Blocks)
        {
            foreach (var phi in inputBlock.Phis) inputs[phi.Dst] = phi.Inputs.Values.ToList();
            foreach (var inputStatement in inputBlock.Stmts) if (inputStatement is Assign assignment && !assignment.Dst.IsMutable) inputs[assignment.Dst] = new List<Expr> { assignment.Value };
        }
        for (bool grow = true; grow;)
        {
            grow = false;
            foreach (var variable in tested.ToList())
                if (inputs.TryGetValue(variable, out var ins))
                    foreach (var growInput in ins)
                        if (StripToVar(growInput) is { } w && !(context.Types.TryGetValue(w, out var wt) && wt.IsKnown && wt.Kind != CsKind.Int) && tested.Add(w)) grow = true;
            foreach (var (w, ins) in inputs)
            {
                if (tested.Contains(w) || (context.Types.TryGetValue(w, out var wt2) && wt2.IsKnown && wt2.Kind != CsKind.Int)) continue;
                bool anyFlag = false, allOk = true;
                foreach (var flagInput in ins)
                {
                    var peeled = StripWidthConversions(flagInput);
                    if (peeled is Undef or Const { Value: 0 or 1 }) continue;
                    if (peeled is VarRef r && (tested.Contains(r.Var) || r.Var == w)) { anyFlag |= r.Var != w; continue; }
                    allOk = false;
                    break;
                }
                if (allOk && anyFlag) { tested.Add(w); grow = true; }
            }
        }

        bool IsFlagValue(Expr e)
        {
            e = StripWidthConversions(e);
            return e switch
            {
                Const { Value: 0 or 1 } => true,
                BoolConst or Cmp or BoolNot or BoolAnd or BoolOr => true,
                Select { IfTrue: Const { Value: 0 or 1 }, IfFalse: Const { Value: 0 or 1 } } => true,
                VarRef r => tested.Contains(r.Var) || (context.Types.TryGetValue(r.Var, out var rt) && rt.Kind == CsKind.Bool),
                _ => false,
            };
        }
        for (bool again = true; again;)
        {
            again = false;
            foreach (var v in tested.ToList())
            {
                bool ok;
                if (v.PhiDef is { } phi) ok = phi.Inputs.Values.All(i => i is Undef || (i is VarRef self && self.Var == v) || IsFlagValue(i));
                else if (v.Def is Assign definitionAssign) ok = IsFlagValue(definitionAssign.Value);
                else ok = false;
                if (!ok) { tested.Remove(v); again = true; }
            }
        }
        bool changed = false;
        foreach (var v in tested) if (!context.Types.TryGetValue(v, out var t) || t.Kind != CsKind.Bool) { context.Types[v] = CsType.Bool; changed = true; }
        return changed;
    }

    private static Var? StripToVar(Expr expression) => StripWidthConversions(expression) is VarRef r ? r.Var : null;

    private static Expr StripWidthConversions(Expr expression)
    {
        while (true)
        {
            if (expression is Trunc t) expression = t.A;
            else if (expression is Ext x) expression = x.A;
            else return expression;
        }
    }

    private static bool Set(LoweringContext context, Var variable, CsType type)
    {
        if (!type.IsKnown) return false;
        if (context.Types.TryGetValue(variable, out var old) && old.IsKnown)
        {
            if (old.Kind == CsKind.Ref && type.Kind == CsKind.Ref && old.Name == "object" && type.Name != "object") { context.Types[variable] = type; return true; }
            if (old.Kind == CsKind.Int && old.Ref is null && type.Kind is CsKind.Ref or CsKind.Struct or CsKind.Bool or CsKind.Float or CsKind.Double) { context.Types[variable] = type; return true; }
            return false;
        }
        context.Types[variable] = type;
        return true;
    }

    private static CsType MergeTypes(LoweringContext context, IEnumerable<CsType> types)
    {
        CsType? best = null;
        foreach (var type in types)
        {
            if (!type.IsKnown) continue;
            if (best is null) { best = type; continue; }
            if (best == type) continue;
            if (best.Kind == CsKind.Ref && type.Kind == CsKind.Ref)
            {
                int a = best.TypeDef, b = type.TypeDef;
                if (a >= 0 && b >= 0 && best.Ref!.Code == Et.Class && type.Ref!.Code == Et.Class)
                {
                    var common = context.Model.Ancestors(a).FirstOrDefault(x => context.Model.Ancestors(b).Contains(x), -1);
                    best = common >= 0 ? context.Model.ClassType(common) : CsType.Object;
                }
                else best = CsType.Object;
            }
        }
        return best ?? CsType.Unknown;
    }

    private static bool LearnFromUses(LoweringContext context, Expr expression)
    {
        bool changed = false;
        ExprUtil.Visit(expression, node =>
        {
            switch (node)
            {
                case FBin binary:
                    changed |= SetOperandType(context, binary.A, binary.IsDouble ? CsType.Double : CsType.Single);
                    changed |= SetOperandType(context, binary.B, binary.IsDouble ? CsType.Double : CsType.Single);
                    break;
                case FUn unary:
                    changed |= SetOperandType(context, unary.A, unary.IsDouble ? CsType.Double : CsType.Single);
                    break;
                case FlagsFloat floatComparison:
                    changed |= SetOperandType(context, floatComparison.A, floatComparison.IsDouble ? CsType.Double : CsType.Single);
                    changed |= SetOperandType(context, floatComparison.B, floatComparison.IsDouble ? CsType.Double : CsType.Single);
                    break;
                case Cmp { IsFloat: true } floatCompare:
                    var floatType = floatCompare.Width == 64 ? CsType.Double : CsType.Single;
                    changed |= SetOperandType(context, floatCompare.A, floatType);
                    changed |= SetOperandType(context, floatCompare.B, floatType);
                    break;
                case Cvt conversion when conversion.Kind is CvtKind.FloatToSInt or CvtKind.FloatToUInt or CvtKind.FloatToBits or CvtKind.FloatToFloat:
                    changed |= SetOperandType(context, conversion.A, conversion.FromBits == 64 ? CsType.Double : CsType.Single);
                    break;
                case CallExpr { Target: ManagedTarget mt } ce:
                    {
                        var genericMethod = mt.GenericIndex >= 0 ? context.Env.GenericOf(mt.GenericIndex) : null;
                        var signature = context.Model.Sig(mt.MethodIndex, genericMethod);
                        int i = 0;
                        if (!signature.IsStatic && ce.Args.Count > 0)
                        {
                            if (ce.Args[0] is VarRef rv && !TypeKnown(context, rv.Var))
                                changed |= Set(context, rv.Var, context.Model.ClassType(signature.DeclaringType));
                            i = 1;
                        }
                        foreach (var parameter in signature.Params)
                        {
                            if (i < ce.Args.Count && ce.Args[i] is VarRef av && !TypeKnown(context, av.Var) && !parameter.ByRef)
                            {
                                var pt = context.Model.ToCs(parameter.Type);
                                if (pt.Kind is CsKind.Ref or CsKind.Bool or CsKind.Float or CsKind.Double) changed |= Set(context, av.Var, pt);
                            }
                            i++;
                        }
                        break;
                    }
                case ArrayElem { Index: var ix } when StripAdd(ix) is VarRef iv && !TypeKnown(context, iv.Var):
                    changed |= Set(context, iv.Var, CsType.Int32);
                    break;
                case FieldAccess fieldAccess when fieldAccess.Object is VarRef fo && !TypeKnown(context, fo.Var):
                    {
                        int owner = context.P.Index.FieldOwner(fieldAccess.FieldIndex);
                        if (owner >= 0) changed |= Set(context, fo.Var, context.Model.ClassType(owner));
                        break;
                    }
            }
        });
        return changed;
    }

    private static bool SetOperandType(LoweringContext context, Expr expression, CsType type) =>
        StripToVar(expression) is { } variable && Set(context, variable, type);

    private static Expr StripAdd(Expr expression)
    {
        while (true)
        {
            if (expression is Bin { Op: BinOp.Add or BinOp.Sub, B: Const } b) expression = b.A;
            else if (expression is Ext x) expression = x.A;
            else if (expression is Trunc t) expression = t.A;
            else return expression;
        }
    }

    private static bool TypeKnown(LoweringContext context, Var variable) => context.Types.TryGetValue(variable, out var t) && t.IsKnown;
}
