using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindPositionalIsPattern(IsPatternExpressionSyntax syntax, HirExpression input)
        {
            if (syntax.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any()) CheckIsCaptureScope(syntax);
            return BindPositionalPattern(syntax.Pattern, input, allowLeadingNotCaptures: true);
        }

        private HirExpression BindPositionalPattern(PatternSyntax syntax, HirExpression input, bool allowLeadingNotCaptures = false)
        {
            var pattern = syntax;
            var negated = false;
            while (allowLeadingNotCaptures)
            {
                if (pattern is ParenthesizedPatternSyntax parentheses) pattern = parentheses.Pattern;
                else if (pattern is UnaryPatternSyntax unary && unary.IsKind(SyntaxKind.NotPattern))
                {
                    negated = !negated;
                    pattern = unary.Pattern;
                }
                else break;
            }
            var staging = new List<HirDeclare>();
            var bindings = new List<HirPatternBinding>();
            var location = SourceLocation.At(syntax);
            // Only ordinary value locals/parameters are direct Copy receivers.
            // Fields, elements and ref locations are evaluated as input values.
            var savedInput = Save(input, preserveReceiver: input is HirVariable { Variable.Mode: ParameterMode.Value } &&
                input.Type is not NamedTypeSymbol { IsTuple: true });
            var test = Pattern(new HirVariable(savedInput.Variable, location), pattern, true);
            HirExpression result = new HirPatternQuery([.. staging, savedInput], test, bindings, location);
            return negated ? Not(result) : result;

            HirExpression True() => new HirConstant(1, TypeSymbol.Bool, location);
            HirExpression False() => new HirConstant(0, TypeSymbol.Bool, location);
            HirExpression Not(HirExpression value) => new HirUnary(UnaryOperator.Not, value, TypeSymbol.Bool, location);
            HirExpression Combine(HirExpression left, HirExpression right, bool and = true) =>
                new HirBinary(left, and ? BinaryOperator.LogicalAnd : BinaryOperator.LogicalOr, right, TypeSymbol.Bool, location);

            VariableSymbol Stage(VariableSymbol variable)
            {
                if (!variable.Type.IsCopy || variable.Type.IsBorrowedValue)
                    diagnostics.Report("SHP3029", "位置查询只允许捕获独立的 Copy 值；拥有值与借用视图不能隐式转交。", syntax);
                var temporary = new VariableSymbol(frontend.nextVariable++, "<capture>", variable.Type, variable.Location);
                staging.Add(new(temporary, null, variable.Location));
                bindings.Add(new(variable, new HirVariable(temporary, variable.Location)));
                outputLocals.Add(variable);
                return temporary;
            }

            VariableSymbol? Capture(VariableDesignationSyntax? designation, TypeSymbol type, bool allowBinding)
            {
                if (designation is null or DiscardDesignationSyntax) return null;
                if (designation is not SingleVariableDesignationSyntax name)
                {
                    diagnostics.Report("SHP3052", "位置模式捕获需要单个变量名。", designation);
                    return null;
                }
                if (!allowBinding) diagnostics.Report("SHP3020", "内部 not/or 模式中不能声明变量。", name);
                var identifier = name.Identifier.ValueText;
                if (scope.Lookup(identifier) is not null || scope.Descendants.Contains(identifier))
                    diagnostics.Report("SHP1003", $"模式变量 {identifier} 与已有声明空间冲突。", name);
                var variable = new VariableSymbol(frontend.nextVariable++, identifier, type, SourceLocation.At(name));
                scope.Locals.TryAdd(identifier, variable);
                return Stage(variable);
            }

            HirDeclare Save(HirExpression value, bool preserveReceiver = false)
            {
                var mode = ParameterMode.Value;
                if (!value.Type.IsCopy) mode = IsReadOnlyPlace(value) || IsIterationStorage(value) ? ParameterMode.In : ParameterMode.Ref;
                else if (preserveReceiver && value is HirVariable && !IsReadOnlyPlace(value) && !IsIterationStorage(value)) mode = ParameterMode.Ref;
                var variable = new VariableSymbol(frontend.nextVariable++, "<query>", value.Type, value.Location, mode);
                return new(variable, mode == ParameterMode.Value ? value : new HirBorrowArgument(value, mode, value.Location), value.Location);
            }

            HirExpression Pattern(HirExpression value, PatternSyntax shape, bool allowBinding)
            {
                if (IsScalar(value.Type))
                {
                    var captures = new List<VariableSymbol>();
                    var matches = BindScalarPattern(shape, value.Type, captures, allowBinding);
                    return new HirIsPattern(value, matches, captures.Select(Stage).ToArray(),
                        ScalarPatterns.Except([ScalarDomain(value.Type)], matches).Count == 0, location);
                }
                if (value.Type is VariantTypeSymbol variant && !shape.DescendantNodesAndSelf().OfType<RecursivePatternSyntax>()
                    .Any(item => item.PositionalPatternClause is not null))
                {
                    var captures = new List<VariantPatternBinding>();
                    var cases = BindVariantPattern(shape, variant, captures, allowOwnedCaptures: false);
                    if (!allowBinding && captures.Count != 0) diagnostics.Report("SHP3020", "内部 not/or 模式中不能声明变量。", shape);
                    return new HirVariantIsPattern(value, cases, captures.Select(item => item with { Variable = Stage(item.Variable) }).ToArray(), location);
                }
                if (value.Type == TypeSymbol.String)
                {
                    var text = BindStringDiscriminant(value, shape.DescendantNodesAndSelf().OfType<ConstantPatternSyntax>()
                        .Select(item => item.Expression), out var labels);
                    ScalarPatternRange[] domain = [new(0, text.Values.Count)];
                    return PatternTest(text, BindStringPattern(shape, labels, domain), domain, location);
                }
                switch (shape)
                {
                    case ParenthesizedPatternSyntax parentheses: return Pattern(value, parentheses.Pattern, allowBinding);
                    case UnaryPatternSyntax unary when unary.IsKind(SyntaxKind.NotPattern): return Not(Pattern(value, unary.Pattern, false));
                    case BinaryPatternSyntax binary:
                        var and = binary.IsKind(SyntaxKind.AndPattern);
                        return Combine(Pattern(value, binary.Left, allowBinding && and), Pattern(value, binary.Right, allowBinding && and), and);
                    case RecursivePatternSyntax recursive:
                    {
                        var saved = Save(value, preserveReceiver: value.Type is not NamedTypeSymbol { IsTuple: true });
                        var source = new HirVariable(saved.Variable, location);
                        if (value.Type is VariantTypeSymbol { IsNullable: true })
                            return new HirPatternQuery([saved], Combine(new HirVariantTest(source, 1, location),
                                Pattern(new HirVariantPeek(source, 1, location), shape, allowBinding)), [], location);
                        if (recursive.Type is not null) RequirePatternType(recursive.Type, value.Type);
                        if (recursive.PropertyPatternClause is { Subpatterns.Count: > 0 })
                            diagnostics.Report("SHP3052", "位置查询中的用户属性子模式尚未开放。", recursive.PropertyPatternClause);
                        var locals = new List<HirDeclare> { saved };
                        HirExpression parts = source;
                        var tests = new List<HirExpression>();
                        if (recursive.PositionalPatternClause is { } positional)
                        {
                            string[]? names = null;
                            if (value.Type is not NamedTypeSymbol { IsTuple: true })
                            {
                                if (BindDeconstructionCall(source, positional.Subpatterns.Count, recursive, query: true) is not HirDeconstruction expanded)
                                    return False();
                                names = expanded.Call.Function.Parameters.Skip(1).Select(parameter => parameter.Name).ToArray();
                                var output = new VariableSymbol(frontend.nextVariable++, "<parts>", expanded.Type, location);
                                locals.Add(new(output, expanded, location));
                                parts = new HirVariable(output, location);
                            }
                            if (parts.Type is not NamedTypeSymbol { IsTuple: true } tuple || tuple.Fields.Count != positional.Subpatterns.Count)
                            {
                                diagnostics.Report("SHP3052", "位置模式需要数量匹配的元组或 Deconstruct 输出。", positional);
                                return False();
                            }
                            for (var i = 0; i < tuple.Fields.Count; i++)
                            {
                                var item = positional.Subpatterns[i];
                                if (item.NameColon is { } name && name.Name.Identifier.ValueText !=
                                    (names?[i] ?? tuple.TupleNames![i] ?? tuple.Fields[i].Name))
                                    diagnostics.Report("SHP3052", "位置名称必须与对应元组成员或 Deconstruct 输出参数相同。", name);
                                tests.Add(Pattern(new HirField(parts, tuple.Fields[i], location), item.Pattern, allowBinding));
                            }
                        }
                        var capture = Capture(recursive.Designation, value.Type, allowBinding);
                        return new HirPatternQuery(locals, tests.Aggregate(True(), (left, right) => Combine(left, right)),
                            capture is null ? [] : [new(capture, source)], location);
                    }
                    case DiscardPatternSyntax: return new HirPatternQuery([Save(value)], True(), [], location);
                    case VarPatternSyntax capture: return CaptureValue(capture.Designation);
                    case DeclarationPatternSyntax declaration:
                        RequirePatternType(declaration.Type, value.Type);
                        return CaptureValue(declaration.Designation);
                    case TypePatternSyntax typed:
                        RequirePatternType(typed.Type, value.Type);
                        return new HirPatternQuery([Save(value)], True(), [], location);
                    case ConstantPatternSyntax constant when frontend.ResolveType(constant.Expression.ToString(), function.Container, constant.Expression) is { } type:
                        if (type != value.Type) diagnostics.Report("SHP3052", "位置查询的静态类型必须相同。", constant);
                        return new HirPatternQuery([Save(value)], True(), [], location);
                    default:
                        diagnostics.Report("SHP3052", "位置查询支持元组／Deconstruct、Copy 捕获及现有标量／字符串／分支叶模式。", shape);
                        return False();
                }

                HirExpression CaptureValue(VariableDesignationSyntax designation)
                {
                    var saved = Save(value);
                    var capture = Capture(designation, value.Type, allowBinding);
                    return new HirPatternQuery([saved], True(), capture is null ? [] : [new(capture, new HirVariable(saved.Variable, location))], location);
                }
            }

            void RequirePatternType(TypeSyntax type, TypeSymbol expected)
            {
                if (frontend.BindType(type, false, function.Container) != expected)
                    diagnostics.Report("SHP3052", "位置查询的静态类型必须相同。", type);
            }
        }
    }
}
