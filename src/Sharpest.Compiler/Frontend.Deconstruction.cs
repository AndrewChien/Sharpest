using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<SyntaxNode, FunctionSymbol> deconstructionExtensions = [];
    // Capture is part of the checked template's ownership effect.
    private readonly Dictionary<SyntaxNode, bool> deconstructionCaptures = [];

    private sealed partial class BodyBinder
    {
        private static IReadOnlyList<SyntaxNode>? DeconstructionParts(SyntaxNode pattern) => pattern switch
        {
            TupleExpressionSyntax tuple => tuple.Arguments.Select(a => (SyntaxNode)a.Expression).ToArray(),
            DeclarationExpressionSyntax declaration => DeconstructionParts(declaration.Designation),
            ParenthesizedVariableDesignationSyntax nested => nested.Variables.ToArray(),
            _ => null
        };

        private HirExpression ExpandDeconstruction(HirExpression input, SyntaxNode pattern)
        {
            if (DeconstructionParts(pattern) is not { } parts) return input;
            if (input.Type is not NamedTypeSymbol { IsTuple: true })
                input = BindDeconstructionCall(input, parts.Count, pattern) ?? input;
            if (input.Type is not NamedTypeSymbol { IsTuple: true } tuple || tuple.Fields.Count != parts.Count ||
                !tuple.Fields.Where((field, i) => NeedsExpansion(field.Type, parts[i])).Any()) return input;
            var location = SourceLocation.At(pattern);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<pattern>", input.Type, location);
            var values = tuple.Fields.Select((field, i) =>
                ExpandDeconstruction(new HirField(new HirVariable(snapshot, location), field, location), parts[i])).ToArray();
            var resultType = frontend.TupleOf(values.Select(v => v.Type).ToArray(), tuple.TupleNames!, location);
            var result = new HirNewStruct(resultType, values.Select((v, i) => new HirFieldInitializer(resultType.Fields[i], v)).ToArray(), location);
            return new HirTupleConvert(input, snapshot, result, location);

            static bool NeedsExpansion(TypeSymbol type, SyntaxNode shape)
            {
                if (DeconstructionParts(shape) is not { } children) return false;
                return type is not NamedTypeSymbol { IsTuple: true } nested || nested.Fields.Count == children.Count &&
                    nested.Fields.Where((field, i) => NeedsExpansion(field.Type, children[i])).Any();
            }
        }

        private FunctionSymbol? SelectDeconstructionMethod(List<FunctionSymbol> methods, TypeSymbol receiver,
            int count, SyntaxNode site, bool extension)
        {
            var candidates = new List<MethodCandidate>();
            var inaccessible = false;
            var uninferred = false;
            foreach (var method in methods)
            {
                if ((!extension && method.Receiver is null) || method.Parameters.Count != count+1 ||
                    extension && method.Parameters[0].Mode is ParameterMode.Ref or ParameterMode.Out ||
                    method.Parameters.Skip(1).Any(p => p.Mode != ParameterMode.Out)) continue;
                if (!method.IsAccessibleOutsideContainer && !frontend.SameTypeDefinition(function.Container, method.Container))
                {
                    inaccessible = true;
                    continue;
                }
                IReadOnlyList<TypeSymbol> types = [];
                if (frontend.genericMethods.TryGetValue(method, out var definition))
                {
                    var inferred = new Dictionary<TypeParameterSymbol, TypeSymbol>();
                    if (!extension || !Matches(method.Parameters[0].Type, receiver, inferred, method.Parameters[0].Mode == ParameterMode.Value) ||
                        definition.Parameters.Any(p => !inferred.ContainsKey(p)))
                    {
                        uninferred = true;
                        continue;
                    }
                    types = definition.Parameters.Select(p => inferred[p]).ToArray();
                }
                if (ProjectMethodCandidate(method, types, site) is { } candidate) candidates.Add(candidate);
                else uninferred = true;
            }
            if (candidates.Count == 0)
            {
                diagnostics.Report(inaccessible ? "SHP1006" : uninferred ? "SHP3038" : "SHP3052",
                    inaccessible ? "不能访问匹配的 Deconstruct 方法。" : uninferred
                        ? "解构不能从输出目标推断泛型方法；扩展方法的全部类型参数须由接收者推断并满足约束。"
                        : "解构需要数量匹配的实例方法或可用扩展方法，全部显式参数须为 out。", site);
                return null;
            }
            // Outputs have no input type, including explicitly typed deconstruction targets.
            // Reuse ordinary tie-breaking without binding synthetic locals into the user scope.
            var outputs = SyntaxFactory.SeparatedList(Enumerable.Range(0,count).Select(_ =>
                SyntaxFactory.Argument(SyntaxFactory.DeclarationExpression(SyntaxFactory.IdentifierName("var"),
                    SyntaxFactory.DiscardDesignation())).WithRefKindKeyword(SyntaxFactory.Token(SyntaxKind.OutKeyword))));
            var positions = Enumerable.Range(0,count).ToArray();
            var best = candidates.Where(candidate => candidates.All(other => ReferenceEquals(candidate,other) ||
                BetterConstructor(new(candidate.Signature,positions,extension), new(other.Signature,positions,extension), outputs, [], [], extension ? receiver : null))).ToArray();
            if (best.Length != 1)
            {
                diagnostics.Report(extension ? "SHP3054" : "SHP3063", "Deconstruct 没有唯一更优重载；输出目标和子模式不参与消歧。", site);
                return null;
            }
            var selected = best[0];
            if (frontend.IsOpenFunction(function))
            {
                if (extension) frontend.deconstructionExtensions.TryAdd(site, selected.Definition);
                else if (frontend.constraintDeclarations.TryGetValue(selected.Definition, out var contract))
                    frontend.constraintCallBindings.TryAdd(site, new(contract, ConstraintTypeContext()));
                else frontend.overloadBindings.TryAdd(site, selected.Definition.Name);
            }
            return frontend.genericMethods.TryGetValue(selected.Definition, out var generic)
                ? frontend.Instantiate(generic, selected.Types, site) : selected.Definition;
        }

        private HirExpression? BindDeconstructionCall(HirExpression receiver, int count, SyntaxNode site, bool query = false)
        {
            FunctionSymbol? target = null;
            var concrete = frontend.IsConcreteGenericFunction(function);
            var extension = concrete && frontend.deconstructionExtensions.TryGetValue(site, out target);
            List<FunctionSymbol> candidates;
            if (extension) candidates = [target!];
            else if (concrete && receiver.Type is NamedTypeSymbol implementation &&
                frontend.constraintCallBindings.TryGetValue(site, out var binding))
            {
                target = frontend.ResolveConstraintImplementation(implementation, binding, ConstraintTypeContext(), site);
                candidates = target is null ? [] : [target];
            }
            else
            {
                target = receiver.Type is TypeParameterSymbol parameter
                    ? frontend.ResolveConstraintMethod(parameter, "Deconstruct", site)
                    : receiver.Type is NamedTypeSymbol type
                        ? frontend.functions.GetValueOrDefault(Join(type.FullName, "Deconstruct")) : null;
                if (target is not null)
                {
                    candidates = frontend.MethodOverloads(target) ?? [target];
                    if (concrete && frontend.overloadBindings.TryGetValue(site, out var original))
                        candidates = candidates.Where(candidate => candidate.Name == original).ToList();
                }
                else
                {
                    candidates = FindExtensionMethods("Deconstruct", receiver.Type, site);
                    extension = candidates.Count != 0;
                }
            }
            target = SelectDeconstructionMethod(candidates, receiver.Type, count, site, extension);
            if (target is null) return null;
            if (target.Receiver is null && !extension || target.ReturnType != TypeSymbol.Void ||
                target.Parameters.Count != count + 1 || extension && target.Parameters[0].Mode is ParameterMode.Ref or ParameterMode.Out ||
                target.Parameters.Skip(1).Any(p => p.Mode != ParameterMode.Out || p.Type.IsBorrowedValue))
            {
                diagnostics.Report("SHP3052", "解构需要可用的 void Deconstruct 和数量匹配的非借用 out 输出。", site);
                return null;
            }
            var location = SourceLocation.At(site);
            var mode = target.Parameters[0].Mode;
            if (extension && mode == ParameterMode.Value) receiver = ConvertView(receiver, target.Parameters[0].Type, site);
            if (extension) RequireType(receiver, target.Parameters[0].Type, site);
            var locals = new List<HirDeclare>();
            var capture = mode != ParameterMode.Value && (receiver.Type is NamedTypeSymbol { IsStruct: true } ||
                receiver.Type is TypeParameterSymbol { Constraint: not TypeParameterConstraint.Class }) ||
                mode == ParameterMode.Ref && !IsBorrowPlace(receiver);
            if (frontend.IsConcreteGenericFunction(function) && frontend.deconstructionCaptures.TryGetValue(site, out var checkedCapture))
                capture = checkedCapture;
            else if (frontend.IsOpenFunction(function)) frontend.deconstructionCaptures.TryAdd(site, capture);
            if (query)
            {
                // Queries preserve writable Copy receivers and never move owning ones.
                if (!receiver.Type.IsCopy && (mode == ParameterMode.Value || mode == ParameterMode.Ref && capture))
                {
                    diagnostics.Report("SHP3052", "位置查询不能消费接收者或复制拥有 struct；请使用只读 Deconstruct 或显式解构。", site);
                    return null;
                }
                if (mode == ParameterMode.In || receiver.Type.IsCopy) capture = false;
            }
            if (capture)
            {
                var temporary = new VariableSymbol(frontend.nextVariable++, "<receiver>", receiver.Type, location);
                locals.Add(new(temporary, receiver, location));
                receiver = new HirVariable(temporary, location);
            }
            if (mode is ParameterMode.Ref or ParameterMode.Out &&
                (IsReadOnlyPlace(receiver) || IsIterationStorage(receiver) || extension && IsClassReceiver(receiver)))
                diagnostics.Report("SHP3006", "不能通过只读接收者调用可写解构方法。", site);
            var arguments = new List<HirExpression>
            {
                mode == ParameterMode.Value ? receiver : new HirBorrowArgument(receiver, mode, location)
            };
            var outputs = new List<HirExpression>();
            foreach (var parameter in target.Parameters.Skip(1))
            {
                var variable = new VariableSymbol(frontend.nextVariable++, "<out>", parameter.Type, location);
                locals.Add(new(variable, null, location));
                var value = new HirVariable(variable, location);
                arguments.Add(new HirBorrowArgument(value, ParameterMode.Out, location));
                outputs.Add(value);
            }
            var tuple = frontend.TupleOf(outputs.Select(v => v.Type).ToArray(), new string?[count], location);
            var result = new HirNewStruct(tuple, outputs.Select((v, i) => new HirFieldInitializer(tuple.Fields[i], v)).ToArray(), location);
            return new HirDeconstruction(locals, new HirCall(target, arguments, location), result, location);
        }
    }
}
