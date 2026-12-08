namespace CppSpy.Core.Decompiler;

public static class Simplify
{
    public static ulong MaskOf(int bits) => bits >= 64 ? ulong.MaxValue : (1UL << bits) - 1;

    public static Const MakeConst(long value, int bits) => new(bits >= 64 ? value : (long)((ulong)value & MaskOf(bits)), bits);

    public static long SignExtend(long value, int fromBits) =>
        fromBits >= 64 ? value : (long)((ulong)value << (64 - fromBits)) >> (64 - fromBits);

    public static Expr Fold(Expr expression)
    {
        for (int i = 0; i < 8; i++)
        {
            var next = ExprUtil.Map(expression, Step);
            if (next.Equals(expression)) return next;
            expression = next;
        }
        return expression;
    }

    public static Expr Step(Expr expression)
    {
        switch (expression)
        {
            case Trunc truncate: return FoldTrunc(truncate);
            case Ext extend: return FoldExt(extend);
            case Bin binary: return FoldBin(binary);
            case Un unary: return FoldUn(unary);
            case Cmp compare: return FoldCmp(compare);
            case CcOf conditionCode: return ResolveCc(conditionCode);
            case BoolNot boolNot: return FoldNot(boolNot);
            case BoolAnd boolAnd: return FoldAnd(boolAnd);
            case BoolOr boolOr: return FoldOr(boolOr);
            case Select selectNode: return FoldSelect(selectNode);
            case FBin floatBinary: return FoldFBin(floatBinary);
            case FUn floatUnary: return FoldFUn(floatUnary);
            case Cvt convert: return FoldCvt(convert);
            case Lane lane: return FoldLane(lane);
            case Pack pack: return FoldPack(pack);
            case Load { Addr: Select addressSelect } load when addressSelect.IfTrue is not (Const or Undef) && addressSelect.IfFalse is not (Const or Undef):
                return new Select(addressSelect.Cond, load with { Addr = addressSelect.IfTrue }, load with { Addr = addressSelect.IfFalse });

            case Load { Addr: VarRef { Var: { IsMutable: false, Def: Assign { Value: Select variableSelect } } } } variableLoad when variableSelect.IfTrue is not (Const or Undef) && variableSelect.IfFalse is not (Const or Undef):
                return new Select(variableSelect.Cond, variableLoad with { Addr = variableSelect.IfTrue }, variableLoad with { Addr = variableSelect.IfFalse });
            case Load { Addr: Bin { Op: BinOp.Add, A: VarRef { Var: { IsMutable: false, Def: Assign { Value: Select offsetSelect } } }, B: Const offset } addition } offsetLoad
                when offsetSelect.IfTrue is not (Const or Undef) && offsetSelect.IfFalse is not (Const or Undef):
                return new Select(offsetSelect.Cond, offsetLoad with { Addr = new Bin(BinOp.Add, offsetSelect.IfTrue, offset, addition.Width) }, offsetLoad with { Addr = new Bin(BinOp.Add, offsetSelect.IfFalse, offset, addition.Width) });
        }
        return expression;
    }

    private static Expr FoldTrunc(Trunc truncate)
    {
        switch (truncate.A)
        {
            case Const constant: return MakeConst(constant.Value, truncate.Width);
            case FConst: return truncate.A;
            case Trunc innerTruncate: return new Trunc(innerTruncate.A, Math.Min(innerTruncate.Width, truncate.Width));
            case Pack pack when truncate.Width == 32: return pack.Lanes[0];
            case Pack pairPack when truncate.Width == 64 && pairPack.Lanes.Count == 2: return pairPack;
            case Pack widePack when truncate.Width == 64 && widePack.Lanes.Count > 2: return new Pack(widePack.Lanes.Take(2).ToList());
            case Load { IsFloat: true } floatLoad when floatLoad.Bytes * 8 > truncate.Width: return new Load(floatLoad.Addr, truncate.Width / 8, false, true);
            case VarRef { Var.Class: RegClass.Float } floatVariable when floatVariable.Var.Bits == truncate.Width: return floatVariable;
            case VarRef { Var.Class: RegClass.Float } narrowVariable when narrowVariable.Var.Bits < truncate.Width: return narrowVariable;
            case Ext extend when truncate.Width <= extend.FromBits: return truncate.Width == extend.A.Bits ? extend.A : new Trunc(extend.A, truncate.Width);
            case Ext exactExtend when truncate.Width == 32 && exactExtend.FromBits == 32 && exactExtend.A.Bits == 32: return exactExtend.A;
            case Bin { Op: BinOp.Add or BinOp.Sub or BinOp.Mul or BinOp.And or BinOp.Or or BinOp.Xor } widerBinary when widerBinary.Width > truncate.Width:
                return new Bin(widerBinary.Op, widerBinary.A, widerBinary.B, truncate.Width);
            case Bin { Op: BinOp.Shl, B: Const shiftAmount } shiftBinary when shiftBinary.Width > truncate.Width && shiftAmount.Value >= 0 && shiftAmount.Value < truncate.Width:
                return new Bin(BinOp.Shl, shiftBinary.A, shiftAmount, truncate.Width);
            case Bin sameBinary when sameBinary.Width == truncate.Width: return sameBinary;
            case Un { Op: UnOp.Neg or UnOp.Not } unary when unary.Width > truncate.Width: return new Un(unary.Op, unary.A, truncate.Width);
            case Load exactLoad when exactLoad.Bytes * 8 == truncate.Width && !exactLoad.IsFloat: return exactLoad;
            case Load truncatedLoad when truncatedLoad.Bytes * 8 >= truncate.Width && !truncatedLoad.IsFloat: return new Load(truncatedLoad.Addr, truncate.Width / 8, truncatedLoad.Signed);
            case Select truncatedSelect: return new Select(truncatedSelect.Cond, FoldTrunc(new Trunc(truncatedSelect.IfTrue, truncate.Width)), FoldTrunc(new Trunc(truncatedSelect.IfFalse, truncate.Width)));
        }
        if (truncate.Width >= 64 && truncate.A.Bits >= 64) return truncate.A;
        if (truncate.A.Bits != 0 && truncate.A.Bits <= truncate.Width && truncate.A is not VarRef && truncate.A is not Load) return truncate.A;
        return truncate;
    }

    private static Expr FoldExt(Ext extend)
    {
        switch (extend.A)
        {
            case Const constant:
                return extend.Signed ? new Const(SignExtend(constant.Value, extend.FromBits), 64) : new Const((long)((ulong)constant.Value & MaskOf(extend.FromBits)), 64);
            case Ext innerExtend when innerExtend.Signed == extend.Signed && innerExtend.FromBits <= extend.FromBits: return innerExtend;
            case Ext innerUnsigned when !innerUnsigned.Signed && extend.Signed && innerUnsigned.FromBits < extend.FromBits: return innerUnsigned;
            case Trunc truncate when truncate.Width == extend.FromBits && truncate.A.Bits == extend.FromBits: return extend.Signed ? extend : new Ext(false, extend.FromBits, truncate.A);
            case Load unsignedLoad when !extend.Signed && !unsignedLoad.Signed && !unsignedLoad.IsFloat && unsignedLoad.Bytes * 8 <= extend.FromBits: return unsignedLoad;
            case Load signedLoad when extend.Signed && signedLoad.Signed && !signedLoad.IsFloat && signedLoad.Bytes * 8 <= extend.FromBits: return signedLoad;
        }
        return extend;
    }

    private static Expr FoldBin(Bin binary)
    {
        int width = binary.Width;
        var (left, right) = (binary.A, binary.B);

        if (left is Ext leftExtend && leftExtend.FromBits == width) left = leftExtend.A;
        if (right is Ext rightExtend && rightExtend.FromBits == width) right = rightExtend.A;

        if (!left.Equals(binary.A) || !right.Equals(binary.B)) binary = binary with { A = left, B = right };
        if (left is Const leftConstant && right is Const rightConstant) return EvalBin(binary.Op, leftConstant, rightConstant, width);

        if (binary.Op == BinOp.Add && width == 64)
        {
            if (left is StackAddr leftStack && right is Const addConstant) return new StackAddr(leftStack.Offset + addConstant.Value);
            if (right is StackAddr rightStack && left is Const leftOffset) return new StackAddr(rightStack.Offset + leftOffset.Value);
        }
        if (binary.Op == BinOp.Sub && width == 64 && left is StackAddr subStack && right is Const subConstant) return new StackAddr(subStack.Offset - subConstant.Value);

        if (binary.Op is BinOp.Add or BinOp.Mul or BinOp.And or BinOp.Or or BinOp.Xor && left is Const && right is not Const)
            return new Bin(binary.Op, right, left, width);

        if (right is Const constant)
        {
            long offsetValue = constant.Value;
            switch (binary.Op)
            {
                case BinOp.Add or BinOp.Sub or BinOp.Or or BinOp.Xor or BinOp.Shl or BinOp.LShr or BinOp.AShr or BinOp.Ror when offsetValue == 0: return left;
                case BinOp.Mul or BinOp.SDiv or BinOp.UDiv when offsetValue == 1: return left;
                case BinOp.Mul or BinOp.And when offsetValue == 0: return new Const(0, width);
                case BinOp.And when (ulong)offsetValue == MaskOf(width) || offsetValue == -1: return left;
            }

            if (binary.Op is BinOp.Add or BinOp.Sub && left is Bin { Op: BinOp.Add or BinOp.Sub, B: Const innerConstant } innerBinary && innerBinary.Width == width)
            {
                long firstOffset = innerBinary.Op == BinOp.Add ? innerConstant.Value : -innerConstant.Value;
                long secondOffset = binary.Op == BinOp.Add ? offsetValue : -offsetValue;
                long sum = firstOffset + secondOffset;
                return sum == 0 ? innerBinary.A : sum > 0 ? new Bin(BinOp.Add, innerBinary.A, MakeConst(sum, width), width) : new Bin(BinOp.Sub, innerBinary.A, MakeConst(-sum, width), width);
            }

            if (binary.Op == BinOp.Sub && width == 64 && offsetValue < 0 && offsetValue > -0x10000) return new Bin(BinOp.Add, left, new Const(-offsetValue, width), width);
            if (binary.Op == BinOp.Add && width == 64 && offsetValue < 0 && offsetValue > -0x10000) return new Bin(BinOp.Sub, left, new Const(-offsetValue, width), width);

            if (binary.Op is BinOp.Shl or BinOp.LShr && left is Bin { Op: var innerOp, B: Const shiftConstant } innerShift && innerOp == binary.Op && innerShift.Width == width && offsetValue + shiftConstant.Value < width)
                return new Bin(binary.Op, innerShift.A, new Const(offsetValue + shiftConstant.Value, 32), width);

            if (binary.Op == BinOp.And && left is Bin { Op: BinOp.And, B: Const maskConstant } innerAnd && innerAnd.Width == width)
                return new Bin(BinOp.And, innerAnd.A, MakeConst(maskConstant.Value & offsetValue, width), width);
            if (binary.Op == BinOp.Mul && left is Bin { Op: BinOp.Mul, B: Const mulConstant } innerMul && innerMul.Width == width) return new Bin(BinOp.Mul, innerMul.A, MakeConst(mulConstant.Value * offsetValue, width), width);
        }

        if (left.Equals(right))
        {
            if (binary.Op is BinOp.Sub or BinOp.Xor) return new Const(0, width);
            if (binary.Op is BinOp.And or BinOp.Or) return left;
        }

        if (left is Const { Value: 0 })
        {
            if (binary.Op == BinOp.Sub) return new Un(UnOp.Neg, right, width);
            if (binary.Op is BinOp.Add or BinOp.Or or BinOp.Xor) return right;
            if (binary.Op is BinOp.Mul or BinOp.And or BinOp.Shl or BinOp.LShr or BinOp.AShr) return new Const(0, width);
        }

        if (binary.Op == BinOp.Sub && right is Un { Op: UnOp.Neg } negation) return new Bin(BinOp.Add, left, negation.A, width);
        if (binary.Op == BinOp.Sub && left is Bin { Op: BinOp.Add } addition && addition.Width == width)
        {
            if (addition.B.Equals(right)) return addition.A;
            if (addition.A.Equals(right)) return addition.B;
        }
        if (binary.Op == BinOp.Add && right is Un { Op: UnOp.Neg } secondNegation) return new Bin(BinOp.Sub, left, secondNegation.A, width);
        return binary;
    }

    private static Expr EvalBin(BinOp op, Const left, Const right, int width)
    {
        ulong mask = MaskOf(width);
        ulong leftBits = (ulong)left.Value & mask, rightBits = (ulong)right.Value & mask;
        long leftSigned = SignExtend((long)leftBits, width), rightSigned = SignExtend((long)rightBits, width);
        ulong result;
        switch (op)
        {
            case BinOp.Add: result = leftBits + rightBits; break;
            case BinOp.Sub: result = leftBits - rightBits; break;
            case BinOp.Mul: result = leftBits * rightBits; break;
            case BinOp.And: result = leftBits & rightBits; break;
            case BinOp.Or: result = leftBits | rightBits; break;
            case BinOp.Xor: result = leftBits ^ rightBits; break;
            case BinOp.Shl: result = (int)(rightBits % (ulong)width) is var leftShift ? leftBits << leftShift : 0; break;
            case BinOp.LShr: result = (int)(rightBits % (ulong)width) is var rightShift ? leftBits >> rightShift : 0; break;
            case BinOp.AShr: result = (ulong)(leftSigned >> (int)(rightBits % (ulong)width)); break;
            case BinOp.Ror:
                {
                    int rotation = (int)(rightBits % (ulong)width);
                    result = rotation == 0 ? leftBits : ((leftBits >> rotation) | (leftBits << (width - rotation))) & mask;
                    break;
                }
            case BinOp.UDiv: if (rightBits == 0) return new Bin(op, left, right, width); result = leftBits / rightBits; break;
            case BinOp.SDiv: if (rightSigned == 0) return new Bin(op, left, right, width); result = (ulong)(leftSigned / rightSigned); break;
            default: return new Bin(op, left, right, width);
        }
        return MakeConst((long)result, width);
    }

    private static Expr FoldUn(Un unary)
    {
        if (unary.A is Const constant)
        {
            ulong mask = MaskOf(unary.Width);
            ulong bits = (ulong)constant.Value & mask;
            switch (unary.Op)
            {
                case UnOp.Neg: return MakeConst((long)(0 - bits), unary.Width);
                case UnOp.Not: return MakeConst((long)~bits, unary.Width);
                case UnOp.Clz: return MakeConst(System.Numerics.BitOperations.LeadingZeroCount(bits << (64 - unary.Width)) is var leadingZeros && bits == 0 ? unary.Width : leadingZeros, unary.Width);
            }
        }
        if (unary.Op == UnOp.Not && unary.A is Un { Op: UnOp.Not } innerNot && innerNot.Width == unary.Width) return innerNot.A;
        if (unary.Op == UnOp.Neg && unary.A is Un { Op: UnOp.Neg } innerNeg && innerNeg.Width == unary.Width) return innerNeg.A;
        return unary;
    }

    private static Expr FoldNot(BoolNot boolNot) => boolNot.A switch
    {
        BoolConst constant => new BoolConst(!constant.Value),
        BoolNot innerNot => innerNot.A,
        Cmp { IsFloat: false } compare => compare with { Cc = InvertCc(compare.Cc) },
        BoolAnd boolAnd => new BoolOr(FoldNot(new BoolNot(boolAnd.A)), FoldNot(new BoolNot(boolAnd.B))),
        BoolOr boolOr => new BoolAnd(FoldNot(new BoolNot(boolOr.A)), FoldNot(new BoolNot(boolOr.B))),
        _ => boolNot,
    };

    private static Expr FoldAnd(BoolAnd boolAnd)
    {
        if (boolAnd.A is BoolConst { Value: false } || boolAnd.B is BoolConst { Value: false }) return new BoolConst(false);
        if (boolAnd.A is BoolConst { Value: true }) return boolAnd.B;
        if (boolAnd.B is BoolConst { Value: true }) return boolAnd.A;
        if (boolAnd.A.Equals(boolAnd.B)) return boolAnd.A;
        return boolAnd;
    }

    private static Expr FoldOr(BoolOr boolOr)
    {
        if (boolOr.A is BoolConst { Value: true } || boolOr.B is BoolConst { Value: true }) return new BoolConst(true);
        if (boolOr.A is BoolConst { Value: false }) return boolOr.B;
        if (boolOr.B is BoolConst { Value: false }) return boolOr.A;
        if (boolOr.A.Equals(boolOr.B)) return boolOr.A;
        return boolOr;
    }

    private static Expr FoldSelect(Select selectNode)
    {
        if (selectNode.Cond is BoolConst constant) return constant.Value ? selectNode.IfTrue : selectNode.IfFalse;
        if (selectNode.IfTrue.Equals(selectNode.IfFalse)) return selectNode.IfTrue;

        if (selectNode.IfTrue is BoolConst trueConstant && selectNode.IfFalse is BoolConst falseConstant)
            return trueConstant.Value == falseConstant.Value ? trueConstant : (trueConstant.Value ? selectNode.Cond : new BoolNot(selectNode.Cond));
        if (IsBoolish(selectNode.IfTrue) && selectNode.IfFalse is BoolConst { Value: false }) return new BoolAnd(selectNode.Cond, selectNode.IfTrue);
        if (IsBoolish(selectNode.IfTrue) && selectNode.IfFalse is BoolConst { Value: true }) return new BoolOr(new BoolNot(selectNode.Cond), selectNode.IfTrue);
        if (IsBoolish(selectNode.IfFalse) && selectNode.IfTrue is BoolConst { Value: true }) return new BoolOr(selectNode.Cond, selectNode.IfFalse);
        if (IsBoolish(selectNode.IfFalse) && selectNode.IfTrue is BoolConst { Value: false }) return new BoolAnd(new BoolNot(selectNode.Cond), selectNode.IfFalse);
        if (selectNode.Cond is BoolNot negatedCondition) return new Select(negatedCondition.A, selectNode.IfFalse, selectNode.IfTrue);
        return selectNode;
    }

    private static bool IsBoolish(Expr e) => e is Cmp or BoolAnd or BoolOr or BoolNot or BoolConst;

    public static Cc InvertCc(Cc conditionCode) => conditionCode switch
    {
        Cc.Al => Cc.Nv,
        Cc.Nv => Cc.Al,
        _ => (Cc)((int)conditionCode ^ 1),
    };

    private static Cc SwapCc(Cc conditionCode) => conditionCode switch
    {
        Cc.Hs => Cc.Ls,
        Cc.Ls => Cc.Hs,
        Cc.Lo => Cc.Hi,
        Cc.Hi => Cc.Lo,
        Cc.Ge => Cc.Le,
        Cc.Le => Cc.Ge,
        Cc.Lt => Cc.Gt,
        Cc.Gt => Cc.Lt,
        _ => conditionCode,
    };

    private static Expr FoldCmp(Cmp compare)
    {
        int width = compare.Width;
        if (compare.A is Const leftConstant && compare.B is Const rightConstant && !compare.IsFloat)
        {
            ulong mask = MaskOf(width);
            ulong leftBits = (ulong)leftConstant.Value & mask, rightBits = (ulong)rightConstant.Value & mask;
            long leftSigned = SignExtend((long)leftBits, width), rightSigned = SignExtend((long)rightBits, width);
            bool isMatch = compare.Cc switch
            {
                Cc.Eq => leftBits == rightBits,
                Cc.Ne => leftBits != rightBits,
                Cc.Hs => leftBits >= rightBits,
                Cc.Lo => leftBits < rightBits,
                Cc.Hi => leftBits > rightBits,
                Cc.Ls => leftBits <= rightBits,
                Cc.Ge => leftSigned >= rightSigned,
                Cc.Lt => leftSigned < rightSigned,
                Cc.Gt => leftSigned > rightSigned,
                Cc.Le => leftSigned <= rightSigned,
                _ => false,
            };
            return new BoolConst(isMatch);
        }
        if (compare.A is Const && compare.B is not Const) return new Cmp(SwapCc(compare.Cc), compare.B, compare.A, width, compare.IsFloat);
        if (compare.IsFloat) return compare;

        if (compare.B is Const { Value: 0 } && compare.Cc is Cc.Ne or Cc.Eq)
        {
            Expr inner = compare.A;
            if (inner is Trunc or Ext)
            {
                var stripped = inner;
                while (stripped is Trunc or Ext) stripped = stripped is Trunc truncate ? truncate.A : ((Ext)stripped).A;
                if (IsBoolish(stripped) || stripped is Select) inner = stripped;
            }
            if (inner is Select { IfTrue: Const { Value: 1 }, IfFalse: Const { Value: 0 } } boolSelect) return compare.Cc == Cc.Ne ? boolSelect.Cond : new BoolNot(boolSelect.Cond);
            if (inner is Select { IfTrue: Const { Value: 0 }, IfFalse: Const { Value: 1 } } invertedSelect) return compare.Cc == Cc.Ne ? new BoolNot(invertedSelect.Cond) : invertedSelect.Cond;
            if (IsBoolish(inner)) return compare.Cc == Cc.Ne ? inner : new BoolNot(inner);

            if (inner is Bin { Op: BinOp.Sub } subtraction && subtraction.Width == width) return new Cmp(compare.Cc, subtraction.A, subtraction.B, width);

            if (inner is Bin { Op: BinOp.Xor } exclusiveOr && exclusiveOr.Width == width) return new Cmp(compare.Cc, exclusiveOr.A, exclusiveOr.B, width);
        }

        if (compare.B is Const { Value: 1 } && compare.Cc is Cc.Ne or Cc.Eq && (IsBoolish(compare.A) || compare.A is Select { IfTrue: Const { Value: 1 }, IfFalse: Const { Value: 0 } }))
        {
            var condition = compare.A is Select boolishSelect ? boolishSelect.Cond : compare.A;
            return compare.Cc == Cc.Eq ? condition : new BoolNot(condition);
        }
        return compare;
    }

    private static Expr ResolveCc(CcOf conditionOf)
    {
        var conditionCode = conditionOf.Cc;
        if (conditionCode == Cc.Al) return new BoolConst(true);
        if (conditionCode == Cc.Nv) return new BoolConst(false);

        switch (conditionOf.Flags)
        {
            case FlagsSub flagsSub:
                return CcSub(conditionCode, flagsSub.A, flagsSub.B, flagsSub.Width) ?? conditionOf;
            case FlagsAdd flagsAdd:
                {
                    Expr negB = flagsAdd.B is Const negatedConstant ? MakeConst(-negatedConstant.Value, flagsAdd.Width) : new Un(UnOp.Neg, flagsAdd.B, flagsAdd.Width);
                    return conditionCode switch
                    {
                        Cc.Eq or Cc.Ne => new Cmp(conditionCode, flagsAdd.A, negB, flagsAdd.Width),
                        _ => CcSub(conditionCode, flagsAdd.A, negB, flagsAdd.Width) ?? conditionOf,
                    };
                }
            case FlagsTest flagsTest:
                {
                    Expr and = new Bin(BinOp.And, flagsTest.A, flagsTest.B, flagsTest.Width);
                    var zero = new Const(0, flagsTest.Width);
                    return conditionCode switch
                    {
                        Cc.Eq => new Cmp(Cc.Eq, and, zero, flagsTest.Width),
                        Cc.Ne => new Cmp(Cc.Ne, and, zero, flagsTest.Width),
                        Cc.Mi or Cc.Lt => new Cmp(Cc.Lt, and, zero, flagsTest.Width),
                        Cc.Pl or Cc.Ge => new Cmp(Cc.Ge, and, zero, flagsTest.Width),
                        Cc.Gt => new Cmp(Cc.Gt, and, zero, flagsTest.Width),
                        Cc.Le => new Cmp(Cc.Le, and, zero, flagsTest.Width),
                        Cc.Lo or Cc.Ls => new BoolConst(true),
                        Cc.Hs or Cc.Hi => new BoolConst(false),
                        Cc.Vc => new BoolConst(true),
                        Cc.Vs => new BoolConst(false),
                        _ => conditionOf,
                    };
                }
            case FlagsFloat flagsFloat:
                return CcFloat(conditionCode, flagsFloat) ?? conditionOf;
            case FlagsConst flagsConstant:
                return new BoolConst(EvalNzcv(conditionCode, flagsConstant.Nzcv));
            case FlagsSelect flagsSelect:
                return FoldSelect(new Select(flagsSelect.Cond, ResolveCc(new CcOf(conditionCode, flagsSelect.IfTrue)), ResolveCc(new CcOf(conditionCode, flagsSelect.IfFalse))));
        }
        return conditionOf;
    }

    private static Expr? CcSub(Cc conditionCode, Expr left, Expr right, int width)
    {
        switch (conditionCode)
        {
            case Cc.Eq or Cc.Ne or Cc.Hs or Cc.Lo or Cc.Hi or Cc.Ls or Cc.Ge or Cc.Lt or Cc.Gt or Cc.Le:
                return new Cmp(conditionCode, left, right, width);
            case Cc.Mi: return new Cmp(Cc.Lt, new Bin(BinOp.Sub, left, right, width), new Const(0, width), width);
            case Cc.Pl: return new Cmp(Cc.Ge, new Bin(BinOp.Sub, left, right, width), new Const(0, width), width);
        }
        return null;
    }

    private static Expr? CcFloat(Cc conditionCode, FlagsFloat flagsFloat)
    {
        Expr Lt() => new Cmp(Cc.Lt, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true);
        Expr Le() => new Cmp(Cc.Le, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true);
        Expr Ge() => new Cmp(Cc.Ge, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true);
        Expr Gt() => new Cmp(Cc.Gt, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true);
        return conditionCode switch
        {
            Cc.Eq => new Cmp(Cc.Eq, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true),
            Cc.Ne => new Cmp(Cc.Ne, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true),
            Cc.Mi or Cc.Lo => Lt(),
            Cc.Ls => Le(),
            Cc.Ge => Ge(),
            Cc.Gt => Gt(),
            Cc.Pl or Cc.Hs => new BoolNot(Lt()),
            Cc.Hi => new BoolNot(Le()),
            Cc.Lt => new BoolNot(Ge()),
            Cc.Le => new BoolNot(Gt()),
            Cc.Vs => new Cmp(Cc.Vs, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true),
            Cc.Vc => new BoolNot(new Cmp(Cc.Vs, flagsFloat.A, flagsFloat.B, flagsFloat.IsDouble ? 64 : 32, true)),
            _ => null,
        };
    }

    private static bool EvalNzcv(Cc conditionCode, int flags)
    {
        bool negative = (flags & 8) != 0, zero = (flags & 4) != 0, carry = (flags & 2) != 0, overflow = (flags & 1) != 0;
        return conditionCode switch
        {
            Cc.Eq => zero,
            Cc.Ne => !zero,
            Cc.Hs => carry,
            Cc.Lo => !carry,
            Cc.Mi => negative,
            Cc.Pl => !negative,
            Cc.Vs => overflow,
            Cc.Vc => !overflow,
            Cc.Hi => carry && !zero,
            Cc.Ls => !carry || zero,
            Cc.Ge => negative == overflow,
            Cc.Lt => negative != overflow,
            Cc.Gt => !zero && negative == overflow,
            Cc.Le => zero || negative != overflow,
            Cc.Al => true,
            _ => false,
        };
    }

    private static Expr FoldLane(Lane lane)
    {
        switch (lane.Vec)
        {
            case Pack pack: return lane.Index < pack.Lanes.Count ? pack.Lanes[lane.Index] : new FConst(0, false);
            case Load { IsFloat: true, Bytes: >= 8 } load when lane.Index * 4 < load.Bytes:
                return new Load(lane.Index == 0 ? load.Addr : new Bin(BinOp.Add, load.Addr, new Const(lane.Index * 4)), 4, false, true);
            case Select selectNode: return new Select(selectNode.Cond, new Lane(selectNode.IfTrue, lane.Index), new Lane(selectNode.IfFalse, lane.Index));
            case FConst floatConstant when !floatConstant.IsDouble: return lane.Index == 0 ? floatConstant : new FConst(0, false);
            case FBin or FUn or Cvt or Trunc { Width: 32 } or StructPart { IsDouble: false } or Load { Bytes: 4, IsFloat: true }:
                return lane.Index == 0 ? lane.Vec : new FConst(0, false);
            case VarRef { Var.Class: RegClass.Float } floatReference when floatReference.Var.Bits == 32: return lane.Index == 0 ? floatReference : new FConst(0, false);
            case VarRef variableReference when variableReference.Var.Type.Kind == CsKind.Float: return lane.Index == 0 ? variableReference : new FConst(0, false);
        }
        return lane;
    }

    private static Expr FoldPack(Pack pack)
    {
        if (pack.Lanes.Count >= 2 && pack.Lanes[0] is Lane { Index: 0 } first)
        {
            bool same = true;
            for (int i = 0; i < pack.Lanes.Count && same; i++) same = pack.Lanes[i] is Lane lane && lane.Index == i && lane.Vec.Equals(first.Vec);
            if (same && first.Vec.Bits == pack.Bits) return first.Vec;
        }
        return pack;
    }

    private static Expr FoldFBin(FBin floatBinary)
    {
        if (floatBinary.A is FConst left && floatBinary.B is FConst right)
        {
            double result = floatBinary.Op switch
            {
                FOp.Add => left.Value + right.Value,
                FOp.Sub => left.Value - right.Value,
                FOp.Mul => left.Value * right.Value,
                FOp.Div => left.Value / right.Value,
                FOp.Max => Math.Max(left.Value, right.Value),
                FOp.Min => Math.Min(left.Value, right.Value),
                _ => double.NaN,
            };
            if (!double.IsNaN(result)) return new FConst(floatBinary.IsDouble ? result : (float)result, floatBinary.IsDouble);
        }
        return floatBinary;
    }

    private static Expr FoldFUn(FUn floatUnary)
    {
        if (floatUnary.A is FConst operand)
        {
            double? result = floatUnary.Op switch
            {
                FOp.Neg => -operand.Value,
                FOp.Abs => Math.Abs(operand.Value),
                FOp.Sqrt => Math.Sqrt(operand.Value),
                FOp.Floor => Math.Floor(operand.Value),
                FOp.Ceil => Math.Ceiling(operand.Value),
                FOp.Trunc => Math.Truncate(operand.Value),
                _ => null,
            };
            if (result is { } foldedValue) return new FConst(floatUnary.IsDouble ? foldedValue : (float)foldedValue, floatUnary.IsDouble);
        }
        if (floatUnary.Op == FOp.Neg && floatUnary.A is FUn { Op: FOp.Neg } inner) return inner.A;
        return floatUnary;
    }

    private static Expr FoldCvt(Cvt convert)
    {
        if (convert.Kind == CvtKind.BitsToFloat && convert.A is Const bitsConstant)
            return convert.ToBits == 64 ? new FConst(BitConverter.Int64BitsToDouble(bitsConstant.Value), true) : new FConst(BitConverter.Int32BitsToSingle((int)bitsConstant.Value), false);
        if (convert.Kind == CvtKind.FloatToFloat && convert.A is FConst floatConstant) return new FConst(floatConstant.Value, convert.ToBits == 64);
        if (convert.Kind == CvtKind.SIntToFloat && convert.A is Const signedConstant)
        {
            long signedValue = SignExtend(signedConstant.Value, convert.FromBits);
            return new FConst(convert.ToBits == 64 ? signedValue : (float)signedValue, convert.ToBits == 64);
        }
        if (convert.Kind == CvtKind.UIntToFloat && convert.A is Const unsignedConstant)
        {
            ulong unsignedValue = (ulong)unsignedConstant.Value & MaskOf(convert.FromBits);
            return new FConst(convert.ToBits == 64 ? unsignedValue : (float)unsignedValue, convert.ToBits == 64);
        }
        return convert;
    }
}
