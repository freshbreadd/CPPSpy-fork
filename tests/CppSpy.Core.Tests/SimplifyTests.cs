using CppSpy.Core.Decompiler;

namespace CppSpy.Core.Tests;

public class SimplifyTests
{
    private static readonly Expr Source = new Load(new Const(0x1000), 8);
    private static readonly Expr Amount = new Load(new Const(0x2000), 4);

    [Fact]
    public void ShiftByConstantAtLeastTheTruncateWidthIsNotNarrowed()
    {
        Expr shifted = new Trunc(new Bin(BinOp.Shl, Source, new Const(40, 32), 64), 32);
        Assert.Equal(shifted, Simplify.Fold(shifted));
    }

    [Fact]
    public void ShiftByVariableAmountIsNotNarrowed()
    {
        Expr shifted = new Trunc(new Bin(BinOp.Shl, Source, Amount, 64), 32);
        Assert.Equal(shifted, Simplify.Fold(shifted));
    }

    [Fact]
    public void ShiftByConstantBelowTheTruncateWidthIsNarrowed()
    {
        Expr shifted = new Trunc(new Bin(BinOp.Shl, Source, new Const(8, 32), 64), 32);
        Assert.Equal(new Bin(BinOp.Shl, Source, new Const(8, 32), 32), Simplify.Fold(shifted));
    }

    [Fact]
    public void AdditionStillNarrowsUnderTruncate()
    {
        Expr sum = new Trunc(new Bin(BinOp.Add, Source, new Const(1, 64), 64), 32);
        Assert.Equal(new Bin(BinOp.Add, Source, new Const(1, 64), 32), Simplify.Fold(sum));
    }

    [Fact]
    public void RedundantWidthConversionAndMultiplicationByOneAreRemoved()
    {
        var value = new Var(RegClass.Int, 0) { Bits = 32 };
        Expr expression = new Trunc(
            new Bin(BinOp.Mul, new Ext(false, 32, new VarRef(value)), new Const(1, 32), 32),
            32);

        Assert.Equal(new VarRef(value), Simplify.Fold(expression));
    }

    [Fact]
    public void ExtensionIsRetainedWhenOperationUsesTheExtendedWidth()
    {
        var value = new Var(RegClass.Int, 0) { Bits = 32 };
        Expr extension = new Ext(false, 32, new VarRef(value));
        Expr expression = new Bin(BinOp.Add, extension, new Const(1, 64), 64);

        Assert.Equal(expression, Simplify.Fold(expression));
    }
}
