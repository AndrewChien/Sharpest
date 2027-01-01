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
            if (bases.Types.Count == 1 && bases.Types[0].Type is PredefinedTypeSyntax primitive && primitive.Keyword.IsKind(SyntaxKind.ByteKeyword))
                underlying = TypeSymbol.Byte;
            else if (bases.Types.Count != 1 || bases.Types[0].Type is not PredefinedTypeSyntax integer || !integer.Keyword.IsKind(SyntaxKind.IntKeyword))
                diagnostics.Report("SHP3027", "当前枚举底层类型支持 int 或 byte。", bases);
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
        var maximum = type.UnderlyingType == TypeSymbol.Byte ? 255 : int.MaxValue;
        var minimum = type.UnderlyingType == TypeSymbol.Byte ? 0 : int.MinValue;
        if (syntax.EqualsValue is { } initializer)
        {
            var value = EnumConstant(initializer.Value, type.FullName, type);
            bool fits = value is not null && (value.Type == type.UnderlyingType ||
                type.UnderlyingType == TypeSymbol.Int && (value.Type == TypeSymbol.Byte || value.Type == TypeSymbol.Char) ||
                type.UnderlyingType == TypeSymbol.Byte && value.Type == TypeSymbol.Int) && value.Value >= minimum && value.Value <= maximum;
            if (!fits) diagnostics.Report("SHP3027", "枚举初始值需要可转换到该底层类型的有效常量。", initializer);
            else member.Value = value!.Value;
        }
        else if (previous is not null)
        {
            long next = (long)EvaluateEnumMember(previous).Value + 1;
            if (next > maximum) diagnostics.Report("SHP3027", "枚举隐式递增超出底层类型范围。", syntax);
            else member.Value = (int)next;
        }
        enumStates[member] = 2;
        enumDepth--;
        return new(member.Value, type, member.Location);
    }

    private HirConstant? EnumConstant(ExpressionSyntax syntax, string container, EnumTypeSymbol? declaration = null, bool checkOverflow = true) =>
        ScalarPatterns.Constant(syntax, checkOverflow,
            expression => ResolveEnumConstant(expression, container, declaration) ?? ResolveMemberConstant(expression, container) as HirConstant,
            type => ResolveEnumType(type, container));

    private EnumTypeSymbol? ResolveEnumType(TypeSyntax syntax, string container)
    {
        var type = ResolveType(syntax.ToString(), container, syntax) as EnumTypeSymbol;
        if (type is not null) CheckEnumAccess(type, container, syntax);
        return type;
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
        private HirConstant? Constant(ExpressionSyntax syntax, bool checkOverflow = true) => ScalarPatterns.Constant(syntax, checkOverflow,
            ResolveConstant,
            type => frontend.ResolveEnumType(type, function.Container));

        private static TypeSymbol ScalarStorage(TypeSymbol type) => type is EnumTypeSymbol enumeration ? enumeration.UnderlyingType : type;
        private static bool IsScalar(TypeSymbol type) => IsInteger(type) || type == TypeSymbol.Bool || type is EnumTypeSymbol;
        private static HirExpression ConvertScalar(HirExpression value, TypeSymbol type, SourceLocation location, bool checkOverflow = false)
        {
            var source = ScalarStorage(value.Type);
            var target = ScalarStorage(type);
            if (source == target) return value.Type == type ? value : new HirUnary(UnaryOperator.Identity, value, type, location);
            if (source == TypeSymbol.Byte || source == TypeSymbol.Char)
                value = new HirUnary(source == TypeSymbol.Byte ? UnaryOperator.WidenByte : UnaryOperator.WidenChar, value, TypeSymbol.Int, location);
            return target == TypeSymbol.Int ? value.Type == type ? value : new HirUnary(UnaryOperator.Identity, value, type, location)
                : new HirUnary(target == TypeSymbol.Byte ? UnaryOperator.NarrowByte : UnaryOperator.NarrowChar, value, type, location) { IsChecked = checkOverflow };
        }

        private HirExpression BindEnumBinary(HirExpression left, BinaryOperator op, HirExpression right, SyntaxNode context, SourceLocation location)
        {
            // Apply the supported integer constant-zero conversion, excluding char.
            if (op is not (BinaryOperator.Add or BinaryOperator.Subtract) && left.Type is EnumTypeSymbol && EnumOperations.IsZero(right as HirConstant))
                right = ConvertScalar(right, left.Type, right.Location);
            if (op is not (BinaryOperator.Add or BinaryOperator.Subtract) && right.Type is EnumTypeSymbol && EnumOperations.IsZero(left as HirConstant))
                left = ConvertScalar(left, right.Type, left.Location);
            if (left.Type is EnumTypeSymbol intLeft && intLeft.UnderlyingType == TypeSymbol.Int) right = PromoteByte(right);
            if (right.Type is EnumTypeSymbol intRight && intRight.UnderlyingType == TypeSymbol.Int) left = PromoteByte(left);
            TypeSymbol? result = EnumOperations.Result(left.Type, op, right.Type);
            // Underlying byte arithmetic accepts an int constant in range.
            if (result is null && left.Type is EnumTypeSymbol a && a.UnderlyingType == TypeSymbol.Byte && right is HirConstant { Type: var rt, Value: >= 0 and <= 255 } && rt == TypeSymbol.Int)
            {
                right = ConvertScalar(right, TypeSymbol.Byte, right.Location);
                result = EnumOperations.Result(left.Type, op, right.Type);
            }
            if (result is null && right.Type is EnumTypeSymbol b && b.UnderlyingType == TypeSymbol.Byte && left is HirConstant { Type: var lt, Value: >= 0 and <= 255 } && lt == TypeSymbol.Int)
            {
                left = ConvertScalar(left, TypeSymbol.Byte, left.Location);
                result = EnumOperations.Result(left.Type, op, right.Type);
            }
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
            var binary = new HirBinary(ConvertScalar(left, TypeSymbol.Int, location), op,
                ConvertScalar(right, TypeSymbol.Int, location), result == TypeSymbol.Bool ? TypeSymbol.Bool : TypeSymbol.Int, location) { IsChecked = IsChecked(context) };
            return result == TypeSymbol.Bool ? binary : ConvertScalar(binary, result, location, IsChecked(context));
        }
    }
}
