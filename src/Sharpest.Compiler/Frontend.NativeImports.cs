using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private const string InteropNamespace = "System.Runtime.InteropServices";
    private readonly Dictionary<string, FunctionSymbol> nativeEntryPoints = new(StringComparer.Ordinal);

    private bool IsNativeImportAttribute(MethodDeclarationSyntax method, AttributeSyntax attribute) =>
        IsFrameworkName(method, attribute.Name.ToString(), InteropNamespace, "DllImport") ||
        IsFrameworkName(method, attribute.Name.ToString(), InteropNamespace, "DllImportAttribute");

    private void CollectNativeImport(MethodDeclarationSyntax method, NamedTypeSymbol owner)
    {
        var attributes = method.AttributeLists.SelectMany(list => list.Attributes).ToArray();
        var attribute = attributes.FirstOrDefault(attribute => IsNativeImportAttribute(method, attribute));
        if (attribute is null || attributes.Length != 1 || method.AttributeLists.Any(list => list.Target is not null) ||
            !method.Modifiers.Any(SyntaxKind.StaticKeyword) || !method.Modifiers.Any(SyntaxKind.ExternKeyword) ||
            method.Modifiers.Any(modifier => modifier.Kind() is not (SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or
                SyntaxKind.PrivateKeyword or SyntaxKind.StaticKeyword or SyntaxKind.ExternKeyword or SyntaxKind.UnsafeKeyword)) ||
            owner.IsInterface || owner.TypeArguments.Count != 0 || method.TypeParameterList is not null ||
            method.ConstraintClauses.Count != 0 || method.Body is not null || method.ExpressionBody is not null ||
            method.ExplicitInterfaceSpecifier is not null || method.ReturnType is RefTypeSyntax)
        {
            diagnostics.Report("SHP3072", "原生导入需要非泛型类型中的 static extern 方法和唯一 DllImport 属性，不允许函数体、泛型、引用返回或其他属性／修饰符。", method);
            return;
        }
        var arguments = attribute.ArgumentList?.Arguments ?? default;
        if (arguments.Count == 0 || arguments[0] is not { NameEquals: null, NameColon: null, Expression: LiteralExpressionSyntax literal } ||
            !literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            diagnostics.Report("SHP3072", "DllImport 第一个参数需要 DLL 文件名字符串字面量。", attribute);
            return;
        }
        var library = literal.Token.ValueText;
        var entry = method.Identifier.ValueText;
        bool unicode = false;
        var options = new HashSet<string>(StringComparer.Ordinal);
        foreach (var argument in arguments.Skip(1))
        {
            var optionName = argument.NameEquals?.Name.Identifier.ValueText;
            if (optionName is null || !options.Add(optionName)) { InvalidOption(argument); continue; }
            switch (optionName)
            {
                case "EntryPoint" when argument.Expression is LiteralExpressionSyntax text && text.IsKind(SyntaxKind.StringLiteralExpression):
                    entry = text.Token.ValueText; break;
                case "ExactSpelling" or "PreserveSig" when argument.Expression.IsKind(SyntaxKind.TrueLiteralExpression): break;
                case "SetLastError" when argument.Expression.IsKind(SyntaxKind.FalseLiteralExpression): break;
                case "CallingConvention" when argument.Expression is MemberAccessExpressionSyntax convention &&
                    convention.Name.Identifier.ValueText is "Cdecl" or "StdCall" or "Winapi" &&
                    IsFrameworkName(method, convention.Expression.ToString(), InteropNamespace, "CallingConvention"): break;
                case "CharSet" when argument.Expression is MemberAccessExpressionSyntax charset && charset.Name.Identifier.ValueText == "Unicode" &&
                    IsFrameworkName(method, charset.Expression.ToString(), InteropNamespace, "CharSet"): unicode = true; break;
                default: InvalidOption(argument); break;
            }
        }
        if (!library.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || library.Length <= 4 ||
            library.Any(character => !AsciiIdentifierCharacter(character) && character is not ('.' or '-')) ||
            !AsciiIdentifier(entry))
            diagnostics.Report("SHP3072", "原生导入需要不带路径的 ASCII .dll 文件名和 ASCII 标识符入口，不支持序号或名称修饰。", attribute);
        if (NativeImport.RuntimeLibrary(entry) is { } reserved && !library.Equals(reserved, StringComparison.OrdinalIgnoreCase))
            diagnostics.Report("SHP3072", $"入口 {entry} 与 Sharpest 运行库的 {reserved} 导入冲突。", attribute);
        var result = BindType(method.ReturnType, true, owner.FullName);
        var parameters = new List<VariableSymbol>();
        bool optionalSeen = false;
        foreach (var parameter in method.ParameterList.Parameters)
        {
            if (parameter.Type is null)
            {
                diagnostics.Report("SHP3072", "原生导入只支持固定类型参数，不支持 __arglist 可变参数。", parameter);
                continue;
            }
            var type = BindType(parameter.Type, false, owner.FullName);
            var modifiers = parameter.Modifiers.Where(modifier => !modifier.IsKind(SyntaxKind.ScopedKeyword)).ToArray();
            var mode = modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.InKeyword) ? ParameterMode.In
                : modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.RefKeyword) ? ParameterMode.Ref
                : modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.OutKeyword) ? ParameterMode.Out : ParameterMode.Value;
            var element = type is SpanTypeSymbol span ? span.ElementType : type;
            var supported = NativeAbi.IsStorage(element);
            var pointerOnly = BindNativePointerOnly(method, parameter);
            if (!supported || modifiers.Length != 0 && mode == ParameterMode.Value ||
                pointerOnly && type is not SpanTypeSymbol ||
                type is SpanTypeSymbol && (mode != ParameterMode.Value || parameter.Default is not null) || NativeAbi.ContainsChar(element) && !unicode)
                diagnostics.Report("SHP3072", "原生导入只支持数值／枚举／Sequential 原生结构的按值、in/ref/out 和按值 Span/ReadOnlySpan；视图不能带默认值，含 char 须显式 CharSet.Unicode。", parameter);
            var scoped = BindScopedModifier(parameter, type, mode);
            if (parameters.Any(input => input.Name == parameter.Identifier.ValueText)) diagnostics.Report("SHP1003", "参数名称重复。", parameter);
            if (parameter.Default is not null)
            {
                optionalSeen = true;
                if (mode is ParameterMode.Ref or ParameterMode.Out)
                    diagnostics.Report("SHP3050", "ref/out 参数不能声明默认值。", parameter);
            }
            else if (optionalSeen) diagnostics.Report("SHP3050", "必需参数不能出现在可选参数之后。", parameter);
            parameters.Add(new(nextVariable++, parameter.Identifier.ValueText, type, SourceLocation.At(parameter), mode)
                { IsScoped = scoped || mode != ParameterMode.Value || type is SpanTypeSymbol, NativePointerOnly = pointerOnly });
        }
        if (result != TypeSymbol.Void && !NativeAbi.IsStorage(result) || NativeAbi.ContainsChar(result) && !unicode)
            diagnostics.Report("SHP3072", "原生导入返回需要数值／枚举／Sequential 原生结构或 void；含 char 须显式 CharSet.Unicode。", method.ReturnType);
        var nameKey = Join(owner.FullName, method.Identifier.ValueText);
        if (!methodGroups.TryGetValue(nameKey, out var group)) methodGroups.Add(nameKey, group = []);
        if (group.Any(existing => SameMethodSignature(existing, parameters, 0, [])))
        {
            diagnostics.Report("SHP1003", "方法签名重复。", method);
            return;
        }
        var name = group.Count == 0 ? method.Identifier.ValueText : $"<overload:{method.Identifier.ValueText}:{group.Count}>";
        var symbol = new FunctionSymbol(functions.Count, name, owner.FullName, result, parameters, SourceLocation.At(method),
            method.Modifiers.Any(SyntaxKind.PublicKeyword) || method.Modifiers.Any(SyntaxKind.InternalKeyword))
            { SourceName = method.Identifier.ValueText, NativeImport = new(library, entry) };
        if (nativeEntryPoints.TryGetValue(entry, out var previous))
        {
            if (!library.Equals(previous.NativeImport!.Library, StringComparison.OrdinalIgnoreCase) || result != previous.ReturnType ||
                !parameters.Select(parameter => (parameter.Type, parameter.Mode, parameter.NativePointerOnly)).SequenceEqual(previous.Parameters.Select(parameter => (parameter.Type, parameter.Mode, parameter.NativePointerOnly))))
                diagnostics.Report("SHP3072", "同一原生入口必须来自同一 DLL 并使用相同 ABI 签名。", method);
        }
        else nativeEntryPoints.Add(entry, symbol);
        if (!functions.TryAdd(symbol.FullName, symbol)) diagnostics.Report("SHP1003", "成员名称重复。", method);
        else
        {
            group.Add(symbol);
            if (group.Count > 1) foreach (var member in group) member.IsOverloaded = true;
            if (optionalSeen) optionalMethods.Add(symbol, (method.ParameterList, null));
            LinkTypeMember(symbol, owner);
        }

        void InvalidOption(SyntaxNode syntax) => diagnostics.Report("SHP3072", "DllImport 选项不受支持或重复；允许 EntryPoint、ExactSpelling=true、PreserveSig=true、SetLastError=false、Unicode 与 x64 Winapi/Cdecl/StdCall。", syntax);
    }

    private bool BindNativePointerOnly(MethodDeclarationSyntax method, ParameterSyntax parameter)
    {
        var attributes = parameter.AttributeLists.SelectMany(list => list.Attributes).ToArray();
        if (attributes.Length == 0) return false;
        if (attributes.Length == 1 && parameter.AttributeLists.All(list => list.Target is null) &&
            (IsFrameworkName(method, attributes[0].Name.ToString(), InteropNamespace, "MarshalAs") ||
             IsFrameworkName(method, attributes[0].Name.ToString(), InteropNamespace, "MarshalAsAttribute")) &&
            attributes[0].ArgumentList?.Arguments is [{ NameEquals: null, NameColon: null, Expression: MemberAccessExpressionSyntax value }] &&
            value.Name.Identifier.ValueText == "LPArray" && IsFrameworkName(method, value.Expression.ToString(), InteropNamespace, "UnmanagedType"))
            return true;
        diagnostics.Report("SHP3072", "原生参数属性仅支持按值 Span/ReadOnlySpan 的 [MarshalAs(UnmanagedType.LPArray)]，显式只传地址、不传长度；不支持其他封送选项。", parameter);
        return false;
    }

    private static bool AsciiIdentifierCharacter(char value) => value is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';
    private static bool AsciiIdentifier(string value) => value.Length > 0 && value[0] is not (>= '0' and <= '9') && value.All(AsciiIdentifierCharacter);
}
