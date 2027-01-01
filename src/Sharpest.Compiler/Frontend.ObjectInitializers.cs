using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private HirExpression BindObjectInitializers(NamedTypeSymbol type, HirCall? constructor,
            List<HirFieldInitializer> fields, HashSet<int> declarationFields,
            InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            var initialized = new HashSet<int>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            var operations = new List<HirExpression>();
            var location = SourceLocation.At(syntax);
            var objectReceiver = new VariableSymbol(frontend.nextVariable++, "<initialized-object>", type, location);
            VariableSymbol? receiver = null;
            if (initializer is not null)
                foreach (var item in initializer.Expressions)
                {
                    if (item is not AssignmentExpressionSyntax assignment || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
                    {
                        frontend.Unsupported(item, "对象初始化项需要简单成员或索引器赋值");
                        continue;
                    }
                    var arguments = (assignment.Left as ImplicitElementAccessSyntax)?.ArgumentList;
                    if (RebindConstraintSetter(new HirVariable(objectReceiver, location), (SyntaxNode?)arguments ?? assignment,
                        arguments, initializing: true) is { } rebound)
                    {
                        if (rebound is HirField auto) AddField(auto.Field, assignment);
                        else if (rebound is HirPropertyTarget target)
                            AddSetter(target.Setter, target.Indices, assignment, target.IndexEvaluationOrder);
                        continue;
                    }
                    if (assignment.Left is ImplicitElementAccessSyntax element)
                    {
                        if (!frontend.indexers.ContainsKey(type))
                        {
                            frontend.Unsupported(item, "索引初始化需要已有实例索引器的用户 setter 或 init");
                            continue;
                        }
                        var selected = BindIndexer(type, element.ArgumentList);
                        if (selected is null) continue;
                        if (selected.Value.Symbol.Setter is not { Receiver: not null } setter)
                        {
                            frontend.Unsupported(item, "索引初始化需要已有实例索引器的用户 setter 或 init");
                            continue;
                        }
                        AddSetter(setter, selected.Value.Values, assignment, selected.Value.Order);
                        continue;
                    }
                    if (assignment.Left is not IdentifierNameSyntax name)
                    {
                        frontend.Unsupported(item, "对象初始化项需要简单成员名或已有索引器");
                        continue;
                    }
                    if (!names.Add(name.Identifier.ValueText)) diagnostics.Report("SHP1003", $"重复的成员初始值 {name}。", item);
                    var field = type.Fields.SingleOrDefault(f => f.Name == name.Identifier.ValueText);
                    if (field is null)
                    {
                        if (frontend.propertySetters.GetValueOrDefault(Join(type.FullName, name.Identifier.ValueText)) is
                            { Receiver: not null, Parameters.Count: 2 } setter)
                            AddSetter(setter, null, assignment);
                        else diagnostics.Report("SHP3003", $"类型 {type} 不包含可初始化的实例字段或 setter {name}。", item);
                        continue;
                    }
                    AddField(field, assignment);
                }
            foreach (var field in MissingFields())
                diagnostics.Report("SHP3007", $"构造 {type} 必须显式初始化拥有字段 {field.Name}。", syntax);
            HirExpression creation = type.IsStruct ? new HirNewStruct(type, fields, location, constructor)
                : new HirNewObject(type, fields, location, constructor);
            return receiver is null ? creation : new HirObjectInitialization(creation, receiver, operations, location);

            IEnumerable<FieldSymbol> MissingFields() => type.Fields.Where(f => constructor is null &&
                !f.Type.HasDefaultValue && !initialized.Contains(f.Index) && !declarationFields.Contains(f.Index));

            void AddField(FieldSymbol field, AssignmentExpressionSyntax assignment)
            {
                CheckFieldAccessibility(field, assignment);
                if (field.HasSetter || field.HasInitSetter) CheckSetterAccessibility(field, assignment);
                if (field.IsReadOnly && !field.HasInitSetter) diagnostics.Report("SHP3006", "readonly 字段与仅有 get 的自动属性只能在本类型构造函数中赋值。", assignment);
                initialized.Add(field.Index);
                var value = BindExpression(assignment.Right, field.Type);
                RequireType(value, field.Type, assignment.Right);
                if (receiver is null) fields.Add(new(field, value));
                else operations.Add(new HirAssign(new HirField(new HirVariable(receiver, location), field, SourceLocation.At(assignment))
                    { IsPropertySetTarget = field.HasSetter || field.HasInitSetter }, value, SourceLocation.At(assignment)));
            }

            void AddSetter(FunctionSymbol setter, IReadOnlyList<HirExpression>? indices, AssignmentExpressionSyntax assignment, IReadOnlyList<int>? indexOrder = null)
            {
                if (receiver is null)
                {
                    foreach (var field in MissingFields())
                        diagnostics.Report("SHP3007", $"调用用户 setter 前必须初始化拥有字段 {type}.{field.Name}；请将字段初始化项前移或使用构造函数。", assignment);
                    receiver = objectReceiver;
                }
                var target = PropertyTarget(setter, new HirVariable(receiver, location), indices, assignment, initializing: true, indexEvaluationOrder: indexOrder);
                operations.Add(BindPropertyWrite(target, assignment, discardResult: true));
            }
        }
    }
}
