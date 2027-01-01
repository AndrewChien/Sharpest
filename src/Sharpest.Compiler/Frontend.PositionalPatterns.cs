using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private static bool UsesRecursiveQuery(TypeSymbol type, PatternSyntax pattern) => pattern.DescendantNodesAndSelf().OfType<ListPatternSyntax>().Any() ||
            pattern.DescendantNodesAndSelf().OfType<RecursivePatternSyntax>().Any(recursive => type is not VariantTypeSymbol { IsNullable: false } ||
                recursive.PositionalPatternClause is not null || recursive.DescendantNodes().OfType<RecursivePatternSyntax>().Any() ||
                recursive.PropertyPatternClause?.Subpatterns.Any(property => property.ExpressionColon?.Expression is MemberAccessExpressionSyntax) == true);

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

            VariableSymbol Stage(VariableSymbol variable, bool ownsSlice = false)
            {
                if (!variable.Type.IsCopy && !ownsSlice || variable.Type.IsBorrowedValue)
                    diagnostics.Report("SHP3029", "模式捕获只允许独立的 Copy 值或显式切片产生的拥有结果；原拥有值与借用视图不能隐式转交。", syntax);
                var temporary = new VariableSymbol(frontend.nextVariable++, "<capture>", variable.Type, variable.Location);
                staging.Add(new(temporary, null, variable.Location));
                bindings.Add(new(variable, new HirVariable(temporary, variable.Location)));
                outputLocals.Add(variable);
                return temporary;
            }

            VariableSymbol? Capture(VariableDesignationSyntax? designation, TypeSymbol type, bool allowBinding, bool ownsSlice = false)
            {
                if (designation is null or DiscardDesignationSyntax) return null;
                if (designation is not SingleVariableDesignationSyntax name)
                {
                    diagnostics.Report("SHP3052", "位置模式捕获需要单个变量名。", designation);
                    return null;
                }
                if (!allowBinding) diagnostics.Report("SHP3020", "内部 not/or 模式中不能声明变量。", name);
                var identifier = name.Identifier.ValueText;
                if (scope.Declares(identifier) || scope.Descendants.Contains(identifier))
                    diagnostics.Report("SHP1003", $"模式变量 {identifier} 与已有声明空间冲突。", name);
                var variable = new VariableSymbol(frontend.nextVariable++, identifier, type, SourceLocation.At(name));
                scope.Locals.TryAdd(identifier, variable);
                return Stage(variable, ownsSlice);
            }

            HirDeclare Save(HirExpression value, bool preserveReceiver = false, bool ownResult = false)
            {
                var mode = ParameterMode.Value;
                if (!ownResult && !value.Type.IsBorrowedValue)
                {
                    if (!value.Type.IsCopy) mode = IsReadOnlyPlace(value) || IsIterationStorage(value) ? ParameterMode.In : ParameterMode.Ref;
                    else if (preserveReceiver && value is HirVariable && !IsReadOnlyPlace(value) && !IsIterationStorage(value)) mode = ParameterMode.Ref;
                }
                var variable = new VariableSymbol(frontend.nextVariable++, "<query>", value.Type, value.Location, mode);
                return new(variable, mode == ParameterMode.Value ? value : new HirBorrowArgument(value, mode, value.Location), value.Location);
            }

            HirExpression Pattern(HirExpression value, PatternSyntax shape, bool allowBinding, bool ownsSlice = false)
            {
                var recursiveQuery = UsesRecursiveQuery(value.Type, shape);
                if (IsPatternScalar(value.Type) && !recursiveQuery)
                {
                    var captures = new List<VariableSymbol>();
                    var matches = BindScalarPattern(shape, value.Type, captures, allowBinding);
                    return new HirIsPattern(value, matches, captures.Select(variable => Stage(variable)).ToArray(),
                        ScalarPatterns.Except([ScalarDomain(value.Type)], matches).Count == 0, location);
                }
                if (value.Type is VariantTypeSymbol variant && !recursiveQuery)
                {
                    var captures = new List<VariantPatternBinding>();
                    var cases = BindVariantPattern(shape, variant, captures, allowOwnedCaptures: false);
                    if (!allowBinding && captures.Count != 0) diagnostics.Report("SHP3020", "内部 not/or 模式中不能声明变量。", shape);
                    return new HirVariantIsPattern(value, cases, captures.Select(item => item with { Variable = Stage(item.Variable) }).ToArray(), location);
                }
                if (value.Type == TypeSymbol.String && !recursiveQuery)
                {
                    var text = BindStringDiscriminant(value, shape.DescendantNodesAndSelf().OfType<ConstantPatternSyntax>()
                        .Select(item => item.Expression), out var labels);
                    ScalarPatternRange[] domain = [new(0, text.Values.Count)];
                    return PatternTest(text, BindStringPattern(shape, labels, domain), domain, location);
                }
                switch (shape)
                {
                    case ParenthesizedPatternSyntax parentheses: return Pattern(value, parentheses.Pattern, allowBinding, ownsSlice);
                    case UnaryPatternSyntax unary when unary.IsKind(SyntaxKind.NotPattern): return Not(Pattern(value, unary.Pattern, false));
                    case BinaryPatternSyntax binary:
                        var and = binary.IsKind(SyntaxKind.AndPattern);
                        var right = and && value.Type is VariantTypeSymbol { IsNullable: true } && NarrowsNullablePattern(binary.Left)
                            ? new HirVariantPeek(value, 1, location) : value;
                        return Combine(Pattern(value, binary.Left, allowBinding && and, ownsSlice), Pattern(right, binary.Right, allowBinding && and, ownsSlice), and);
                    case ListPatternSyntax list: return List(value, list, allowBinding, ownsSlice);
                    case RecursivePatternSyntax recursive:
                    {
                        var saved = Save(value, preserveReceiver: value.Type is not NamedTypeSymbol { IsTuple: true }, ownResult: ownsSlice);
                        var source = new HirVariable(saved.Variable, location);
                        if (value.Type is VariantTypeSymbol { IsNullable: true })
                            return new HirPatternQuery([saved], Combine(new HirVariantTest(source, 1, location),
                                Pattern(new HirVariantPeek(source, 1, location), shape, allowBinding)), [], location);
                        if (recursive.Type is not null) RequirePatternType(recursive.Type, value.Type);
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
                                var contract = frontend.constraintCallBindings.GetValueOrDefault(recursive)?.Contract ?? expanded.Call.Function;
                                names = contract.Parameters.Skip(1).Select(parameter => parameter.Name).ToArray();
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
                        if (recursive.PropertyPatternClause is { } properties)
                        {
                            var payloadTag = -1;
                            if (value.Type is VariantTypeSymbol variantInput)
                            {
                                var statuses = properties.Subpatterns.Where(property => property.NameColon?.Name.Identifier.ValueText is
                                    "IsSome" or "IsNone" or "IsOk" or "IsErr").ToArray();
                                var statusPattern = recursive.WithDesignation(null).WithPropertyPatternClause(properties.WithSubpatterns(SyntaxFactory.SeparatedList(statuses)));
                                var cases = BindVariantPattern(statusPattern, variantInput, [], allowOwnedCaptures: false);
                                tests.Add(new HirVariantIsPattern(source, cases, [], location));
                                if (cases.Count == 1) payloadTag = cases[0].Tag;
                            }
                            foreach (var property in properties.Subpatterns)
                            {
                                var path = PropertyPath(property);
                                if (path.Count == 0) continue;
                                if (value.Type is VariantTypeSymbol tagged)
                                {
                                    if (path[0].Identifier.ValueText is "IsSome" or "IsNone" or "IsOk" or "IsErr")
                                    {
                                        if (path.Count != 1) diagnostics.Report("SHP3023", "活动状态需要直接的 bool 常量属性模式。", property);
                                        continue;
                                    }
                                    var tag = path[0].Identifier.ValueText == "Value" ? 1 : path[0].Identifier.ValueText == "Error" && !tagged.IsOption ? 2 : -1;
                                    if (tag < 0 || tag != payloadTag)
                                    {
                                        diagnostics.Report("SHP3023", "Value/Error 负载模式需要在同一属性模式中明确唯一且匹配的活动状态。", property);
                                        continue;
                                    }
                                    var payload = new HirVariantPeek(source, tag, location);
                                    tests.Add(path.Count == 1 ? Pattern(payload, property.Pattern, allowBinding) : Property(payload, path, 1, property, allowBinding));
                                }
                                else tests.Add(Property(source, path, 0, property, allowBinding));
                            }
                        }
                        var capture = Capture(recursive.Designation, value.Type, allowBinding, ownsSlice);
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
                        diagnostics.Report("SHP3052", "递归查询支持位置／属性模式、Copy 捕获及现有标量／字符串／分支叶模式。", shape);
                        return False();
                }

                HirExpression CaptureValue(VariableDesignationSyntax designation)
                {
                    var saved = Save(value, ownResult: ownsSlice);
                    var capture = Capture(designation, value.Type, allowBinding, ownsSlice);
                    return new HirPatternQuery([saved], True(), capture is null ? [] : [new(capture, new HirVariable(saved.Variable, location))], location);
                }
            }

            HirExpression List(HirExpression value, ListPatternSyntax list, bool allowBinding, bool ownsSlice)
            {
                var saved = Save(value, preserveReceiver: value.Type is not NamedTypeSymbol { IsTuple: true }, ownResult: ownsSlice);
                var source = new HirVariable(saved.Variable, location);
                if (value.Type is VariantTypeSymbol { IsNullable: true })
                    return new HirPatternQuery([saved], Combine(new HirVariantTest(source, 1, location),
                        Pattern(new HirVariantPeek(source, 1, location), list, allowBinding)), [], location);
                if (list.Patterns.OfType<SlicePatternSyntax>().Count() > 1)
                {
                    diagnostics.Report("SHP3055", "同一列表模式只能包含一个切片。", list);
                    return False();
                }
                var sliceIndex = list.Patterns.ToList().FindIndex(item => item is SlicePatternSyntax);
                var fixedCount = list.Patterns.Count - (sliceIndex >= 0 ? 1 : 0);
                var length = Save(BindListPatternLength(source, list));
                var size = new HirVariable(length.Variable, location);
                var range = sliceIndex >= 0 ? new ScalarPatternRange(fixedCount, int.MaxValue) : new(fixedCount, fixedCount);
                var tests = new List<HirExpression> { new HirIsPattern(size, [range], [], value.Type is SequenceTypeSymbol && fixedCount == 0 && sliceIndex >= 0, location) };
                for (var i = 0; i < list.Patterns.Count; i++)
                {
                    var item = list.Patterns[i];
                    if (item is DiscardPatternSyntax or VarPatternSyntax { Designation: DiscardDesignationSyntax }) continue;
                    HirExpression element;
                    var materializedSlice = false;
                    if (item is SlicePatternSyntax slice)
                    {
                        if (slice.Pattern is null or DiscardPatternSyntax or VarPatternSyntax { Designation: DiscardDesignationSyntax }) continue;
                        var count = new HirBinary(size, BinaryOperator.Subtract, new HirConstant(fixedCount, TypeSymbol.Int, location), TypeSymbol.Int, location);
                        element = BindListPatternSlice(source, new HirConstant(i, TypeSymbol.Int, location), count, slice);
                        item = slice.Pattern;
                        materializedSlice = !element.Type.IsCopy && !element.Type.IsBorrowedValue &&
                            element is not HirCall { Function.ReturnMode: not ParameterMode.Value };
                    }
                    else
                    {
                        HirExpression offset = new HirConstant(i, TypeSymbol.Int, location);
                        if (sliceIndex >= 0 && i > sliceIndex)
                            offset = new HirBinary(size, BinaryOperator.Subtract, new HirConstant(list.Patterns.Count - i, TypeSymbol.Int, location), TypeSymbol.Int, location);
                        element = BindListPatternElement(source, offset, item);
                    }
                    var selected = Save(element, ownResult: materializedSlice || element is HirCall { Function.ReturnMode: ParameterMode.Value });
                    tests.Add(new HirPatternQuery([selected], Pattern(new HirVariable(selected.Variable, location), item, allowBinding, materializedSlice), [], location));
                }
                var capture = Capture(list.Designation, value.Type, allowBinding, ownsSlice);
                return new HirPatternQuery([saved, length], tests.Aggregate(True(), (left, right) => Combine(left, right)),
                    capture is null ? [] : [new(capture, source)], SourceLocation.At(list));
            }

            IReadOnlyList<SimpleNameSyntax> PropertyPath(SubpatternSyntax property)
            {
                var names = new List<SimpleNameSyntax>();
                void Visit(ExpressionSyntax? name)
                {
                    if (name is IdentifierNameSyntax identifier) names.Add(identifier);
                    else if (name is MemberAccessExpressionSyntax { Name: IdentifierNameSyntax member } access)
                    {
                        Visit(access.Expression);
                        names.Add(member);
                    }
                    else diagnostics.Report("SHP3052", "属性子模式需要实例成员名或点分成员路径。", property);
                }
                Visit(property.NameColon?.Name ?? property.ExpressionColon?.Expression);
                return names;
            }

            HirExpression Property(HirExpression receiver, IReadOnlyList<SimpleNameSyntax> path, int index, SubpatternSyntax property, bool allowBinding)
            {
                if (receiver.Type is VariantTypeSymbol { IsNullable: true })
                    return Combine(new HirVariantTest(receiver, 1, location), Property(new HirVariantPeek(receiver, 1, location), path, index, property, allowBinding));
                var member = BindMember(receiver, path[index], property);
                // A by-value getter owns its result; a field remains a borrowed source.
                var saved = Save(member, ownResult: member is HirCall { Function.ReturnMode: ParameterMode.Value });
                var source = new HirVariable(saved.Variable, SourceLocation.At(property));
                var test = index + 1 == path.Count ? Pattern(source, property.Pattern, allowBinding)
                    : Property(source, path, index + 1, property, allowBinding);
                return new HirPatternQuery([saved], test, [], SourceLocation.At(property));
            }

            void RequirePatternType(TypeSyntax type, TypeSymbol expected)
            {
                if (frontend.BindType(type, false, function.Container) != expected)
                    diagnostics.Report("SHP3052", "位置查询的静态类型必须相同。", type);
            }
        }

        private static bool NarrowsNullablePattern(PatternSyntax pattern) => pattern switch
        {
            ParenthesizedPatternSyntax parentheses => NarrowsNullablePattern(parentheses.Pattern),
            BinaryPatternSyntax binary when binary.IsKind(SyntaxKind.AndPattern) => NarrowsNullablePattern(binary.Left) || NarrowsNullablePattern(binary.Right),
            BinaryPatternSyntax binary => NarrowsNullablePattern(binary.Left) && NarrowsNullablePattern(binary.Right),
            ConstantPatternSyntax constant => !IsNull(constant.Expression),
            RelationalPatternSyntax or DeclarationPatternSyntax or TypePatternSyntax or RecursivePatternSyntax or ListPatternSyntax => true,
            _ => false
        };
    }
}
