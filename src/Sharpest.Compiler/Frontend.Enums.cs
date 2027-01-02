using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<EnumMemberSymbol, (EnumMemberDeclarationSyntax Syntax, EnumMemberSymbol? Previous)> enumMembers = [];
    private readonly Dictionary<EnumMemberSymbol, int> enumStates = [];
    private int enumDepth;

    private void CollectEnum(EnumDeclarationSyntax syntax, string prefix, bool nested)
    {
        CheckModifiers(syntax.Modifiers, syntax, nested
            ? [SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.PrivateKeyword]
            : [SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword]);
        if (syntax.AttributeLists.Count != 0) Unsupported(syntax, "枚举属性");
        var underlying = TypeSymbol.Int;
        if (syntax.BaseList is { } bases)
        {
            if (bases.Types.Count == 1 && bases.Types[0].Type is PredefinedTypeSyntax primitive &&
                IntegerTypes.FromKeyword(primitive.Keyword.Kind()) is { } integer && integer != TypeSymbol.Char)
                underlying = integer;
            else diagnostics.Report("SHP3027", "当前枚举底层类型支持 int、uint、long、ulong、sbyte、byte、short 或 ushort。", bases);
        }
        string name = syntax.Identifier.ValueText;
        var type = new EnumTypeSymbol(name, Join(prefix, name), underlying, nested ? prefix : null,
            !nested || syntax.Modifiers.Any(SyntaxKind.PublicKeyword) || syntax.Modifiers.Any(SyntaxKind.InternalKeyword), SourceLocation.At(syntax));
        if (!types.TryAdd(type.FullName, type)) diagnostics.Report("SHP1003", $"重复的类型 {type.FullName}。", syntax);
        var members = new List<EnumMemberSymbol>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in syntax.Members)
        {
            if (member.AttributeLists.Count != 0) Unsupported(member, "枚举成员属性");
            string memberName = member.Identifier.ValueText;
            if (memberName == name || !names.Add(memberName)) diagnostics.Report("SHP1003", "枚举成员名称重复或与枚举类型同名。", member);
            var symbol = new EnumMemberSymbol(memberName, type, SourceLocation.At(member));
            enumMembers.Add(symbol, (member, members.LastOrDefault()));
            members.Add(symbol);
        }
        type.Members = members;
    }

    private void BindEnumMembers()
    {
        foreach (var member in enumMembers.Keys) EvaluateEnumMember(member);
    }

    private HirConstant EvaluateEnumMember(EnumMemberSymbol member)
    {
        if (enumStates.GetValueOrDefault(member) == 1)
        {
            diagnostics.Report("SHP3027", "枚举常量存在循环依赖。", member.Location);
            return new(0, member.DeclaringType, member.Location);
        }
        if (enumStates.GetValueOrDefault(member) == 2) return new(member.Value, member.DeclaringType, member.Location);
        if (enumDepth >= 256)
        {
            diagnostics.Report("SHP3027", "枚举常量依赖超过当前 256 层限制。", member.Location);
            return new(0, member.DeclaringType, member.Location);
        }
        enumStates[member] = 1;
        enumDepth++;
        var (syntax, previous) = enumMembers[member];
        var type = member.DeclaringType;
        var maximum = IntegerTypes.Maximum(type.UnderlyingType);
        if (syntax.EqualsValue is { } initializer)
        {
            var value = EnumConstant(initializer.Value, type.FullName, type);
            bool fits = value is not null && IntegerTypes.ConstantConversion(value, type.UnderlyingType) &&
                IntegerTypes.Fits(IntegerTypes.Value(value.Value, value.Type), type.UnderlyingType);
            if (!fits) diagnostics.Report("SHP3027", "枚举初始值需要可转换到该底层类型的有效常量。", initializer);
            else member.Value = IntegerTypes.Truncate(IntegerTypes.Value(value!.Value, value.Type), type.UnderlyingType);
        }
        else if (previous is not null)
        {
            Int128 prior = IntegerTypes.Value(EvaluateEnumMember(previous).Value, type.UnderlyingType);
            if (prior == maximum) diagnostics.Report("SHP3027", "枚举隐式递增超出底层类型范围。", syntax);
            else member.Value = IntegerTypes.Truncate(prior + 1, type.UnderlyingType);
        }
        enumStates[member] = 2;
        enumDepth--;
        return new(member.Value, type, member.Location);
    }

    private HirConstant? EnumConstant(ExpressionSyntax syntax, string container, EnumTypeSymbol? declaration = null, bool checkOverflow = true) =>
        ScalarPatterns.Constant(syntax, checkOverflow,
            expression => expression is SizeOfExpressionSyntax size ? SizeOfConstant(size, container)
                : ResolveEnumConstant(expression, container, declaration) ?? ResolveMemberConstant(expression, container) as HirConstant,
            type => ResolveConstantType(type, container));

    private TypeSymbol? ResolveConstantType(TypeSyntax syntax, string container)
    {
        if (syntax is IdentifierNameSyntax name && activeTypeArguments?.ContainsKey(name.Identifier.ValueText) == true)
            return null;
        var type = ResolveType(syntax.ToString(), container, syntax) ?? NativeIntegerType(syntax);
        if (type is EnumTypeSymbol enumeration) CheckEnumAccess(enumeration, container, syntax);
        return NumericTypes.IsNumeric(type) || type == TypeSymbol.Bool || type is EnumTypeSymbol ? type : null;
    }

    private HirConstant? ResolveEnumConstant(ExpressionSyntax syntax, string container, EnumTypeSymbol? declaration)
    {
        EnumMemberSymbol? member = null;
        if (syntax is IdentifierNameSyntax name)
            member = declaration?.Members.FirstOrDefault(m => m.Name == name.Identifier.ValueText) ??
                ImportedStaticValue(name.Identifier.ValueText, container, name)?.Enum;
        else if (syntax is MemberAccessExpressionSyntax access && ResolveType(access.Expression.ToString(), container, access) is EnumTypeSymbol type)
        {
            CheckEnumAccess(type, container, access);
            member = type.Members.FirstOrDefault(m => m.Name == access.Name.Identifier.ValueText);
        }
        else if (syntax is QualifiedNameSyntax qualified && ResolveType(qualified.Left.ToString(), container, qualified) is EnumTypeSymbol enumeration)
        {
            CheckEnumAccess(enumeration, container, qualified);
            member = enumeration.Members.FirstOrDefault(m => m.Name == qualified.Right.Identifier.ValueText);
        }
        if (member is null) return null;
        var value = EvaluateEnumMember(member);
        return new(value.Value, member.DeclaringType == declaration ? declaration.UnderlyingType : member.DeclaringType, SourceLocation.At(syntax));
    }

    private void CheckEnumAccess(EnumTypeSymbol type, string container, SyntaxNode context)
    {
        if (type.Owner is { } owner && !type.IsAccessibleOutsideType && container != owner && !container.StartsWith(owner + ".", StringComparison.Ordinal))
            diagnostics.Report("SHP1006", $"无法从 {container} 访问私有枚举 {type}。", context);
    }

    private sealed partial class BodyBinder
    {
        // An implicit foreach cast uses its original type node as the binding site.
        // A same-named local constant must never turn that type into an operand.
        private HirConstant? Constant(ExpressionSyntax syntax, bool checkOverflow = true) =>
            syntax.Parent is ForEachStatementSyntax loop && loop.Type == syntax ? null : ScalarPatterns.Constant(syntax, checkOverflow,
            ResolveConstant,
            type => frontend.ResolveConstantType(type, function.Container));

        private static TypeSymbol ScalarStorage(TypeSymbol type) => type is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : type;
        private static bool IsScalar(TypeSymbol type) => IsInteger(type) || type == TypeSymbol.Bool || type is EnumTypeSymbol;
        private static HirExpression ConvertScalar(HirExpression value, TypeSymbol type, SourceLocation location, bool checkOverflow = false)
        {
            var source = ScalarStorage(value.Type);
            var target = ScalarStorage(type);
            if (source == target) return value.Type == type ? value : new HirUnary(UnaryOperator.Identity, value, type, location);
            if (NumericTypes.IsFloating(source) || NumericTypes.IsFloating(target))
                return new HirUnary(UnaryOperator.FloatConvert, value, type, location) { IsChecked = checkOverflow };
            if (IntegerTypes.IsNarrow(source))
                value = new HirUnary(IntegerTypes.Widen(source), value, TypeSymbol.Int, location);
            var op = IntegerTypes.Is64(target) ? IntegerTypes.IsUnsigned(target) ? UnaryOperator.ToUInt64 : UnaryOperator.ToInt64
                : target == TypeSymbol.UInt ? UnaryOperator.ToUInt32
                : target == TypeSymbol.Int ? source == TypeSymbol.UInt || IntegerTypes.Is64(source) ? UnaryOperator.ToInt32 : UnaryOperator.Identity
                : IntegerTypes.Narrow(target);
            return new HirUnary(op, value, type, location) { IsChecked = checkOverflow };
        }

        private static HirExpression ConvertEnumOffset(HirExpression value, TypeSymbol underlying) =>
            IntegerTypes.Implicit(value.Type, underlying) || value is HirConstant constant && IntegerTypes.ConstantConversion(constant, underlying)
                ? ConvertScalar(value, underlying, value.Location) : value;

        private HirExpression BindEnumBinary(HirExpression left, BinaryOperator op, HirExpression right, SyntaxNode context, SourceLocation location)
        {
            // Keep an exact underlying RHS as an offset; other zero constants
            // select enum difference. Reversed subtraction prefers enum difference for zero.
            if (op != BinaryOperator.Add && left.Type is EnumTypeSymbol leftEnum && EnumOperations.IsZero(right as HirConstant) &&
                (op != BinaryOperator.Subtract || right.Type != leftEnum.UnderlyingType))
                right = ConvertScalar(right, left.Type, right.Location);
            if (op != BinaryOperator.Add && right.Type is EnumTypeSymbol && EnumOperations.IsZero(left as HirConstant))
                left = ConvertScalar(left, right.Type, left.Location);
            if (left.Type is EnumTypeSymbol first) right = ConvertEnumOffset(right, first.UnderlyingType);
            if (right.Type is EnumTypeSymbol second) left = ConvertEnumOffset(left, second.UnderlyingType);
            TypeSymbol? result = EnumOperations.Result(left.Type, op, right.Type);
            if (result is null)
            {
                diagnostics.Report("SHP1004", $"枚举运算 {op} 不适用于 {left.Type} 与 {right.Type}。", context);
                return left;
            }
            if (context is BinaryExpressionSyntax constantSyntax && Constant(constantSyntax.Left) is not null && Constant(constantSyntax.Right) is not null)
            {
                if (Constant(constantSyntax, !IsUnchecked(constantSyntax)) is { } folded) return folded;
                diagnostics.Report("SHP1004", "枚举常量运算超出底层范围；需要显式 unchecked。", context);
            }
            var arithmeticType = ScalarStorage(left.Type) == TypeSymbol.ULong || ScalarStorage(right.Type) == TypeSymbol.ULong ? TypeSymbol.ULong : ScalarStorage(left.Type) == TypeSymbol.Long || ScalarStorage(right.Type) == TypeSymbol.Long ? TypeSymbol.Long
                : IntegerTypes.IsUInt(left.Type) || IntegerTypes.IsUInt(right.Type) ? TypeSymbol.UInt : TypeSymbol.Int;
            var binary = new HirBinary(ConvertScalar(left, arithmeticType, location), op,
                ConvertScalar(right, arithmeticType, location), result == TypeSymbol.Bool ? TypeSymbol.Bool : arithmeticType, location) { IsChecked = IsChecked(context) };
            return result == TypeSymbol.Bool ? binary : ConvertScalar(binary, result, location, IsChecked(context));
        }
    }
}
