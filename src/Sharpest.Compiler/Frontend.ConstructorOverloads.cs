using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    // Concrete rebinding must preserve the overload selected by the checked open body.
    private readonly Dictionary<SyntaxNode, string> overloadBindings = [];

    private sealed partial class BodyBinder
    {
        private sealed record OverloadCandidate(FunctionSymbol Function, int[] Positions, bool Extension = false, bool Expanded = false)
        {
            public int Offset => Function.Receiver is not null || Extension ? 1 : 0;
            public int Arity => Function.Parameters.Count - Offset;
            public VariableSymbol Parameter(int index, bool template = false)
            {
                var parameters = (template ? Function.GenericTemplate ?? Function : Function).Parameters;
                var position = index < 0 ? 0 : Positions[index] + Offset;
                var parameter = parameters[position];
                return Expanded && index >= 0 && position == parameters.Count - 1
                    ? parameter with { Type = ((ArrayTypeSymbol)parameter.Type).ElementType, IsParams = false } : parameter;
            }
        }

        private FunctionSymbol? SelectOverload(string displayName, List<FunctionSymbol> overloads,
            SeparatedSyntaxList<ArgumentSyntax> supplied, SyntaxNode context, Dictionary<int, HirExpression> inferred,
            Dictionary<ExpressionSyntax, HirExpression> tupleElements, bool constructor = true, HirExpression? extensionReceiver = null)
        {
            if (extensionReceiver is null && frontend.IsConcreteGenericFunction(function) && frontend.overloadBindings.TryGetValue(context, out var original))
                return overloads.Single(candidate => candidate.Name == original);
            if (overloads.Count == 1 && overloads[0].Parameters.LastOrDefault()?.IsParams != true) return overloads[0];
            var kind = constructor ? "构造函数" : "方法";
            var accessible = overloads.Where(candidate => candidate.IsAccessibleOutsideContainer ||
                frontend.SameTypeDefinition(function.Container, candidate.Container)).ToArray();
            if (accessible.Length == 0)
            {
                diagnostics.Report("SHP1006", $"无法访问 {displayName} 的{kind}。", context);
                return null;
            }
            if (extensionReceiver is null && supplied.Count == 0 &&
                accessible.Where(candidate => candidate.Parameters.Count == (candidate.Receiver is null ? 0 : 1)).ToArray() is [var parameterless])
                return parameterless;
            var candidates = new List<OverloadCandidate>();
            foreach (var candidate in accessible)
                foreach (var shape in ArgumentCandidates(candidate, supplied, context, extensionReceiver is not null))
                    if (supplied.Select((argument, index) => MatchesArgumentMode(shape.Parameter(index).Mode, argument.RefKindKeyword.Kind())).All(matches => matches))
                        candidates.Add(shape);
            if (candidates.Count == 0 && overloads.Except(accessible).Any(candidate =>
                BindNamedArgumentOrder(candidate, supplied, context, out _, extension: extensionReceiver is not null, reportErrors: false)))
            {
                diagnostics.Report("SHP1006", $"无法访问 {displayName} 的匹配{kind}。", context);
                return null;
            }

            if (extensionReceiver is not null)
                candidates.RemoveAll(candidate => !HasConstructorArgumentConversion(extensionReceiver.Type, candidate.Function.Parameters[0].Type, null, candidate.Function.Parameters[0].Mode != ParameterMode.Value));
            candidates.RemoveAll(candidate => inferred.Any(input => !HasConstructorArgumentConversion(input.Value.Type,
                candidate.Parameter(input.Key).Type, supplied[input.Key].Expression,
                supplied[input.Key].RefKindKeyword.Kind() is SyntaxKind.InKeyword or SyntaxKind.RefKeyword or SyntaxKind.OutKeyword)));
            // Bind every available input once. An unresolved contextual argument can be
            // deferred until another input determines its target; its out locals defer uses too.
            var pendingOutputs = new HashSet<string>();
            for (int index = 0; index < supplied.Count && candidates.Count > 1; index++)
            {
                if (inferred.ContainsKey(index)) continue;
                var argument = supplied[index];
                var syntax = WithoutParentheses(argument.Expression);
                var types = candidates.Select(candidate => candidate.Parameter(index).Type).Distinct().ToArray();
                var shared = types.Length == 1 ? types[0] : null;
                var isOut = argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword);
                if (syntax is ConditionalExpressionSyntax conditional && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                {
                    if (InferConditionalArgument(conditional, tupleElements, pendingOutputs) is { } natural) inferred.Add(index, natural);
                    candidates.RemoveAll(candidate => !HasConditionalArgumentConversion(conditional, candidate.Parameter(index).Type));
                    continue;
                }
                if (syntax is SwitchExpressionSyntax selection && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                {
                    InferSwitchArgument(selection, pendingOutputs);
                    candidates.RemoveAll(candidate => !HasSwitchArgumentConversion(selection, candidate.Parameter(index).Type));
                    continue;
                }
                if (syntax is CollectionExpressionSyntax collection && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                {
                    InferCollectionArgumentElements(collection, types, tupleElements, pendingOutputs);
                    candidates.RemoveAll(candidate => !HasCollectionArgumentConversion(collection, candidate.Parameter(index).Type, tupleElements));
                    continue;
                }
                if (syntax is TupleExpressionSyntax tuple && shared is null && argument.RefKindKeyword.IsKind(SyntaxKind.None))
                {
                    InferConstructorTupleElements(tuple, types, tupleElements, pendingOutputs);
                    candidates.RemoveAll(candidate => !HasConstructorTupleConversion(tuple, candidate.Parameter(index).Type, tupleElements));
                    continue;
                }
                var contextual = NeedsConstructorArgumentTarget(syntax, isOut, types);
                if (syntax.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(id => pendingOutputs.Contains(id.Identifier.ValueText)) ||
                    contextual && shared is null)
                {
                    if (syntax is DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax output })
                        pendingOutputs.Add(output.Identifier.ValueText);
                    continue;
                }
                var reference = argument.RefKindKeyword.Kind() is SyntaxKind.InKeyword or SyntaxKind.RefKeyword or SyntaxKind.OutKeyword;
                var value = isOut ? BindOutputArgument(argument, shared is null ? null : candidates[0].Parameter(index))
                    : BindExpression(argument.Expression, reference ? null : shared);
                inferred.Add(index, value);
                candidates.RemoveAll(candidate => !HasConstructorArgumentConversion(value.Type, candidate.Parameter(index).Type,
                    argument.Expression, reference));
            }
            // null/default and lambda shape can reject candidates without speculative bodies.
            candidates.RemoveAll(candidate => supplied.Where((argument, index) => !inferred.ContainsKey(index) &&
                !AcceptsContextualConstructorArgument(argument.Expression, candidate.Parameter(index).Type)).Any());
            if (candidates.Count > 1)
            {
                foreach (var (argument, index) in supplied.Select((argument, index) => (argument, index)))
                    if (!inferred.ContainsKey(index))
                        PrepareLambdaArgument(argument.Expression, candidates.Select(candidate => candidate.Parameter(index).Type).Distinct().ToArray());
                candidates.RemoveAll(candidate => supplied.Where((argument, index) => !inferred.ContainsKey(index) &&
                    !AcceptsContextualConstructorArgument(argument.Expression, candidate.Parameter(index).Type)).Any());
            }
            var normalForms = candidates.Where(candidate => !candidate.Expanded).ToArray();
            candidates.RemoveAll(candidate => candidate.Expanded && normalForms.Any(normal => ReferenceEquals(normal.Function, candidate.Function)));
            if (candidates.Count == 1) return RememberArguments(candidates[0], context);
            var best = candidates.Where(candidate => candidates.All(other => ReferenceEquals(candidate, other) ||
                BetterConstructor(candidate, other, supplied, inferred, tupleElements, extensionReceiver?.Type))).ToArray();
            if (best.Length == 1) return RememberArguments(best[0], context);
            diagnostics.Report(candidates.Count == 0 ? "SHP1004" : constructor ? "SHP3060" : extensionReceiver is not null ? "SHP3054" : "SHP3063", candidates.Count == 0
                ? $"{displayName} 没有匹配实参的{kind}。"
                : $"{displayName} 的调用存在歧义，或需要尚未支持的上下文转换排序；请显式标注类型或使用具名实参消歧。", context);
            return null;
        }

        private bool NeedsConstructorArgumentTarget(ExpressionSyntax syntax, bool isOut, TypeSymbol[] targets)
        {
            if (isOut)
                return syntax is DeclarationExpressionSyntax { Type.IsVar: true } ||
                    syntax is IdentifierNameSyntax { Identifier.ValueText: "_" } && scope.Lookup("_") is null && ImplicitField("_") is null;
            if (syntax.IsKind(SyntaxKind.NullLiteralExpression) || syntax.IsKind(SyntaxKind.DefaultLiteralExpression)) return true;
            if (syntax is ImplicitObjectCreationExpressionSyntax or CollectionExpressionSyntax or InitializerExpressionSyntax or
                ImplicitStackAllocArrayCreationExpressionSyntax or AnonymousFunctionExpressionSyntax or TupleExpressionSyntax) return true;
            if (syntax is ConditionalExpressionSyntax choice)
                return NeedsConstructorArgumentTarget(WithoutParentheses(choice.WhenTrue), false, targets) ||
                    NeedsConstructorArgumentTarget(WithoutParentheses(choice.WhenFalse), false, targets);
            if (syntax is SwitchExpressionSyntax selection)
                return selection.Arms.Any(arm => NeedsConstructorArgumentTarget(WithoutParentheses(arm.Expression), false, targets));
            return targets.Any(target => target is DelegateTypeSymbol or VariantTypeSymbol { ValueType: DelegateTypeSymbol }) &&
                NeedsDelegateTarget(syntax) && ResolveConstantValue(syntax) is null;
        }

        private bool AcceptsContextualConstructorArgument(ExpressionSyntax expression, TypeSymbol target)
        {
            var syntax = WithoutParentheses(expression);
            if (syntax.IsKind(SyntaxKind.NullLiteralExpression)) return target is VariantTypeSymbol { IsNullable: true };
            if (syntax.IsKind(SyntaxKind.DefaultLiteralExpression)) return target.HasDefaultValue;
            if (syntax is ConditionalExpressionSyntax conditional) return HasConditionalArgumentConversion(conditional, target);
            if (syntax is SwitchExpressionSyntax selection) return HasSwitchArgumentConversion(selection, target);
            if (syntax is AnonymousFunctionExpressionSyntax lambda) return HasLambdaArgumentConversion(lambda, target);
            if (syntax is TupleExpressionSyntax tuple)
            {
                if (target is VariantTypeSymbol { IsNullable: true } nullable) target = nullable.ValueType;
                return target is NamedTypeSymbol { IsTuple: true } named && named.Fields.Count == tuple.Arguments.Count;
            }
            if (syntax is IdentifierNameSyntax or GenericNameSyntax or MemberAccessExpressionSyntax &&
                NeedsDelegateTarget(syntax) && ResolveConstantValue(syntax) is null)
                return HasMethodGroupArgumentConversion(syntax, target) ?? true;
            return true;
        }

        private bool HasConstructorArgumentConversion(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax, bool reference = false)
        {
            if (HasStandardArgumentConversion(source, target, syntax, reference)) return true;
            if (reference) return false;
            if (source is NamedTypeSymbol { IsTuple: true } tuple && target is NamedTypeSymbol { IsTuple: true } result)
                return tuple.Fields.Count == result.Fields.Count && tuple.Fields.Zip(result.Fields).All(pair =>
                    HasConstructorArgumentConversion(pair.First.Type, pair.Second.Type, null));
            return SelectUserConversion(source, target, syntax, explicitCast: false) is not null;
        }

        private bool HasStandardArgumentConversion(TypeSymbol source, TypeSymbol target, ExpressionSyntax? syntax, bool reference = false)
        {
            if (TupleArrayIdentity.Matches(source, target)) return true;
            if (reference) return false;
            if (target is VariantTypeSymbol { IsNullable: true } nullable)
                return HasStandardArgumentConversion(ConversionUnderlying(source), nullable.ValueType, source is VariantTypeSymbol ? null : syntax);
            if (NumericTypes.Implicit(source, target)) return true;
            if (syntax is not null && Constant(syntax, !IsUnchecked(syntax)) is { } number &&
                NumericTypes.ConstantConversion(number, target)) return true;
            if (target is EnumTypeSymbol && IntegerTypes.IsInteger(source) && source != TypeSymbol.Char &&
                syntax is not null && EnumOperations.IsZero(Constant(syntax))) return true;
            if (target is SpanTypeSymbol view && source is SequenceTypeSymbol sequence && TupleArrayIdentity.SameElement(sequence.ElementType, view.ElementType))
                return source is ArrayTypeSymbol || view.ReadOnly && source is SpanTypeSymbol { ReadOnly: false };
            if (source is NamedTypeSymbol { IsTuple: true } tuple && target is NamedTypeSymbol { IsTuple: true } result)
                return tuple.Fields.Count == result.Fields.Count && tuple.Fields.Zip(result.Fields).All(pair =>
                    HasStandardArgumentConversion(pair.First.Type, pair.Second.Type, null));
            return false;
        }

        private bool BetterConstructorTarget(TypeSymbol source, TypeSymbol target)
        {
            if (TupleArrayIdentity.Matches(source, target)) return true;
            if (target is VariantTypeSymbol { IsNullable: true } nullable)
                return BetterConstructorTarget(source is VariantTypeSymbol { IsNullable: true } value ? value.ValueType : source, nullable.ValueType);
            if (NumericTypes.Implicit(source, target) ||
                source == TypeSymbol.SByte && (target == TypeSymbol.Byte || target == TypeSymbol.UShort || target == TypeSymbol.UInt || target == TypeSymbol.ULong || target == TypeSymbol.NUInt) ||
                source == TypeSymbol.Short && (target == TypeSymbol.UShort || target == TypeSymbol.UInt || target == TypeSymbol.ULong || target == TypeSymbol.NUInt) ||
                source == TypeSymbol.Int && (target == TypeSymbol.UInt || target == TypeSymbol.ULong || target == TypeSymbol.NUInt) ||
                source == TypeSymbol.NInt && (target == TypeSymbol.NUInt || target == TypeSymbol.ULong) ||
                source == TypeSymbol.Long && (target == TypeSymbol.ULong || target == TypeSymbol.NUInt)) return true;
            if (target is SpanTypeSymbol view && source is SequenceTypeSymbol sequence && TupleArrayIdentity.SameElement(sequence.ElementType, view.ElementType))
                return source is ArrayTypeSymbol || view.ReadOnly && source is SpanTypeSymbol { ReadOnly: false };
            if (source is NamedTypeSymbol { IsTuple: true } tuple && target is NamedTypeSymbol { IsTuple: true } result)
                return tuple.Fields.Count == result.Fields.Count && tuple.Fields.Zip(result.Fields).All(pair => BetterConstructorTarget(pair.First.Type, pair.Second.Type));
            return SelectUserConversion(source, target, null, explicitCast: false) is not null;
        }

        private bool BetterConstructor(OverloadCandidate left, OverloadCandidate right, SeparatedSyntaxList<ArgumentSyntax> supplied,
            Dictionary<int, HirExpression> inferred, Dictionary<ExpressionSyntax, HirExpression> tupleElements, TypeSymbol? extensionReceiver = null)
        {
            bool better = false;
            if (extensionReceiver is not null)
            {
                var first = left.Parameter(-1).Type; var second = right.Parameter(-1).Type;
                var forward = extensionReceiver == first || extensionReceiver != second && BetterConstructorTarget(first, second);
                var backward = extensionReceiver == second || extensionReceiver != first && BetterConstructorTarget(second, first);
                if (backward && !forward) return false;
                better = forward && !backward;
            }
            for (int index = 0; index < supplied.Count; index++)
            {
                // An implicitly typed output contributes no input conversion ranking.
                if (!inferred.ContainsKey(index) && supplied[index].RefKindKeyword.IsKind(SyntaxKind.OutKeyword) &&
                    NeedsConstructorArgumentTarget(WithoutParentheses(supplied[index].Expression), true, [])) continue;
                var comparison = CompareConstructorConversions(supplied[index].Expression, left.Parameter(index).Type,
                    right.Parameter(index).Type, inferred.GetValueOrDefault(index), tupleElements);
                if (comparison is -1 or 2) return false;
                if (comparison == 1) better = true;
            }
            if (better) return true;
            if (extensionReceiver is not null && !SameConstructorParameterType(left.Parameter(-1).Type, right.Parameter(-1).Type) ||
                !supplied.Select((_, index) => SameConstructorParameterType(left.Parameter(index).Type, right.Parameter(index).Type)).All(same => same))
                return false;
            var leftGeneric = frontend.IsGenericMethodSignature(left.Function);
            var rightGeneric = frontend.IsGenericMethodSignature(right.Function);
            if ((left.Arity == right.Arity || left.Expanded || right.Expanded) && leftGeneric != rightGeneric) return !leftGeneric;
            if (left.Expanded != right.Expanded) return !left.Expanded;
            if (left.Expanded && right.Expanded && left.Arity != right.Arity) return left.Arity > right.Arity;
            bool specific = false, lessSpecific = false, incomparable = false;
            if (left.Arity == right.Arity)
                for (int index = left.Extension ? -1 : 0; index < supplied.Count; index++)
                {
                    var a = left.Parameter(index, template: true).Type;
                    var b = right.Parameter(index, template: true).Type;
                    var comparison = ConstructorTypeSpecificity(a, b);
                    if (comparison == 2) incomparable = true;
                    else if (comparison < 0) lessSpecific = true;
                    else if (comparison > 0) specific = true;
                }
            if (!incomparable && specific && !lessSpecific) return true;
            if (!incomparable && lessSpecific && !specific) return false;
            if (left.Arity == supplied.Count && right.Arity != supplied.Count) return true;
            if (right.Arity == supplied.Count && left.Arity != supplied.Count) return false;
            bool valueBetter = false;
            for (int index = left.Extension ? -1 : 0; index < supplied.Count; index++)
            {
                if (left.Parameter(index).Mode == ParameterMode.In && right.Parameter(index).Mode == ParameterMode.Value) return false;
                if (left.Parameter(index).Mode == ParameterMode.Value && right.Parameter(index).Mode == ParameterMode.In) valueBetter = true;
            }
            return valueBetter;
        }

        private static int ConstructorTypeSpecificity(TypeSymbol left, TypeSymbol right)
        {
            // 2 denotes opposing specificity within a constructed type, not equivalence.
            if (left == right) return 0;
            if (left is TypeParameterSymbol) return right is TypeParameterSymbol ? 0 : -1;
            if (right is TypeParameterSymbol) return 1;
            var children = (left, right) switch
            {
                (SequenceTypeSymbol a, SequenceTypeSymbol b) => new[] { (a.ElementType, b.ElementType) },
                (IteratorTypeSymbol a, IteratorTypeSymbol b) => [(a.ElementType, b.ElementType)],
                (NamedTypeSymbol a, NamedTypeSymbol b) => a.TypeArguments.Zip(b.TypeArguments).ToArray(),
                (DelegateTypeSymbol a, DelegateTypeSymbol b) => a.TypeArguments.Zip(b.TypeArguments).ToArray(),
                (VariantTypeSymbol a, VariantTypeSymbol b) => a.ErrorType is { } first && b.ErrorType is { } second
                    ? [(a.ValueType, b.ValueType), (first, second)] : [(a.ValueType, b.ValueType)],
                _ => []
            };
            var directions = children.Select(pair => ConstructorTypeSpecificity(pair.Item1, pair.Item2)).Distinct().ToArray();
            return directions.Contains(2) || directions.Contains(-1) && directions.Contains(1) ? 2 :
                directions.Contains(-1) ? -1 : directions.Contains(1) ? 1 : 0;
        }
    }
}
