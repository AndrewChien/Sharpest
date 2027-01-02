using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private readonly Dictionary<ListTypeSymbol, FunctionSymbol> listIndexSetters = [];
    // Keep checked generic enumeration when concrete types also have intrinsic shapes.
    private readonly HashSet<SyntaxNode> listPatternConstructions = [];

    private FunctionSymbol ListIndexSetter(ListTypeSymbol list, SourceLocation location)
    {
        if (listIndexSetters.TryGetValue(list, out var existing)) return existing;
        var receiver = new VariableSymbol(nextVariable++, "this", list, location, ParameterMode.Ref);
        var index = new VariableSymbol(nextVariable++, "index", TypeSymbol.Int, location);
        var value = new VariableSymbol(nextVariable++, "value", list.ElementType, location);
        var setter = new FunctionSymbol(functions.Count, $"<set_Item:{functions.Count}>", "<ListInitializer>",
            TypeSymbol.Void, [receiver, index, value], location);
        functions.Add(setter.FullName, setter);
        listIndexSetters.Add(list, setter);
        if (!ContainsTypeParameter(list))
            listAccessorFunctions.Add(new(setter, new HirBlock([
                new HirExpressionStatement(new HirAssign(new HirIndex(new HirVariable(receiver, location),
                    new HirVariable(index, location), location), new HirVariable(value, location), location), location),
                new HirReturn(null, location)
            ], location)));
        return setter;
    }

    private sealed partial class BodyBinder
    {
        private HirExpression BindListConstruction(ListTypeSymbol list, ArgumentListSyntax? arguments,
            InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            var args = arguments?.Arguments ?? default;
            var location = SourceLocation.At(syntax);
            if (args.Count > 1 || args.Any(argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None) ||
                argument.NameColon is { Name.Identifier.ValueText: not ("capacity" or "collection") }))
            {
                diagnostics.Report("SHP3015", "List 构造接受零参数，或单个 capacity／collection 按值参数。", syntax);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            HirExpression creation = new HirNewList(list, new HirConstant(0, TypeSymbol.Int, location), location);
            if (args.Count == 1)
            {
                var argument = args[0];
                var name = argument.NameColon?.Name.Identifier.ValueText;
                var expression = argument.Expression;
                while (expression is ParenthesizedExpressionSyntax parent) expression = parent.Expression;
                if (name is null && (expression.IsKind(SyntaxKind.DefaultLiteralExpression) || expression is ImplicitObjectCreationExpressionSyntax))
                {
                    diagnostics.Report("SHP3054", "List 构造参数缺少唯一目标类型；请显式选择容量或来源类型。", argument);
                    return new HirConstant(0, TypeSymbol.Int, location);
                }
                if (IsNull(expression) || name == "collection" && expression.IsKind(SyntaxKind.DefaultLiteralExpression))
                {
                    diagnostics.Report("SHP3005", "List 构造来源不能为隐式空值；请提供有效集合或显式空视图。", argument);
                    return new HirConstant(0, TypeSymbol.Int, location);
                }
                TypeSymbol? inputContext = name == "capacity" ? TypeSymbol.Int
                    : expression is CollectionExpressionSyntax ? frontend.SpanOf(list.ElementType, true) : null;
                var input = BindExpressionCore(argument.Expression, inputContext);
                var preserved = frontend.IsConcreteGenericFunction(function) && frontend.listPatternConstructions.Contains(syntax);
                if (name != "capacity" && (preserved || input.Type is not SequenceTypeSymbol && input.Type != TypeSymbol.String &&
                    (name == "collection" || IsPatternIterationType(input.Type) &&
                        !HasConstructorArgumentConversion(input.Type, TypeSymbol.Int, argument.Expression))))
                {
                    if (frontend.IsOpenFunction(function)) frontend.listPatternConstructions.Add(syntax);
                    creation = BindPatternListConstruction(list, input, argument, location);
                }
                else if (name != "capacity" && input.Type is SequenceTypeSymbol sequence)
                {
                    if (!TupleArrayIdentity.SameElement(sequence.ElementType, list.ElementType))
                        diagnostics.Report("SHP1004", "List 构造来源与目标元素类型必须相同。", argument);
                    if (!list.ElementType.IsCopy || list.ElementType.IsBorrowedValue)
                        diagnostics.Report("SHP3057", "List 连续构造仅复制非借用 Copy 元素，不能隐式克隆拥有值。", argument);
                    var view = new HirView(frontend.SpanOf(list.ElementType, true), input, null, null, input.Location);
                    creation = new HirCollection(list, [new(view, true)], location);
                }
                else if (name == "collection" || input.Type == TypeSymbol.String)
                {
                    diagnostics.Report(input.Type == TypeSymbol.String ? "SHP3024" : "SHP3015",
                        "List 构造来源需要连续存储或静态用户枚举模式；string 需要选择编码视图。", argument);
                }
                else
                {
                    var capacity = ConvertExpression(input, argument.Expression, TypeSymbol.Int);
                    RequireType(capacity, TypeSymbol.Int, argument);
                    creation = new HirNewList(list, capacity, location);
                }
            }
            if (initializer is null) return creation;
            var receiver = new VariableSymbol(frontend.nextVariable++, "<initialized-list>", list, location);
            var target = new HirVariable(receiver, location);
            var operations = new List<HirExpression>();
            if (initializer.IsKind(SyntaxKind.CollectionInitializerExpression))
            {
                var values = new List<HirExpression>();
                foreach (var item in initializer.Expressions)
                {
                    var element = item;
                    if (item is InitializerExpressionSyntax complex)
                    {
                        if (complex.Expressions.Count != 1)
                        {
                            diagnostics.Report("SHP3015", "List 初始化器的每项需要一个元素。", item);
                            continue;
                        }
                        element = complex.Expressions[0];
                    }
                    var value = BindExpression(element, list.ElementType);
                    RequireType(value, list.ElementType, element);
                    values.Add(value);
                }
                if (creation is HirNewList fresh) return fresh with { Initializers = values };
                operations.AddRange(values.Select(value => new HirListAdd(target, value, value.Location)));
            }
            else
            {
                var capacitySeen = false;
                foreach (var item in initializer.Expressions)
                {
                    if (item is not AssignmentExpressionSyntax assignment || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
                    {
                        diagnostics.Report("SHP3015", "List 对象初始化项需要 Capacity 或单个下标的简单赋值。", item);
                        continue;
                    }
                    if (assignment.Left is IdentifierNameSyntax { Identifier.ValueText: "Capacity" })
                    {
                        if (capacitySeen) diagnostics.Report("SHP1003", "List 初始化器不能重复设置 Capacity。", item);
                        capacitySeen = true;
                        var property = PropertyTarget(frontend.ListCapacitySetter(list, SourceLocation.At(item)), target, null, item, initializing: true);
                        operations.Add(BindPropertyWrite(property, assignment, discardResult: true));
                    }
                    else if (assignment.Left is ImplicitElementAccessSyntax index)
                    {
                        var indexed = BindIndex(target, index.ArgumentList, index);
                        var value = BindExpression(assignment.Right, list.ElementType);
                        RequireType(value, list.ElementType, assignment.Right);
                        // Evaluate index and value before the indexer's bounds check.
                        if (indexed is HirIndex element)
                            operations.Add(new HirCall(frontend.ListIndexSetter(list, SourceLocation.At(item)),
                                [new HirBorrowArgument(target, ParameterMode.Ref, location), element.Index, value], SourceLocation.At(item)));
                    }
                    else diagnostics.Report("SHP3015", "List 对象初始化器只支持 Capacity 和已有下标；Count 不能赋值。", item);
                }
            }
            return new HirObjectInitialization(creation, receiver, operations, location);
        }

        private HirExpression BindPatternListConstruction(ListTypeSymbol list, HirExpression source,
            ArgumentSyntax argument, SourceLocation location)
        {
            var receiver = new VariableSymbol(frontend.nextVariable++, "<enumerated-list>", list, location);
            var target = new HirVariable(receiver, location);
            var iteration = BindPatternIteration(argument, argument.Expression, source, current =>
            {
                var site = current.Location;
                if (!TupleArrayIdentity.SameElement(current.Type, list.ElementType))
                {
                    diagnostics.Report("SHP1004", "List 枚举构造来源的 Current 与目标元素类型必须相同；需要元素转换时请使用集合表达式展开。", argument);
                    return new HirEmpty(site);
                }
                var returnedMode = current is HirCall call ? call.Function.ReturnMode : ParameterMode.Value;
                var mode = returnedMode != ParameterMode.Value && !current.Type.IsCopy ? ParameterMode.In : ParameterMode.Value;
                var item = new VariableSymbol(frontend.nextVariable++, "<current>", current.Type, site, mode);
                var initial = mode == ParameterMode.Value ? current : new HirBorrowArgument(current, mode, site);
                var value = ConvertExpression(new HirVariable(item, site), argument.Expression, list.ElementType, userConversions:false);
                RequireType(value, list.ElementType, argument);
                return new HirBlock([
                    new HirDeclare(item, initial, site),
                    new HirExpressionStatement(new HirListAdd(target, value, site), site)
                ], site);
            });
            return new HirObjectInitialization(new HirNewList(list, new HirConstant(0, TypeSymbol.Int, location), location),
                receiver, [iteration], location);
        }
    }
}
