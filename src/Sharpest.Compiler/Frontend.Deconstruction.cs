using Microsoft.CodeAnalysis;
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

        private HirExpression? BindDeconstructionCall(HirExpression receiver, int count, SyntaxNode site, bool query = false)
        {
            FunctionSymbol? target = null;
            var extension = frontend.IsConcreteGenericFunction(function) && frontend.deconstructionExtensions.TryGetValue(site, out target);
            if (!extension)
            {
                target = receiver.Type is TypeParameterSymbol parameter
                    ? frontend.ResolveConstraintMethod(parameter, "Deconstruct", site)
                    : receiver.Type is NamedTypeSymbol type
                        ? frontend.functions.GetValueOrDefault(Join(type.FullName, "Deconstruct")) : null;
                if (target is null)
                {
                    target = ResolveExtensionMethod("Deconstruct", receiver.Type, site);
                    extension = target is not null;
                    if (extension && frontend.IsOpenFunction(function)) frontend.deconstructionExtensions.TryAdd(site, target!);
                }
            }
            if (RejectImplicitMethodOverloads(target, site)) return null;
            if (target is not null && frontend.genericMethods.TryGetValue(target, out var generic))
            {
                var inferred = new Dictionary<TypeParameterSymbol, TypeSymbol>();
                if (!extension || !Matches(target.Parameters[0].Type, receiver.Type, inferred) || generic.Parameters.Any(p => !inferred.ContainsKey(p)))
                {
                    diagnostics.Report("SHP3038", "解构不能从输出目标推断泛型方法；扩展方法的全部类型参数须由接收者推断。", site);
                    return null;
                }
                target = frontend.Instantiate(generic, generic.Parameters.Select(p => inferred[p]).ToArray(), site);
            }
            if (target is null || target.Receiver is null && !extension || target.ReturnType != TypeSymbol.Void ||
                target.Parameters.Count != count + 1 || extension && target.Parameters[0].Mode is ParameterMode.Ref or ParameterMode.Out ||
                target.Parameters.Skip(1).Any(p => p.Mode != ParameterMode.Out || p.Type.IsBorrowedValue))
            {
                diagnostics.Report("SHP3052", "解构需要可用的 void Deconstruct 和数量匹配的非借用 out 输出。", site);
                return null;
            }
            if (target.Container != function.Container && !target.IsAccessibleOutsideContainer)
                diagnostics.Report("SHP1006", $"无法从 {function.Container} 访问私有解构方法 {target.FullName}。", site);
            var location = SourceLocation.At(site);
            var mode = target.Parameters[0].Mode;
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
