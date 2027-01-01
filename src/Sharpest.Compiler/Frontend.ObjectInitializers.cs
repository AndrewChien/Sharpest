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
            VariableSymbol? receiver = null;
            if (initializer is not null)
                foreach (var item in initializer.Expressions)
                {
                    if (item is not AssignmentExpressionSyntax assignment || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
                    {
                        frontend.Unsupported(item, "对象初始化项需要简单成员或索引器赋值");
                        continue;
                    }
                    if (assignment.Left is ImplicitElementAccessSyntax element)
                    {
                        var setter = frontend.propertySetters.GetValueOrDefault(Join(type.FullName, "Item"));
                        var arguments = element.ArgumentList.Arguments;
                        if (setter is not { Receiver: not null, Parameters.Count: 3 } || arguments.Count != 1 ||
                            arguments[0].NameColon is not null || !arguments[0].RefKindKeyword.IsKind(SyntaxKind.None))
                        {
                            frontend.Unsupported(item, "索引初始化需要已有单个按值 int 下标的用户 setter");
                            continue;
                        }
                        var index = BindExpression(arguments[0].Expression, TypeSymbol.Int);
                        RequireType(index, TypeSymbol.Int, arguments[0]);
                        AddSetter(setter, index, assignment);
                        continue;
                    }
                    if (assignment.Left is not IdentifierNameSyntax name)
                    {
                        frontend.Unsupported(item, "对象初始化项需要简单成员名或已有 int 索引器");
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
                    CheckFieldAccessibility(field, item);
                    if (field.HasSetter || field.HasInitSetter) CheckSetterAccessibility(field, item);
                    if (field.IsReadOnly && !field.HasInitSetter) diagnostics.Report("SHP3006", "readonly 字段与仅有 get 的自动属性只能在本类型构造函数中赋值。", item);
                    initialized.Add(field.Index);
                    var value = BindExpression(assignment.Right, field.Type);
                    RequireType(value, field.Type, assignment.Right);
                    if (receiver is null) fields.Add(new(field, value));
                    else operations.Add(new HirAssign(new HirField(new HirVariable(receiver, location), field, SourceLocation.At(item))
                        { IsPropertySetTarget = field.HasSetter || field.HasInitSetter }, value, SourceLocation.At(item)));
                }
            foreach (var field in MissingFields())
                diagnostics.Report("SHP3007", $"构造 {type} 必须显式初始化拥有字段 {field.Name}。", syntax);
            HirExpression creation = type.IsStruct ? new HirNewStruct(type, fields, location, constructor)
                : new HirNewObject(type, fields, location, constructor);
            return receiver is null ? creation : new HirObjectInitialization(creation, receiver, operations, location);

            IEnumerable<FieldSymbol> MissingFields() => type.Fields.Where(f => constructor is null &&
                !f.Type.HasDefaultValue && !initialized.Contains(f.Index) && !declarationFields.Contains(f.Index));

            void AddSetter(FunctionSymbol setter, HirExpression? index, AssignmentExpressionSyntax assignment)
            {
                if (receiver is null)
                {
                    foreach (var field in MissingFields())
                        diagnostics.Report("SHP3007", $"调用用户 setter 前必须初始化拥有字段 {type}.{field.Name}；请将字段初始化项前移或使用构造函数。", assignment);
                    receiver = new(frontend.nextVariable++, "<initialized-object>", type, location);
                }
                var target = PropertyTarget(setter, new HirVariable(receiver, location), index, assignment, initializing: true);
                operations.Add(BindPropertyWrite(target, assignment, discardResult: true));
            }
        }
    }
}
