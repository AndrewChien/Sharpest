using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private enum CoalesceConversion { RightToValue, RightToNullable, ValueToRight, NullableToRight }
    private readonly Dictionary<SyntaxNode, CoalesceConversion> coalesceBindings = [];

    private TypeSymbol BindNullableType(NullableTypeSyntax syntax, string container)
    {
        var value = BindType(syntax.ElementType, false, container);
        if (value.IsBorrowedValue || value is VariantTypeSymbol { IsNullable: true })
            diagnostics.Report("SHP3029", "可空值不能存储借用视图或直接嵌套可空类型。", syntax);
        return VariantOf(value, null, nullable: true);
    }

    private sealed partial class BodyBinder
    {
        private HirExpression? conditionalReceiver;

        private static SimpleNameSyntax? CalledMember(InvocationExpressionSyntax syntax) => syntax.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name,
            MemberBindingExpressionSyntax member => member.Name,
            _ => null
        };

        private HirExpression BindConditionalAccess(ConditionalAccessExpressionSyntax syntax)
        {
            var input = BindExpression(syntax.Expression);
            if (syntax.WhenNotNull is AssignmentExpressionSyntax or PostfixUnaryExpressionSyntax or PrefixUnaryExpressionSyntax)
            {
                diagnostics.Report("SHP3029", "条件赋值与条件增减尚未定义；请使用显式非空分支。", syntax.WhenNotNull);
                return input;
            }
            var nullable = input.Type as VariantTypeSymbol;
            if (nullable is not { IsNullable: true })
            {
                if (input.Type is not (NamedTypeSymbol { IsStruct: false } or ArrayTypeSymbol or ListTypeSymbol or StringTypeSymbol or
                    TypeParameterSymbol { Constraint: TypeParameterConstraint.Class }))
                    diagnostics.Report("SHP3029", "条件访问需要 T? 或非空引用形态的拥有值。", syntax.Expression);
                nullable = null;
            }
            var payload = nullable?.ValueType ?? input.Type;
            var location = SourceLocation.At(syntax);
            var receiver = new VariableSymbol(frontend.nextVariable++, "<conditional>", payload, location,
                payload.IsCopy ? ParameterMode.Value : IsReadOnlyPlace(input) ? ParameterMode.In : ParameterMode.Ref);
            var previous = conditionalReceiver;
            HirExpression access;
            conditionalReceiver = new HirVariable(receiver, location);
            try { access = BindExpression(syntax.WhenNotNull); }
            finally { conditionalReceiver = previous; }
            if (access is HirCall { Function.IsErasedPartial: true }) return access;
            // Direct resource disposal consumes the whole optional owner, including its empty state.
            if (access is HirDispose { Value: HirVariable disposed } && disposed.Variable == receiver)
                return BindDispose(input, syntax);
            if (access.Type.IsBorrowedValue)
            {
                diagnostics.Report("SHP3029", "条件访问结果不能存储借用视图；请在非空分支中完成观察或调用。", syntax.WhenNotNull);
                return input;
            }
            var result = access.Type == TypeSymbol.Void || access.Type is VariantTypeSymbol { IsNullable: true }
                ? access.Type : frontend.VariantOf(access.Type, null, nullable: true);
            return new HirConditionalAccess(input, receiver, access, result, location);
        }

        private static bool IsConditionalInvocation(ExpressionSyntax syntax) => syntax switch
        {
            ConditionalAccessExpressionSyntax access => IsConditionalInvocation(access.WhenNotNull),
            InvocationExpressionSyntax => true,
            _ => false
        };

        private static bool IsNull(ExpressionSyntax syntax) => syntax is ParenthesizedExpressionSyntax parentheses
            ? IsNull(parentheses.Expression) : syntax.IsKind(SyntaxKind.NullLiteralExpression);

        private HirExpression BindNull(TypeSymbol? expected, SyntaxNode syntax)
        {
            if (expected is VariantTypeSymbol { IsNullable: true } nullable)
                return new HirVariant(nullable, 0, null, SourceLocation.At(syntax));
            diagnostics.Report("SHP3029", "null 需要显式的 T? 上下文；普通拥有值保持非空。", syntax);
            return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
        }

        private HirExpression LiftNullable(HirExpression value, VariantTypeSymbol target, SyntaxNode syntax)
        {
            var payload = value;
            if (value.Type is NamedTypeSymbol { IsTuple: true } && target.ValueType is NamedTypeSymbol { IsTuple: true } tuple &&
                value.Type != tuple && syntax is ExpressionSyntax tupleSyntax)
                payload = ConvertTuple(value, tuple, tupleSyntax);
            if (value.Type != target.ValueType && (NumericTypes.Implicit(value.Type, target.ValueType) ||
                syntax is ExpressionSyntax expression && Constant(expression) is { } constant &&
                NumericTypes.ConstantConversion(constant, target.ValueType)))
                payload = ConvertScalar(payload, target.ValueType, payload.Location);
            if (target.ValueType is EnumTypeSymbol && syntax is ExpressionSyntax number && EnumOperations.IsZero(Constant(number)))
                payload = ConvertScalar(payload, target.ValueType, payload.Location);
            RequireType(payload, target.ValueType, syntax);
            return new HirVariant(target, 1, payload, value.Location);
        }

        private HirExpression BindNullableConstruction(VariantTypeSymbol type, ArgumentListSyntax? arguments,
            InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            var supplied = arguments?.Arguments ?? default;
            if (initializer is not null || supplied.Count > 1 || supplied.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                diagnostics.Report("SHP3029", "可空构造仅支持零个或一个按值实参，不支持初始化器。", syntax);
            if (supplied.Count == 0) return new HirVariant(type, 0, null, SourceLocation.At(syntax));
            var payload = BindExpression(supplied[0].Expression, type.ValueType);
            RequireType(payload, type.ValueType, supplied[0]);
            return new HirVariant(type, 1, payload, SourceLocation.At(syntax));
        }

        private static bool IsNullableDefaultReceiver(TypeSymbol type) =>
            type is VariantTypeSymbol { IsNullable: true } nullable && ConversionValueType(nullable.ValueType);

        private HirExpression? BindNullableDefaultCall(InvocationExpressionSyntax syntax, HirExpression? receiver)
        {
            if (receiver is null || !IsNullableDefaultReceiver(receiver.Type) ||
                CalledMember(syntax)?.Identifier.ValueText != "GetValueOrDefault") return null;
            var args = syntax.ArgumentList.Arguments;
            if (CalledMember(syntax) is not IdentifierNameSyntax || args.Count > 1 ||
                args.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None) ||
                    argument.NameColon is { Name.Identifier.ValueText: not "defaultValue" }))
            {
                diagnostics.Report("SHP3029", "GetValueOrDefault 仅支持零个实参，或一个按值 defaultValue 实参。", syntax);
                return receiver;
            }
            var payload = ((VariantTypeSymbol)receiver.Type).ValueType;
            var fallback = args.Count == 0 ? BindDefault(payload, syntax) : BindExpression(args[0].Expression, payload);
            RequireType(fallback, payload, syntax);
            return new HirNullableDefault(receiver, fallback, SourceLocation.At(syntax));
        }

        private HirExpression BindNullableMember(HirExpression value, VariantTypeSymbol type, SimpleNameSyntax memberName, SyntaxNode syntax)
        {
            if (memberName is IdentifierNameSyntax { Identifier.ValueText: "HasValue" })
                return new HirVariantTest(value, 1, value.Location);
            if (memberName is IdentifierNameSyntax { Identifier.ValueText: "Value" })
            {
                if (!type.ValueType.IsCopy)
                    diagnostics.Report("SHP3029", "拥有型可空值的 Value 不能隐式复制或消费；请显式转换为负载类型或使用消费式匹配。", syntax);
                return new HirVariantUnwrap(value, 1, value.Location);
            }
            diagnostics.Report("SHP3029", "当前可空属性为 HasValue 和 Copy 负载的 Value。", syntax);
            return value;
        }

        private HirExpression BindNullComparison(BinaryExpressionSyntax syntax)
        {
            if (IsNull(syntax.Left) && IsNull(syntax.Right))
                return new HirConstant(syntax.IsKind(SyntaxKind.EqualsExpression) ? 1 : 0, TypeSymbol.Bool, SourceLocation.At(syntax));
            var value = BindExpression(IsNull(syntax.Left) ? syntax.Right : syntax.Left);
            var nullable = value.Type as VariantTypeSymbol;
            if (nullable is not { IsNullable: true } && ConversionValueType(value.Type))
                nullable = frontend.VariantOf(value.Type, null, nullable: true);
            if (nullable is { IsNullable: true })
            {
                var empty = BindNull(nullable, IsNull(syntax.Left) ? syntax.Left : syntax.Right);
                if (BindUserOperator(syntax.OperatorToken.Kind(), IsNull(syntax.Left) ? [empty, value] : [value, empty], syntax) is { } userOperator)
                    return userOperator;
            }
            if (value.Type is not VariantTypeSymbol { IsNullable: true })
                diagnostics.Report("SHP3029", "null 比较需要 T?，不适用于普通拥有值或 Option。", syntax);
            return new HirVariantTest(value, syntax.IsKind(SyntaxKind.EqualsExpression) ? 0 : 1, SourceLocation.At(syntax));
        }

        private HirExpression BindUnary(HirExpression operand, UnaryOperator op, SyntaxNode syntax)
        {
            var location = SourceLocation.At(syntax);
            var token = op switch
            {
                UnaryOperator.Identity => SyntaxKind.PlusToken, UnaryOperator.Negate => SyntaxKind.MinusToken,
                UnaryOperator.Not => SyntaxKind.ExclamationToken, UnaryOperator.Complement => SyntaxKind.TildeToken,
                _ => SyntaxKind.None
            };
            if (BindUserOperator(token, [operand], syntax) is { } userOperator) return userOperator;
            if (operand.Type is VariantTypeSymbol { IsNullable: true } type)
            {
                if (!IsScalar(type.ValueType) && !IsNumeric(type.ValueType))
                {
                    diagnostics.Report("SHP1004", "提升的一元运算需要当前支持的标量负载。", syntax);
                    return operand;
                }
                var snapshot = new VariableSymbol(frontend.nextVariable++, "<lifted>", operand.Type, location);
                var value = new HirVariable(snapshot, location);
                var operation = BindUnary(new HirVariantUnwrap(value, 1, location), op, syntax);
                var result = frontend.VariantOf(operation.Type, null, nullable: true);
                return new HirLiftedOperation([new(snapshot, operand, location)],
                    new HirConditional(new HirVariantTest(value, 1, location),
                        new HirVariant(result, 1, operation, location), new HirVariant(result, 0, null, location), location), location);
            }
            if (operand.Type is EnumTypeSymbol enumeration && op == UnaryOperator.Complement)
            {
                var storage = IntegerTypes.IsNarrow(enumeration.UnderlyingType) ? TypeSymbol.Int : enumeration.UnderlyingType;
                return ConvertScalar(new HirUnary(op, ConvertScalar(operand, storage, location), storage, location), operand.Type, location);
            }
            if (NumericTypes.IsFloating(operand.Type) && op is UnaryOperator.Identity or UnaryOperator.Negate)
                return new HirUnary(op, operand, operand.Type, location);
            var required = op == UnaryOperator.Not ? TypeSymbol.Bool : IntegerTypes.IsNative(operand.Type) ? operand.Type : operand.Type == TypeSymbol.ULong ? TypeSymbol.ULong
                : operand.Type == TypeSymbol.Long || operand.Type == TypeSymbol.UInt && op == UnaryOperator.Negate ? TypeSymbol.Long
                : operand.Type == TypeSymbol.UInt ? TypeSymbol.UInt : TypeSymbol.Int;
            if (syntax is PrefixUnaryExpressionSyntax unarySyntax)
            {
                if (!IsScalar(operand.Type) && op != UnaryOperator.Not &&
                    !HasConstructorArgumentConversion(operand.Type, TypeSymbol.Int, unarySyntax.Operand))
                {
                    if (HasConstructorArgumentConversion(operand.Type, TypeSymbol.UInt, unarySyntax.Operand))
                        required = op == UnaryOperator.Negate ? TypeSymbol.Long : TypeSymbol.UInt;
                    else if (HasConstructorArgumentConversion(operand.Type, TypeSymbol.Long, unarySyntax.Operand)) required = TypeSymbol.Long;
                    else if (HasConstructorArgumentConversion(operand.Type, TypeSymbol.ULong, unarySyntax.Operand)) required = TypeSymbol.ULong;
                    else if (HasConstructorArgumentConversion(operand.Type, TypeSymbol.Float, unarySyntax.Operand)) required = TypeSymbol.Float;
                    else if (HasConstructorArgumentConversion(operand.Type, TypeSymbol.Double, unarySyntax.Operand)) required = TypeSymbol.Double;
                }
                operand = ConvertExpression(operand, unarySyntax.Operand, required);
            }
            if (NumericTypes.IsFloating(required) && op is not (UnaryOperator.Identity or UnaryOperator.Negate))
            {
                diagnostics.Report("SHP1004", "浮点类型不支持按位取反或逻辑取反。", syntax);
                return operand;
            }
            if ((required == TypeSymbol.ULong || required == TypeSymbol.NUInt) && op == UnaryOperator.Negate)
            {
                diagnostics.Report("SHP1004", $"{required} 不支持内建一元负号；请显式选择可表示的有符号值。", syntax);
                return operand;
            }
            if (required == TypeSymbol.Int) operand = PromoteByte(operand);
            RequireType(operand, required, syntax);
            if (op == UnaryOperator.Negate && !NumericTypes.IsFloating(required)) CheckConstantArithmetic(syntax);
            return new HirUnary(op, operand, required, location) { IsChecked = !NumericTypes.IsFloating(required) && IsChecked(syntax) };
        }

        private HirExpression BindLiftedBinary(HirExpression left, SyntaxKind token, HirExpression right,
            BinaryOperator op, SyntaxNode syntax, SourceLocation location, string conversionPath)
        {
            static TypeSymbol Payload(TypeSymbol type) => type is VariantTypeSymbol { IsNullable: true } nullable ? nullable.ValueType : type;
            if ((!IsScalar(Payload(left.Type)) && !IsNumeric(Payload(left.Type))) || (!IsScalar(Payload(right.Type)) && !IsNumeric(Payload(right.Type))) || op is BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr)
            {
                diagnostics.Report("SHP1004", "提升运算需要当前支持的标量负载；bool? 不支持 && 或 ||。", syntax);
                return left;
            }
            var snapshots = new List<HirDeclare>();
            (HirExpression Present, HirExpression Value) Snapshot(HirExpression input)
            {
                var variable = new VariableSymbol(frontend.nextVariable++, "<lifted>", input.Type, location);
                snapshots.Add(new(variable, input, location));
                var value = new HirVariable(variable, location);
                return input.Type is VariantTypeSymbol { IsNullable: true }
                    ? (new HirVariantTest(value, 1, location), new HirVariantUnwrap(value, 1, location))
                    : (new HirConstant(1, TypeSymbol.Bool, location), input is HirConstant ? input : value);
            }
            // Both inputs are saved before any tag test, including for bool? & and |.
            var first = Snapshot(left);
            var second = Snapshot(right);
            var operation = BindBinary(first.Value, token, second.Value, syntax, location, conversionPath);
            HirExpression Both() => new HirBinary(first.Present, BinaryOperator.LogicalAnd, second.Present, TypeSymbol.Bool, location);
            HirExpression result;
            if (op is BinaryOperator.Equal or BinaryOperator.NotEqual)
                result = new HirConditional(Both(), operation,
                    new HirBinary(first.Present, op, second.Present, TypeSymbol.Bool, location), location);
            else if (op is BinaryOperator.Less or BinaryOperator.LessOrEqual or BinaryOperator.Greater or BinaryOperator.GreaterOrEqual)
                result = new HirBinary(Both(), BinaryOperator.LogicalAnd, operation, TypeSymbol.Bool, location);
            else
            {
                var type = frontend.VariantOf(operation.Type, null, nullable: true);
                HirExpression missing = new HirVariant(type, 0, null, location);
                if (operation.Type == TypeSymbol.Bool && op is BinaryOperator.BitAnd or BinaryOperator.BitOr)
                {
                    var decisive = new HirConstant(op == BinaryOperator.BitOr ? 1 : 0, TypeSymbol.Bool, location);
                    HirExpression Decides((HirExpression Present, HirExpression Value) input) => new HirBinary(input.Present,
                        BinaryOperator.LogicalAnd, new HirBinary(input.Value, BinaryOperator.Equal, decisive, TypeSymbol.Bool, location), TypeSymbol.Bool, location);
                    var decided = new HirBinary(Decides(first), BinaryOperator.LogicalOr, Decides(second), TypeSymbol.Bool, location);
                    missing = new HirConditional(decided, new HirVariant(type, 1, decisive, location), missing, location);
                }
                result = new HirConditional(Both(), new HirVariant(type, 1, operation, location), missing, location);
            }
            return new HirLiftedOperation(snapshots, result, location);
        }

        private HirExpression BindNullableCompound(HirExpression target, VariantTypeSymbol type, SyntaxKind token,
            AssignmentExpressionSyntax syntax)
        {
            var location = SourceLocation.At(syntax);
            var previous = new VariableSymbol(frontend.nextVariable++, "<previous>", type, location);
            var rightSyntax = syntax.Right;
            while (rightSyntax is ParenthesizedExpressionSyntax parentheses) rightSyntax = parentheses.Expression;
            if (rightSyntax.IsKind(SyntaxKind.DefaultLiteralExpression))
            {
                diagnostics.Report("SHP1004", "复合赋值右侧的 default 必须显式指定类型。", syntax.Right);
                return target;
            }
            TypeSymbol? rightType = null;
            if (IsNull(rightSyntax))
                rightType = type.ValueType is EnumTypeSymbol enumeration && token == SyntaxKind.PlusToken
                    ? frontend.VariantOf(enumeration.UnderlyingType, null, nullable: true) : type;
            var right = BindExpression(syntax.Right, rightType);
            if (BindUserCompound(target, token, right, syntax) is { } userCompound) return userCompound;
            if (!IsScalar(type.ValueType) && !IsNumeric(type.ValueType))
            {
                diagnostics.Report("SHP1004", "可空复合赋值需要当前支持的标量负载或适用的用户运算符。", syntax);
                return target;
            }
            var value = BindBinary(new HirVariable(previous, location), token, right, syntax, location);
            if (value.Type != type && token is not (SyntaxKind.LessThanLessThanToken or SyntaxKind.GreaterThanGreaterThanToken or SyntaxKind.GreaterThanGreaterThanGreaterThanToken))
            {
                // A predefined narrowing compound assignment also requires an
                // implicit RHS-to-target conversion (shifts are the exception).
                var converted = ConvertExpression(right, syntax.Right, type);
                RequireType(converted, type, syntax.Right);
            }
            value = ConvertNullableUpdate(value, type, syntax);
            return new HirNullableUpdate(target, previous, value, false, location);
        }

        private HirExpression BindNullableIncrement(HirExpression target, VariantTypeSymbol type, int delta,
            bool postfix, ExpressionSyntax syntax)
        {
            if (!IsNumeric(type.ValueType) && type.ValueType is not EnumTypeSymbol)
            {
                diagnostics.Report("SHP1004", "可空增减需要已支持的整数或枚举负载。", syntax);
                return target;
            }
            var location = SourceLocation.At(syntax);
            var previous = new VariableSymbol(frontend.nextVariable++, "<previous>", type, location);
            var value = BindBinary(new HirVariable(previous, location), delta > 0 ? SyntaxKind.PlusToken : SyntaxKind.MinusToken,
                new HirConstant(1, TypeSymbol.Int, location), syntax, location);
            return new HirNullableUpdate(target, previous, ConvertNullableUpdate(value, type, syntax), postfix, location);
        }

        private HirExpression ConvertNullableUpdate(HirExpression value, VariantTypeSymbol target, SyntaxNode syntax)
        {
            if (value.Type == target) return value;
            if (value.Type is not VariantTypeSymbol { IsNullable: true } source ||
                (!IsNumeric(source.ValueType) && source.ValueType is not EnumTypeSymbol) ||
                (!IsNumeric(target.ValueType) && target.ValueType is not EnumTypeSymbol))
            {
                RequireType(value, target, syntax);
                return value;
            }
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<narrow>", value.Type, location);
            var input = new HirVariable(snapshot, location);
            return new HirLiftedOperation([new(snapshot, value, location)],
                new HirConditional(new HirVariantTest(input, 1, location), new HirVariant(target, 1,
                    ConvertScalar(new HirVariantUnwrap(input, 1, location), target.ValueType, location, IsChecked(syntax)), location),
                    new HirVariant(target, 0, null, location), location), location);
        }

        private HirExpression BindCoalesceAssignment(AssignmentExpressionSyntax syntax)
        {
            var target = BindPlace(syntax.Left);
            if (target is HirPropertyTarget property && target.Type is VariantTypeSymbol { IsNullable: true })
                return BindPropertyUpdate(property, syntax, local => BindCoalesceAssignmentTarget(syntax, local), onlyWhenNull: true);
            return BindCoalesceAssignmentTarget(syntax, target);
        }

        private HirExpression BindCoalesceAssignmentTarget(AssignmentExpressionSyntax syntax, HirExpression target)
        {
            if (target.Type is not VariantTypeSymbol { IsNullable: true } type)
            {
                diagnostics.Report("SHP3029", "??= 左侧需要可写的 T? 位置。", syntax.Left);
                return target;
            }
            var value = BindExpression(syntax.Right, IsNull(syntax.Right) ? type : type.ValueType);
            var resultType = value.Type == type ? type : type.ValueType;
            RequireType(value, resultType, syntax.Right);
            if (value.Type != type) value = LiftNullable(value, type, syntax.Right);
            return new HirCoalesceAssign(target, value, resultType, SourceLocation.At(syntax));
        }

        private HirExpression BindCoalesce(BinaryExpressionSyntax syntax)
        {
            var source = BindExpression(syntax.Left);
            if (source.Type is not VariantTypeSymbol { IsNullable: true } type)
            {
                diagnostics.Report("SHP3029", "?? 左侧需要 T?。", syntax.Left);
                return source;
            }
            var tupleElements = new Dictionary<ExpressionSyntax, HirExpression>();
            var rightTuple = WithoutParentheses(syntax.Right) as TupleExpressionSyntax;
            var contextual = NeedsConstructorArgumentTarget(WithoutParentheses(syntax.Right), false, [type.ValueType, type]);
            var fallback = rightTuple is not null ? BindRightTuple(rightTuple, type.ValueType)
                : BindExpression(syntax.Right, IsNull(syntax.Right) ? type : contextual ? type.ValueType : null);
            if (!frontend.coalesceBindings.TryGetValue(syntax, out var conversion))
            {
                if (RightConvertsTo(type.ValueType)) conversion = CoalesceConversion.RightToValue;
                else if (RightConvertsTo(type)) conversion = CoalesceConversion.RightToNullable;
                else if (HasConstructorArgumentConversion(type.ValueType, fallback.Type, null)) conversion = CoalesceConversion.ValueToRight;
                else if (HasConstructorArgumentConversion(type, fallback.Type, null)) conversion = CoalesceConversion.NullableToRight;
                else
                {
                    diagnostics.Report("SHP1004", $"?? 不适用于 {type} 与 {fallback.Type}。", syntax);
                    return source;
                }
                if (frontend.IsOpenFunction(function)) frontend.coalesceBindings.TryAdd(syntax, conversion);
            }
            var resultType = conversion == CoalesceConversion.RightToValue ? type.ValueType
                : conversion == CoalesceConversion.RightToNullable ? type : fallback.Type;
            if (conversion is CoalesceConversion.RightToValue or CoalesceConversion.RightToNullable)
                fallback = rightTuple is not null && ConstructorTupleTarget(resultType) is not null
                    ? BindConstructorTupleExpression(syntax.Right, resultType, tupleElements)
                    : ConvertExpression(fallback, syntax.Right, resultType, "/coalesce/right");
            RequireType(fallback, resultType, syntax.Right);
            // The variant switch saves the source once and evaluates only the selected arm and its conversion.
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<coalesce>", type, location);
            var payload = new VariableSymbol(frontend.nextVariable++, "<value>", type.ValueType, location);
            var guard = type.ValueType.IsCopy ? null : new VariableSymbol(frontend.nextVariable++, "<value>", type.ValueType, location, ParameterMode.In);
            HirExpression selected = new HirVariable(payload, location);
            if (conversion is CoalesceConversion.RightToNullable or CoalesceConversion.NullableToRight)
                selected = new HirVariant(type, 1, selected, location);
            if (conversion is CoalesceConversion.ValueToRight or CoalesceConversion.NullableToRight)
                selected = ConvertExpression(selected, syntax.Left, resultType, "/coalesce/left");
            RequireType(selected, resultType, syntax.Left);
            return new HirVariantSwitch(source, snapshot,
                [new([new(1, [ScalarDomain(type.ValueType)])], [new(payload, guard, 1)], null, selected),
                 new([new(0, [new(0, 0)])], [], null, fallback)], resultType, location);

            bool RightConvertsTo(TypeSymbol target) => rightTuple is not null && ConstructorTupleTarget(target) is not null
                ? HasConstructorTupleConversion(rightTuple, target, tupleElements)
                : HasConstructorArgumentConversion(fallback.Type, target, syntax.Right);

            HirExpression BindRightTuple(ExpressionSyntax expression, TypeSymbol? hint)
            {
                if (WithoutParentheses(expression) is TupleExpressionSyntax tuple)
                {
                    var target = hint is null ? null : ConstructorTupleTarget(hint);
                    var index = 0;
                    return BindTupleLiteral(tuple, null, (element, _) =>
                        BindRightTuple(element, target is not null && index < target.Fields.Count ? target.Fields[index++].Type : null));
                }
                var expected = hint is not null && NeedsConstructorArgumentTarget(WithoutParentheses(expression), false, [hint]) ? hint : null;
                var input = BindExpression(expression, expected);
                tupleElements.Add(expression, input);
                return input;
            }
        }
    }
}
