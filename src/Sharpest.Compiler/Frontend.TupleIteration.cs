using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindForEachSource(CommonForEachStatementSyntax loop, RefTypeSyntax? reference,
            out TypeSymbol element, out ParameterMode mode)
        {
            if (!loop.AwaitKeyword.IsKind(SyntaxKind.None)) frontend.Unsupported(loop, "await foreach");
            var source = BindExpression(loop.Expression);
            element = source.Type switch
            {
                IteratorTypeSymbol iterator => iterator.ElementType,
                SequenceTypeSymbol sequence => sequence.ElementType,
                _ => TypeSymbol.Int
            };
            mode = reference is null ? ParameterMode.Value
                : reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
            if (source.Type is IteratorTypeSymbol)
            {
                if (reference is not null) frontend.Unsupported(loop, "消费迭代器的 ref foreach");
            }
            else if (source.Type is SequenceTypeSymbol)
            {
                if (reference is not null && source.Type is not SpanTypeSymbol)
                    diagnostics.Report("SHP3017", "ref foreach 需要 Span 或 ReadOnlySpan；请显式创建视图。", loop.Expression);
                if (reference is null && !element.IsCopy) mode = ParameterMode.In;
                source = MakeView(frontend.SpanOf(element, mode != ParameterMode.Ref), source, null, null, loop.Expression);
            }
            else if (source.Type == TypeSymbol.String)
                diagnostics.Report("SHP3024", "string 不隐式按 char/字节遍历；请选择 AsBytes 或显式 Unicode 标量解码。", loop.Expression);
            else diagnostics.Report("SHP3017", "foreach 需要数组、List、视图或拥有迭代器。", loop.Expression);
            return source;
        }

        private HirStatement BindTupleForEach(ForEachVariableStatementSyntax loop)
        {
            var source = BindForEachSource(loop, null, out var element, out var mode);
            var location = SourceLocation.At(loop);
            var current = new VariableSymbol(frontend.nextVariable++, "<each>", element, location,
                Mode: mode, IsIterationVariable: true);
            scope = new(scope);
            var declarations = new List<HirStatement>();
            var initializations = new List<HirStatement>();
            var snapshot = mode == ParameterMode.Value && !element.IsCopy
                ? new VariableSymbol(frontend.nextVariable++, "<deconstruct>", element, location) : current;
            BindPattern(loop.Variable, new HirVariable(snapshot, location));
            loopDepth++;
            var body = BindEmbedded(loop.Statement);
            loopDepth--;
            PopScope();
            if (snapshot != current)
                declarations.Add(new HirBlock([new HirDeclare(snapshot, new HirVariable(current, location), location), .. initializations], location));
            return new HirForEach(current, source, new HirBlock([.. declarations, body], location), location);

            void BindPattern(ExpressionSyntax pattern, HirExpression value)
            {
                if (pattern is DeclarationExpressionSyntax declaration)
                    BindDesignation(declaration.Designation, declaration.Type, value);
                else if (pattern is TupleExpressionSyntax tuple)
                    BindElements(tuple.Arguments, value, (part, item) =>
                    {
                        if (part.NameColon is not null) diagnostics.Report("SHP3052", "foreach 解构目标不能带元素名称。", part);
                        BindPattern(part.Expression, item);
                    });
                else if (pattern is IdentifierNameSyntax { Identifier.ValueText: "_" } discard && scope.Lookup("_") is null &&
                    ImplicitField("_") is null && frontend.FindMemberConstant("_", function.Container, discard) is null)
                    scope.NonlocalUses.Add("_");
                else diagnostics.Report("SHP3052", "foreach 解构需要新变量声明、嵌套或丢弃；不能赋给已有目标。", pattern);
            }

            void BindElements<T>(IReadOnlyList<T> parts, HirExpression value, Action<T, HirExpression> bind)
            {
                if (value.Type is not NamedTypeSymbol { IsTuple: true } tuple || tuple.Fields.Count != parts.Count)
                {
                    diagnostics.Report("SHP3052", "foreach 解构需要数量匹配的元组元素；用户 Deconstruct 模式尚未开放。", loop.Variable);
                    return;
                }
                for (var i = 0; i < parts.Count; i++) bind(parts[i], new HirField(value, tuple.Fields[i], location));
            }

            void BindDesignation(VariableDesignationSyntax designation, TypeSyntax syntax, HirExpression value)
            {
                if (designation is ParenthesizedVariableDesignationSyntax nested)
                {
                    BindElements(nested.Variables, value, (part, item) => BindDesignation(part, syntax, item));
                    return;
                }
                if (designation is not SingleVariableDesignationSyntax name) return;
                var type = syntax.IsVar ? value.Type : frontend.BindType(syntax, false, function.Container);
                var borrowed = mode == ParameterMode.In && !type.IsCopy;
                var initializer = borrowed ? value : ConvertExpression(value, loop.Expression, type);
                RequireType(initializer, type, syntax);
                var identifier = name.Identifier.ValueText;
                if (scope.Lookup(identifier) is not null || scope.Descendants.Contains(identifier))
                    diagnostics.Report("SHP1003", $"迭代变量 {identifier} 与当前或嵌套声明空间冲突。", name);
                if (scope.NonlocalUses.Contains(identifier))
                    diagnostics.Report("SHP1002", $"迭代变量 {identifier} 不能在声明前使用。", name);
                var variable = new VariableSymbol(frontend.nextVariable++, identifier, type, SourceLocation.At(name),
                    Mode: borrowed ? ParameterMode.In : ParameterMode.Value, IsIterationVariable: true);
                scope.Locals.TryAdd(identifier, variable);
                if (snapshot != current)
                {
                    declarations.Add(new HirDeclare(variable, null, location));
                    initializations.Add(new HirExpressionStatement(new HirAssign(new HirVariable(variable, variable.Location), initializer, location), location));
                }
                else declarations.Add(new HirDeclare(variable, borrowed ? new HirBorrowArgument(initializer, ParameterMode.In, location) : initializer, location));
            }
        }
    }
}
