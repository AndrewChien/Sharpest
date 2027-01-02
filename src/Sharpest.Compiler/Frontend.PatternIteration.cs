using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // These are three implicit calls at one source site. Keep their template
    // choices separate from each other and from calls in the source expression.
    private readonly Dictionary<(SyntaxNode Site, string Member), ConstraintCallBinding> patternIterationBindings = [];

    private static bool IsPatternIterationType(TypeSymbol type) =>
        type is NamedTypeSymbol { IsInterface: false } or TypeParameterSymbol;

    private sealed partial class BodyBinder
    {
        private HirStatement BindPatternForEach(CommonForEachStatementSyntax loop, HirExpression source)
        {
            if (!loop.AwaitKeyword.IsKind(SyntaxKind.None)) frontend.Unsupported(loop, "await foreach");
            return BindPatternIteration(loop, loop.Expression, source, current =>
            {
                var location = SourceLocation.At(loop);
                var returnedMode = current is HirCall call ? call.Function.ReturnMode : ParameterMode.Value;
                var reference = (loop as ForEachStatementSyntax)?.Type as RefTypeSyntax;
                var mode = reference is null
                    ? returnedMode != ParameterMode.Value && !current.Type.IsCopy ? ParameterMode.In : ParameterMode.Value
                    : reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
                if (reference is not null && returnedMode == ParameterMode.Value)
                {
                    diagnostics.Report("SHP3017", "ref foreach 需要引用返回的 Current；按值属性不能提供迭代地址。", loop);
                    return new HirEmpty(location);
                }
                if (mode == ParameterMode.Ref && returnedMode == ParameterMode.In)
                {
                    diagnostics.Report("SHP3006", "ref readonly Current 不能用于可写 ref foreach。", loop);
                    return new HirEmpty(location);
                }
                var (variable, body) = loop is ForEachStatementSyntax simple
                    ? BindForEachBody(simple, current.Type, mode)
                    : BindTupleForEachBody((ForEachVariableStatementSyntax)loop, current.Type, mode);
                HirExpression initializer = mode == ParameterMode.Value ? current : new HirBorrowArgument(current, mode, location);
                return new HirBlock([new HirDeclare(variable, initializer, location), body], location);
            });
        }

        private HirStatement BindPatternIteration(SyntaxNode site, ExpressionSyntax expression, HirExpression source,
            Func<HirExpression, HirStatement> bindCurrent)
        {
            var location = SourceLocation.At(site);
            if (source.Type is NamedTypeSymbol { IsInterface: true })
                return Invalid("用户枚举来源不能是动态接口值。");
            var getEnumerator = FindPatternGetEnumerator(source, site, expression, out var extension);
            if (getEnumerator is null) return new HirEmpty(location);
            var enumeratorType = getEnumerator.ReturnType;
            if (getEnumerator.ReturnMode != ParameterMode.Value || !IsPatternIterationType(enumeratorType))
                return Invalid("GetEnumerator 必须按值返回非接口命名枚举器或受约束的枚举器类型参数；借用聚合沿正常来源契约检查。");
            var moveNext = FindPatternMethod(enumeratorType, "MoveNext", site);
            if (moveNext is null) return new HirEmpty(location);
            if (moveNext.HasBorrowedResult || moveNext.ReturnType != TypeSymbol.Bool)
                return Invalid("枚举器 MoveNext 必须按值返回 bool。");
            var statements = new List<HirStatement>();
            // Writable methods must keep using the same source storage.
            if (!IsBorrowPlace(source))
            {
                var temporary = new VariableSymbol(frontend.nextVariable++, "<enumerable>", source.Type, location);
                statements.Add(new HirDeclare(temporary, source, location));
                source = new HirVariable(temporary, location);
            }
            var enumerator = new VariableSymbol(frontend.nextVariable++, "<enumerator>", enumeratorType, location);
            var initial = extension ? BindExtensionEnumerator(getEnumerator, source, site, expression)
                : ReadInstanceProperty(getEnumerator, source, [], expression);
            statements.Add(new HirDeclare(enumerator, initial, location));
            var receiver = new HirVariable(enumerator, location);
            var current = BindPatternCurrent(receiver, site);
            if (current is null) return new HirEmpty(location);
            statements.Add(new HirWhile(ReadInstanceProperty(moveNext, receiver, [], site), bindCurrent(current), location));
            return new HirBlock(statements, location);

            HirStatement Invalid(string message)
            {
                diagnostics.Report("SHP3017", message, site);
                return new HirEmpty(location);
            }
        }

        private HirExpression? BindPatternCurrent(HirExpression receiver, SyntaxNode loop)
        {
            FieldSymbol? property = null;
            if (receiver.Type is NamedTypeSymbol owner)
            {
                if (frontend.IsConcreteGenericFunction(function) && frontend.patternIterationBindings.TryGetValue((loop, "Current"), out var binding))
                {
                    var (required, _) = frontend.ConstraintSignature(binding, ConstraintTypeContext(), loop);
                    property = frontend.FindInterfaceAutoProperty(owner, required);
                }
                else if (frontend.TypeMembers(owner).OfType<PropertyDeclarationSyntax>().Any(syntax =>
                    syntax.Identifier.ValueText == "Current" && syntax.Modifiers.Any(SyntaxKind.PublicKeyword)))
                    property = owner.Fields.FirstOrDefault(field => field.Name == "Current" && field.IsAutoProperty);
            }
            if (property is not null)
            {
                if (!property.Type.IsCopy)
                {
                    diagnostics.Report("SHP3017", "Current 自动属性不能按值移出拥有字段；请用 getter 显式创建新的拥有结果。", loop);
                    return null;
                }
                return ReadField(receiver, property, SourceLocation.At(loop));
            }
            var getter = FindPatternMethod(receiver.Type, "Current", loop, getter: true);
            if (getter is null) return null;
            if (getter.ReturnType == TypeSymbol.Void || getter.ReturnType.IsBorrowedValue && getter.ReturnMode != ParameterMode.Value)
            {
                diagnostics.Report("SHP3017", "枚举器 Current 必须返回值或元素引用；借用视图与聚合句柄只支持按值返回。", loop);
                return null;
            }
            return ReadInstanceProperty(getter, receiver, [], loop);
        }

        private FunctionSymbol? FindPatternMethod(TypeSymbol owner, string name, SyntaxNode loop, bool getter = false, bool reportMissing = true)
        {
            if (frontend.IsConcreteGenericFunction(function) && owner is NamedTypeSymbol implementation &&
                frontend.patternIterationBindings.TryGetValue((loop, name), out var binding))
                return frontend.ResolveConstraintImplementation(implementation, binding, ConstraintTypeContext(), loop);
            var target = owner switch
            {
                TypeParameterSymbol parameter => frontend.ResolveConstraintMethod(parameter, name, loop, getter),
                NamedTypeSymbol named => (getter ? frontend.instanceProperties : frontend.functions).GetValueOrDefault(Join(named.FullName, name)),
                _ => null
            };
            var candidates = target is null ? [] : (frontend.MethodOverloads(target) ?? [target])
                .Where(method => method.Receiver is not null && method.Parameters.Count == 1 &&
                    !frontend.genericMethods.ContainsKey(method) && (frontend.constraintDeclarations.ContainsKey(method) ||
                        (getter ? frontend.propertyDeclarations.Any(item => item.Symbol.Location == method.Location && item.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword))
                            : frontend.declarations.Any(item => item.Symbol.Location == method.Location && item.Syntax.Modifiers.Any(SyntaxKind.PublicKeyword))))).ToArray();
            if (candidates.Length == 0 && !reportMissing) return null;
            if (candidates.Length != 1)
            {
                diagnostics.Report("SHP3017", getter ? $"枚举器需要唯一的 public 可读实例属性 {owner}.{name}；字段不能替代该属性。"
                    : $"枚举模式需要唯一的 public 无显式参数、非泛型实例方法 {owner}.{name}。", loop);
                return null;
            }
            var selected = candidates[0];
            if (frontend.IsOpenFunction(function) && frontend.constraintDeclarations.TryGetValue(selected, out var contract))
                frontend.patternIterationBindings.TryAdd((loop, name), new(contract, ConstraintTypeContext()));
            return selected;
        }
    }
}
