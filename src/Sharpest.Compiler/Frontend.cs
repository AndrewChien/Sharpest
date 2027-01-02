using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text;

namespace Sharpest.Compiler;

internal sealed partial class Frontend(DiagnosticBag diagnostics, BuildTimings? timings = null)
{
    private readonly Dictionary<string, FunctionSymbol> functions = new(StringComparer.Ordinal);
    private readonly List<(FunctionSymbol Symbol, MethodDeclarationSyntax Syntax)> declarations = [];
    private readonly Dictionary<string, TypeSymbol> types = new(StringComparer.Ordinal);
    private readonly Dictionary<TypeSymbol, ArrayTypeSymbol> arrays = [];
    private readonly Dictionary<(TypeSymbol Value, TypeSymbol? Error, bool Nullable), VariantTypeSymbol> variants = [];
    private readonly Dictionary<TypeSymbol, ListTypeSymbol> lists = [];
    private readonly Dictionary<TypeSymbol, IteratorTypeSymbol> iterators = [];
    private readonly Dictionary<(TypeSymbol Element, bool ReadOnly), SpanTypeSymbol> spans = [];
    private readonly List<(NamedTypeSymbol Symbol, TypeDeclarationSyntax Syntax)> typeDeclarations = [];
    private int nextVariable;

    public HirProgram? Bind(IEnumerable<SourceFile> sources, bool requireEntryPoint)
    {
        var roots = new List<CompilationUnitSyntax>();
        using (timings?.Measure("frontend.syntax"))
        {
            foreach (var source in sources)
            {
                var tree = CSharpSyntaxTree.ParseText(source.Text,
                    new CSharpParseOptions(LanguageVersion.CSharp12), source.Path);
                foreach (var diagnostic in tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
                    diagnostics.Report("SHP0001", diagnostic.GetMessage(), SourceLocation.At(diagnostic.Location));
                var root = tree.GetCompilationUnitRoot();
                roots.Add(root);
                foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
                    if (!directive.UnsafeKeyword.IsKind(SyntaxKind.None))
                        Unsupported(directive, "using unsafe");
                    else if (!directive.GlobalKeyword.IsKind(SyntaxKind.None) && directive.Parent is not CompilationUnitSyntax)
                        diagnostics.Report("SHP1004", "global using 必须位于编译单元，不能声明在命名空间内。", directive);
                foreach (var attribute in root.AttributeLists)
                    Unsupported(attribute, "程序集属性");
                foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true))
                    if (trivia.IsDirective)
                        diagnostics.Report("SHP0002", "当前不支持预处理指令。", SourceLocation.At(trivia.GetLocation()));
            }
        }

        CollectTopLevelStatements(roots, requireEntryPoint);
        CollectGlobalImports(roots);
        CollectUsingAliases(roots);
        CollectStaticImports(roots);
        if (diagnostics.HasErrors) return null;
        var readsConsole = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "ReadLine"));
        var readsFileText = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText is "ReadAllText" or "TryReadAllText"));
        var writesFileText = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText is "WriteAllText" or "TryWriteAllText"));
        FunctionSymbol[] entries;
        using (timings?.Measure("frontend.declarations"))
        {
            // Attribute arguments are compile-time contracts, not runtime string uses.
            var usesStrings = roots.Any(r => r.DescendantNodes(n => n is not AttributeListSyntax).Any(n =>
                n is PredefinedTypeSyntax t && t.Keyword.IsKind(SyntaxKind.StringKeyword) || n.IsKind(SyntaxKind.StringLiteralExpression) || n is InterpolatedStringExpressionSyntax ||
                n is InvocationExpressionSyntax invocation && IsNameOfSyntax(invocation)));
            var aliasesString = roots.Any(root => root.DescendantNodes().OfType<UsingDirectiveSyntax>()
                .Any(directive => directive.Alias is not null && directive.NamespaceOrType is PredefinedTypeSyntax target && target.Keyword.IsKind(SyntaxKind.StringKeyword)));
            var constructsUtf8 = roots.Any(r => r.DescendantNodes(n => n is not AttributeListSyntax).OfType<MemberAccessExpressionSyntax>().Any(m =>
                m.Name.Identifier.ValueText == "FromUtf8" && (aliasesString || m.Expression is PredefinedTypeSyntax t && t.Keyword.IsKind(SyntaxKind.StringKeyword))));
            var mentionsConsole = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText is "Console" or "ConsoleWriter"));
            var mentionsFile = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "File"));
            var mentionsFileStream = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) &&
                token.ValueText is "FileStream" or "FileMode" or "FileAccess" or "FileShare" or "SeekOrigin"));
            var mentionsStreamReader = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "StreamReader"));
            var mentionsStreamWriter = roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "StreamWriter"));
            if (usesStrings || mentionsConsole || mentionsFile || mentionsFileStream || mentionsStreamReader || mentionsStreamWriter || topLevelRoot is not null) AddRuntime("Text");
            if (constructsUtf8) AddRuntime("Utf8");
            var hasUtf8Runtime = constructsUtf8;
            CollectTypeParts(roots);
            if (diagnostics.HasErrors) return null;
            foreach (var root in roots) CollectTypes(root.Members, "");
            CollectTopLevelType();
            // Source declarations shadow the built-in facade just as they shadow metadata types.
            if (mentionsConsole && !types.ContainsKey("System.Console") && !nameOfNamespaces.Contains("System.Console"))
            {
                AddRuntime("Console");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.Buffers.Binary.BinaryPrimitives") && !nameOfNamespaces.Contains("System.Buffers.Binary.BinaryPrimitives") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "BinaryPrimitives")))
            {
                AddRuntime("BinaryPrimitives");
                CollectTypes(roots[^1].Members, "");
            }
            if (mentionsFile && !types.ContainsKey("System.IO.File") && !nameOfNamespaces.Contains("System.IO.File"))
            {
                if (readsFileText && !hasUtf8Runtime)
                {
                    AddRuntime("Utf8");
                    CollectTypes(roots[^1].Members, "");
                    hasUtf8Runtime = true;
                }
                AddRuntime("File");
                CollectTypes(roots[^1].Members, "");
            }
            var usesStreamReader = mentionsStreamReader && !types.ContainsKey("System.IO.StreamReader") && !nameOfNamespaces.Contains("System.IO.StreamReader");
            var usesStreamWriter = mentionsStreamWriter && !types.ContainsKey("System.IO.StreamWriter") && !nameOfNamespaces.Contains("System.IO.StreamWriter");
            if ((usesStreamReader || usesStreamWriter) && (types.ContainsKey("System.IO.FileStream") || nameOfNamespaces.Contains("System.IO.FileStream")))
            {
                diagnostics.Report("SHP3070", "原生文本流需要编译器提供的 System.IO.FileStream；源码同名类型不能替代其资源协议。", roots[0]);
                return null;
            }
            if ((mentionsFileStream || usesStreamReader || usesStreamWriter) && !types.ContainsKey("System.IO.FileStream") && !nameOfNamespaces.Contains("System.IO.FileStream"))
            {
                if (types.ContainsKey("System.IDisposable") || nameOfNamespaces.Contains("System.IDisposable"))
                {
                    diagnostics.Report("SHP3070", "原生 FileStream 需要编译器提供的 System.IDisposable；源码同名契约不能替代其资源释放协议。", roots[0]);
                    return null;
                }
                AddRuntime("FileStream");
                CollectTypes(roots[^1].Members, "");
            }
            if (usesStreamReader)
            {
                if (!hasUtf8Runtime)
                {
                    AddRuntime("Utf8");
                    CollectTypes(roots[^1].Members, "");
                }
                AddRuntime("StreamReader");
                CollectTypes(roots[^1].Members, "");
            }
            if (usesStreamWriter)
            {
                AddRuntime("StreamWriter");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.Array") && !nameOfNamespaces.Contains("System.Array") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "Array")))
            {
                AddRuntime("Array");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.Math") && !nameOfNamespaces.Contains("System.Math") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "Math")))
            {
                AddRuntime("Math");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.MathF") && !nameOfNamespaces.Contains("System.MathF") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "MathF")))
            {
                AddRuntime("MathF");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.BitConverter") && !nameOfNamespaces.Contains("System.BitConverter") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "BitConverter")))
            {
                AddRuntime("BitConverter");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.Numerics.BitOperations") && !nameOfNamespaces.Contains("System.Numerics.BitOperations") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "BitOperations")))
            {
                AddRuntime("BitOperations");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.IDisposable") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "IDisposable")))
            {
                AddRuntime("Disposal");
                CollectTypes(roots[^1].Members, "");
                disposableInterface = (NamedTypeSymbol)types["System.IDisposable"];
            }
            if (!types.ContainsKey("System.Collections.Generic.IComparer`1") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "IComparer")))
            {
                AddRuntime("Comparison");
                CollectTypes(roots[^1].Members, "");
            }
            if (!types.ContainsKey("System.IComparable`1") &&
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "IComparable")))
            {
                AddRuntime("Comparable");
                CollectTypes(roots[^1].Members, "");
            }
            var usesSpanSplit = roots.Any(root => root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Any(call => call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Split" or "SplitAny" } or
                    MemberBindingExpressionSyntax { Name.Identifier.ValueText: "Split" or "SplitAny" }));
            var positionViewArguments = roots.SelectMany(root => root.DescendantNodes().OfType<InvocationExpressionSyntax>())
                .Where(call => call.ArgumentList.Arguments.Count == 1 && call.Expression is
                    (MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AsSpan" } or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "AsSpan" }))
                .Select(call => call.ArgumentList.Arguments[0].NameColon?.Name.Identifier.ValueText).ToArray();
            var usesRangeValues = usesSpanSplit || positionViewArguments.Any(name => name is null or "range") ||
                roots.Any(root => root.DescendantNodes().OfType<RangeExpressionSyntax>().Any(NeedsPositionValue) ||
                root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "Range"));
            if ((usesRangeValues || positionViewArguments.Any(name => name is null or "startIndex") || roots.Any(root => root.DescendantNodes().OfType<PrefixUnaryExpressionSyntax>()
                .Any(node => node.IsKind(SyntaxKind.IndexExpression) && NeedsPositionValue(node)) ||
                root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "Index"))) &&
                !types.ContainsKey("System.Index") && !nameOfNamespaces.Contains("System.Index"))
            {
                AddRuntime("Index");
                CollectTypes(roots[^1].Members, "");
                indexValueType = (NamedTypeSymbol)types["System.Index"];
            }
            if (usesRangeValues && indexValueType is not null && !types.ContainsKey("System.Range") && !nameOfNamespaces.Contains("System.Range"))
            {
                AddRuntime("Range");
                CollectTypes(roots[^1].Members, "");
                rangeValueType = (NamedTypeSymbol)types["System.Range"];
            }
            if ((usesSpanSplit || roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "StringSplitOptions"))) &&
                !types.ContainsKey("System.StringSplitOptions") && !nameOfNamespaces.Contains("System.StringSplitOptions"))
            {
                AddRuntime("StringSplitOptions");
                CollectTypes(roots[^1].Members, "");
                splitOptionsType = (EnumTypeSymbol)types["System.StringSplitOptions"];
            }
            if (usesSpanSplit && rangeValueType is not null && splitOptionsType is not null)
            {
                AddRuntime("SpanSplit");
                CollectTypes(roots[^1].Members, "");
                hasSpanSplitRuntime = true;
            }
            if (!types.ContainsKey("System.IEquatable`1") &&
                (typeDeclarations.Any(declaration => declaration.Symbol.IsReadOnlyRecord) ||
                roots.Any(root => root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "IEquatable"))))
            {
                AddRuntime("Equality");
                CollectTypes(roots[^1].Members, "");
            }
            ValidateNamespaceImports(roots);
            ValidateUsingAliases(roots);
            ValidateStaticImports(roots);
            if (diagnostics.HasErrors) return null;
            BindDelegateSignatures();
            for (var index = 0; index < typeDeclarations.Count; index++)
                CollectMemberConstants(typeDeclarations[index].Symbol, typeDeclarations[index].Syntax);
            BindEnumMembers();
            BindMemberConstants();
            for (var index = 0; index < typeDeclarations.Count; index++)
            {
                var (symbol, syntax) = typeDeclarations[index]; EnsureFields(symbol, syntax);
            }
            if (diagnostics.HasErrors) return null;
            typeFieldsReady = true;
            CheckTypeLayouts();
            if (diagnostics.HasErrors) return null;
            CheckNativeLayouts();
            if (diagnostics.HasErrors) return null;
            // All field declarations are complete before deciding which records are Copy.
            for (var index = 0; index < typeDeclarations.Count; index++)
                EnsureRecordEqualityInterface(typeDeclarations[index].Symbol, typeDeclarations[index].Syntax);
            CheckTypeArguments();
            if (diagnostics.HasErrors) return null;
            CheckRefStructFields();
            if (diagnostics.HasErrors) return null;
            for (var index = 0; index < typeDeclarations.Count; index++)
            {
                var (symbol, syntax) = typeDeclarations[index];
                if (collectedMethods.Add(symbol)) InTypeContext(symbol, () =>
                { foreach (var method in TypeMembers(syntax).OfType<MethodDeclarationSyntax>()) CollectMethod(method, symbol); });
            }
            for (var index = 0; index < typeDeclarations.Count; index++)
            {
                var (symbol, syntax) = typeDeclarations[index];
                if (collectedGetters.Add(symbol)) InTypeContext(symbol, () =>
                { foreach (var property in TypeMembers(syntax).OfType<BasePropertyDeclarationSyntax>()) CollectGetter(property, symbol); });
            }
            for (var index = 0; index < typeDeclarations.Count; index++)
            {
                var (symbol, syntax) = typeDeclarations[index];
                if (collectedConstructors.Add(symbol)) InTypeContext(symbol, () =>
                { foreach (var constructor in TypeMembers(syntax).OfType<ConstructorDeclarationSyntax>()) CollectConstructor(constructor, symbol); });
            }
            for (var index = 0; index < typeDeclarations.Count; index++)
                CollectOperators(typeDeclarations[index].Symbol, typeDeclarations[index].Syntax);
            genericMembersReady = true;
            for (var index = 0; index < typeDeclarations.Count; index++)
            { var (symbol, syntax) = typeDeclarations[index]; EnsureMembers(symbol, syntax); }
            foreach (var (symbol, _) in typeDeclarations.Where(t => t.Symbol.IsRefLike))
                if (!constructors.ContainsKey(symbol))
                    diagnostics.Report("SHP3034", "ref struct 需要显式构造函数。", symbol.Location);
            CheckInterfaceDeclarations();
            BindRecordDefaults();
            BindMethodDefaults();
            if (diagnostics.HasErrors) return null;
            DeclareRecordMembers();
            entries = functions.Values.Where(f => !f.IsErasedPartial && f.NativeImport is null && !interfaceMethods.Contains(f) && f.SourceName == "Main" && f.TypeArguments.Count == 0 && !genericTypeOwners.ContainsKey(f.Container) && f.Receiver is null && f.ReturnMode == ParameterMode.Value &&
                (f.Parameters.Count == 0 || f.Parameters is [{ Mode: ParameterMode.Value, Type: ArrayTypeSymbol { ElementType: StringTypeSymbol } }]) &&
                (f.ReturnType == TypeSymbol.Int || f.ReturnType == TypeSymbol.Void)).ToArray();
            if (topLevelRoot is not null) entries = [DeclareTopLevelEntry()];
            if (requireEntryPoint && entries.Length != 1)
            {
                diagnostics.Report("SHP1001", "程序必须且只能包含一个 static int/void Main() 或 Main(string[] args)，入口不能为泛型。",
                    declarations.FirstOrDefault().Symbol?.Location ?? new SourceLocation("<program>", 1, 1));
                return null;
            }
        }

        using var bodyTiming = timings?.Measure("frontend.bodies");
        var bodies = new List<HirFunction>();
        var bound = new HashSet<FunctionSymbol>(ReferenceEqualityComparer.Instance);
        if (topLevelEntry is not null)
        {
            bodies.Add(new(topLevelEntry, new BodyBinder(this, diagnostics, topLevelEntry).BindTopLevel()));
            bound.Add(topLevelEntry);
        }
        BindPending(concrete: false);
        if (!diagnostics.HasErrors && (genericMethods.Count != 0 || genericTypes.Count != 0))
        {
            using (timings?.Measure("frontend.generic-template-analysis"))
            {
                var templates = new HirProgram(bodies, null, types.Values.OfType<NamedTypeSymbol>().ToArray());
                BorrowReturns.Check(templates, diagnostics);
                if (!diagnostics.HasErrors)
                {
                    var lowered = Lowering.Lower(templates, diagnostics);
                    DefiniteAssignment.Check(lowered, diagnostics);
                    SourceOwnership.Check(lowered, diagnostics);
                }
            }
            if (diagnostics.HasErrors) return null;
            bodies.RemoveAll(body => IsOpenFunction(body.Symbol));
            BindPending(concrete: true);
            foreach (var symbol in functions.Values.Where(symbol => symbol.GenericTemplate is not null))
            {
                var contract = symbol.BorrowReturnSources;
                symbol.GenericTemplate = null;
                symbol.BorrowReturnSources = contract;
            }
        }
        if (genericTypes.Count != 0)
        {
            CheckTypeLayouts(); CheckRefStructFields();
        }
        void BindPending(bool concrete)
        {
            int before;
            do
            {
                before = bound.Count;
                BindMethodDefaults();
                for (var index = 0; index < declarations.Count; index++)
                {
                    var (symbol, syntax) = declarations[index];
                    if (ShouldBind(symbol)) bodies.Add(BindMethodBody(symbol, syntax));
                }
                for (var index = 0; index < localFunctionInstances.Count; index++)
                {
                    var (symbol, context) = localFunctionInstances[index];
                    if (ShouldBind(symbol)) bodies.Add(BindLocalFunctionBody(symbol, context));
                }
                for (var index = 0; index < propertyDeclarations.Count; index++)
                {
                    var (symbol, syntax) = propertyDeclarations[index];
                    if (!ShouldBind(symbol)) continue;
                    InFunctionContext(symbol, () =>
                    {
                        var binder = new BodyBinder(this, diagnostics, symbol);
                        bool setter = symbol.Name.StartsWith("<set_", StringComparison.Ordinal);
                        var accessor = syntax.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(setter
                            ? initSetters.Contains(symbol) ? SyntaxKind.InitAccessorDeclaration : SyntaxKind.SetAccessorDeclaration : SyntaxKind.GetAccessorDeclaration));
                        var body = accessor?.Body is { } block ? binder.BindBlock(block, newScope: false)
                            : binder.BindExpressionBody((GetterExpression(syntax) ?? accessor!.ExpressionBody)!.Expression);
                        bodies.Add(new(symbol, body));
                    });
                }
                for (var index = 0; index < operatorDeclarations.Count; index++)
                {
                    var (symbol, syntax) = operatorDeclarations[index];
                    if (ShouldBind(symbol)) InFunctionContext(symbol, () =>
                        bodies.Add(new(symbol, syntax.Body is not null
                            ? new BodyBinder(this, diagnostics, symbol).BindBlock(syntax.Body, newScope: false)
                            : new BodyBinder(this, diagnostics, symbol).BindExpressionBody(syntax.ExpressionBody!.Expression))));
                }
                for (var index = 0; index < conversionDeclarations.Count; index++)
                {
                    var (symbol, syntax) = conversionDeclarations[index];
                    if (ShouldBind(symbol)) InFunctionContext(symbol, () =>
                        bodies.Add(new(symbol, syntax.Body is not null
                            ? new BodyBinder(this, diagnostics, symbol).BindBlock(syntax.Body, newScope: false)
                            : new BodyBinder(this, diagnostics, symbol).BindExpressionBody(syntax.ExpressionBody!.Expression))));
                }
                for (var index = 0; index < constructorDeclarations.Count; index++)
                {
                    var (symbol, syntax) = constructorDeclarations[index];
                    if (ShouldBind(symbol)) InFunctionContext(symbol, () =>
                        bodies.Add(new(symbol, new BodyBinder(this, diagnostics, symbol).BindConstructor(syntax))));
                }
                for (var index = 0; index < initializerDeclarations.Count; index++)
                {
                    var (symbol, syntax) = initializerDeclarations[index];
                    if (ShouldBind(symbol)) InFunctionContext(symbol, () =>
                        bodies.Add(new(symbol, new BodyBinder(this, diagnostics, symbol).BindExpressionBody(syntax))));
                }
                for (var index = 0; index < recordFunctions.Count; index++)
                {
                    var body = recordFunctions[index];
                    if (ShouldBind(body.Symbol)) bodies.Add(body);
                }
                for (var index = 0; index < spanTrimFunctions.Count; index++)
                {
                    var body = spanTrimFunctions[index];
                    if (ShouldBind(body.Symbol)) bodies.Add(body);
                }
                for (var index = 0; index < sequenceCompareFunctions.Count; index++)
                {
                    var body = sequenceCompareFunctions[index];
                    if (ShouldBind(body.Symbol)) bodies.Add(body);
                }
                for (var index = 0; index < spanSequenceSearchFunctions.Count; index++)
                {
                    var body = spanSequenceSearchFunctions[index];
                    if (ShouldBind(body.Symbol)) bodies.Add(body);
                }
                for (var index = 0; index < spanAffixFunctions.Count; index++)
                {
                    var body = spanAffixFunctions[index];
                    if (ShouldBind(body.Symbol)) bodies.Add(body);
                }
                for (var index = 0; index < listAccessorFunctions.Count; index++)
                {
                    var body = listAccessorFunctions[index];
                    if (ShouldBind(body.Symbol)) bodies.Add(body);
                }
                for (var index = 0; index < nestedFunctions.Count; index++)
                {
                    var body = nestedFunctions[index];
                    if (ShouldBind(body.Symbol)) bodies.Add(body);
                }
            } while (!diagnostics.HasErrors && before != bound.Count);

            bool ShouldBind(FunctionSymbol symbol)
            {
                if (symbol.IsErasedPartial || bound.Contains(symbol) || (concrete ? IsOpenFunction(symbol) : IsConcreteGenericFunction(symbol))) return false;
                bound.Add(symbol); return true;
            }
        }
        foreach (var element in arrays.Values.Cast<SequenceTypeSymbol>().Concat(spans.Values).Concat(lists.Values).Select(s => s.ElementType)
            .Concat(iterators.Values.Select(i => i.ElementType)))
            if (element is SpanTypeSymbol or ListTypeSymbol or IteratorTypeSymbol or NamedTypeSymbol { IsStatic: true } or NamedTypeSymbol { IsRefLike: true })
                diagnostics.Report("SHP3012", "当前连续存储的元素需要标量、拥有数组或非静态 class/struct；视图、List 和迭代器元素尚未开放。",
                    declarations.FirstOrDefault().Symbol?.Location ?? new SourceLocation("<program>", 1, 1));
        foreach (var variant in variants.Values.Where(variant => !ContainsTypeParameter(variant)))
        {
            try { _ = TargetLayout.Get(variant); }
            catch (Exception error) when (error is ArgumentException or OverflowException)
            {
                diagnostics.Report("SHP3002", $"无法计算 {variant} 的有限布局：{error.Message}",
                    declarations.FirstOrDefault().Symbol?.Location ?? new SourceLocation("<program>", 1, 1));
            }
        }
        return diagnostics.HasErrors ? null : new(bodies, requireEntryPoint ? entries[0] : null, types.Values.OfType<NamedTypeSymbol>().Where(t => !t.IsInterface && !ContainsTypeParameter(t)).ToArray());

        void AddRuntime(string name)
        {
            using var stream = typeof(Frontend).Assembly.GetManifestResourceStream($"Sharpest.Compiler.{name}.sp")!;
            using var reader = new StreamReader(stream);
            var source = reader.ReadToEnd().Replace("namespace Sharpest.Text", "namespace Sharpest.CompilerRuntime.Text");
            var root = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12),
                $"<sharpest-runtime>/{name}.sp").GetCompilationUnitRoot();
            roots.Add(root);
            if (name == "Array") arrayAlgorithmDeclarations.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(method => method.Identifier.ValueText is "Reverse" or "Sort" or "BinarySearch" or "IndexOf" or "LastIndexOf" or "Fill" or "Clear" or "ConvertAll" or "ForEach" or "Copy" ||
                    ArrayPredicateKind(method.Identifier.ValueText) is not null));
            if (name == "Console")
            {
                // Omit the input declaration when it is not named, so output-only programs
                // do not acquire a buffered input runtime merely by importing the facade.
                if (!readsConsole)
                {
                    root = root.RemoveNodes(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                        .Where(method => method.Identifier.ValueText == "ReadLine"), SyntaxRemoveOptions.KeepNoTrivia)!;
                    root = CSharpSyntaxTree.Create(root, new CSharpParseOptions(LanguageVersion.CSharp12),
                        "<sharpest-runtime>/Console.sp").GetCompilationUnitRoot();
                    roots[^1] = root;
                }
                consoleWriteDeclarations.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                    .Where(method => method.Identifier.ValueText == "Write"));
                consoleReadDeclarations.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                    .Where(method => method.Identifier.ValueText == "ReadLine"));
            }
            if (name == "File")
            {
                root = root.RemoveNodes(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                    .Where(method => !readsFileText && method.Identifier.ValueText is ("ReadAllText" or "TryReadAllText") ||
                        !writesFileText && method.Identifier.ValueText is ("WriteAllText" or "TryWriteAllText")), SyntaxRemoveOptions.KeepNoTrivia)!;
                root = CSharpSyntaxTree.Create(root, new CSharpParseOptions(LanguageVersion.CSharp12),
                    "<sharpest-runtime>/File.sp").GetCompilationUnitRoot();
                roots[^1] = root;
            }
            if (name is "File" or "FileStream" or "StreamReader" or "StreamWriter") fileGuards.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(method => method.Identifier.ValueText == "Check"));
            if (name == "BitConverter") bitCastDeclarations.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>());
            if (name == "BinaryPrimitives") bitCastDeclarations.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(method => method.Identifier.ValueText is "SingleBits" or "SingleFromBits" or "DoubleBits" or "DoubleFromBits"));
            if (name == "BitOperations") bitOperationsDeclarations.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>());
            if (name is "Index" or "Range") indexRangeGuards.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(method => method.Identifier.ValueText is "CheckValue" or "CheckLength"));
            if (name == "SpanSplit") splitOptionGuards.UnionWith(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(method => method.Identifier.ValueText == "CheckOptions"));
        }
    }

    private void CollectTypes(SyntaxList<MemberDeclarationSyntax> members, string prefix)
    {
        foreach (var member in members)
        {
            switch (member)
            {
                case GlobalStatementSyntax: break;
                case DelegateDeclarationSyntax callable:
                    CollectDelegate(callable, prefix);
                    break;
                case RecordDeclarationSyntax record:
                    CollectRecord(record, prefix);
                    break;
                case BaseNamespaceDeclarationSyntax ns:
                    CollectNameOfNamespace(Join(prefix, NamespaceName(ns.Name)));
                    CollectTypes(ns.Members, Join(prefix, NamespaceName(ns.Name)));
                    break;
                case TypeDeclarationSyntax type when type is ClassDeclarationSyntax or StructDeclarationSyntax or InterfaceDeclarationSyntax:
                    if (TypeParts(type)[0] != type) break;
                    var isStruct = type is StructDeclarationSyntax;
                    foreach (var part in TypeParts(type))
                    {
                        if (part.ParameterList is not null)
                            Unsupported(part, "主构造函数");
                        if (part.TypeParameterList is null && part.ConstraintClauses.Count != 0)
                            diagnostics.Report("SHP3038", "非泛型类型不能声明类型参数约束。", part);
                        if (part != type && part.TypeParameterList is not null)
                            _ = CollectTypeParameters(part.TypeParameterList, part.ConstraintClauses);
                        CheckModifiers(part.Modifiers, part, part is InterfaceDeclarationSyntax ? [SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword] : isStruct
                            ? [SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.ReadOnlyKeyword, SyntaxKind.RefKeyword]
                            : [SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.StaticKeyword, SyntaxKind.SealedKeyword]);
                    }
                    var typeParameters = type.TypeParameterList is null ? [] : CollectTypeParameters(type.TypeParameterList, TypeConstraints(type));
                    var fullName = Join(prefix, type.Identifier.ValueText) + (typeParameters.Count == 0 ? "" : "<" + string.Join(",", typeParameters) + ">");
                    var symbol = new NamedTypeSymbol(types.Count, type.Identifier.ValueText, fullName,
                        isStruct, TypeHasModifier(type, SyntaxKind.StaticKeyword), SourceLocation.At(type))
                        { IsInterface = type is InterfaceDeclarationSyntax, TypeArguments = typeParameters, IsReadOnlyStruct = isStruct && TypeHasModifier(type, SyntaxKind.ReadOnlyKeyword),
                          IsRefLike = isStruct && TypeHasModifier(type, SyntaxKind.RefKeyword) };
                    var typeKey = Join(prefix, type.Identifier.ValueText) + (typeParameters.Count == 0 ? "" : "`" + typeParameters.Count);
                    if (!types.TryAdd(typeKey, symbol)) diagnostics.Report("SHP1003", $"重复的类型 {fullName}。", type);
                    else
                    {
                        typeDeclarations.Add((symbol, type));
                        if (typeParameters.Count != 0)
                        {
                            var definition = new GenericType(symbol, type, typeParameters);
                            genericTypes.Add(symbol, definition); genericTypeOwners.Add(fullName, symbol);
                            genericTypeInstances.Add(new(definition, typeParameters), symbol);
                            if (TypeMembers(type).OfType<EnumDeclarationSyntax>().Any()) Unsupported(type, "泛型类型内的嵌套枚举");
                        }
                    }
                    foreach (var nested in TypeMembers(type).OfType<EnumDeclarationSyntax>()) CollectEnum(nested, fullName, nested: true);
                    foreach (var nested in TypeMembers(type).OfType<DelegateDeclarationSyntax>()) CollectDelegate(nested, fullName);
                    break;
                case EnumDeclarationSyntax enumeration:
                    CollectEnum(enumeration, prefix, nested: false);
                    break;
                default:
                    Unsupported(member, member.Kind().ToString());
                    break;
            }
        }
    }

    private void CollectFields(NamedTypeSymbol symbol, TypeDeclarationSyntax syntax)
    {
        if (symbol.IsInterface)
        {
            foreach (var member in TypeMembers(syntax).Where(m => m is not (MethodDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax or OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax)))
                Unsupported(member, "接口当前需要无函数体的方法、getter 或 static abstract 运算符；嵌套类型等成员尚未开放");
            return;
        }
        if (symbol.IsReadOnlyRecord)
        {
            CollectRecordProperties(symbol, (RecordDeclarationSyntax)syntax);
            return;
        }
        var fields = new List<FieldSymbol>();
        var names = TypeMembers(syntax).Select(m => m switch { MethodDeclarationSyntax method => method.Identifier.ValueText,
            PropertyDeclarationSyntax property => property.Identifier.ValueText, _ => null }).Where(n => n is not null).ToHashSet(StringComparer.Ordinal);
        names.UnionWith(memberConstants[symbol].Keys);
        foreach (var enumeration in TypeMembers(syntax).OfType<EnumDeclarationSyntax>())
            if (!names.Add(enumeration.Identifier.ValueText)) diagnostics.Report("SHP1003", "枚举名称与其他成员冲突。", enumeration);
        foreach (var member in TypeMembers(syntax))
        {
            if (IsConstantField(member)) continue;
            if (member is PropertyDeclarationSyntax property && IsAutoPropertySyntax(property))
            {
                CollectAutoProperty(symbol, property, fields);
                continue;
            }
            if (member is MethodDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax or EnumDeclarationSyntax or DelegateDeclarationSyntax or ConstructorDeclarationSyntax or OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax) continue;
            if (member is not FieldDeclarationSyntax field)
            {
                Unsupported(member, "构造函数、属性或嵌套类型");
                continue;
            }
            if (symbol.IsStatic || field.AttributeLists.Count != 0)
                Unsupported(field, "静态类字段或字段属性");
            CheckModifiers(field.Modifiers, field, SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword, SyntaxKind.ReadOnlyKeyword);
            if (symbol.IsReadOnly && !field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword))
                diagnostics.Report("SHP3033", "readonly struct 的实例字段必须声明 readonly。", field);
            var fieldType = BindType(field.Declaration.Type, false, symbol.FullName);
            if (fieldType.IsBorrowedValue && !symbol.IsRefLike)
                diagnostics.Report("SHP3013", "借用值只能存储在受检查的 ref struct 中。", field);
            foreach (var item in field.Declaration.Variables)
            {
                if (!names.Add(item.Identifier.ValueText)) diagnostics.Report("SHP1003", $"重复的成员 {item.Identifier.ValueText}。", item);
                fields.Add(new(fields.Count, item.Identifier.ValueText, fieldType, symbol,
                    field.Modifiers.Any(SyntaxKind.PublicKeyword) || field.Modifiers.Any(SyntaxKind.InternalKeyword), SourceLocation.At(item),
                    IsReadOnly: field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)));
                if (item.Initializer is not null) memberInitializerSyntax.Add(fields[^1], item.Initializer.Value);
            }
        }
        symbol.Fields = fields;
    }

    private void CollectMethod(MethodDeclarationSyntax method, NamedTypeSymbol declaringType, GenericBinding? genericBinding = null)
    {
        if (method.Modifiers.Any(SyntaxKind.ExternKeyword) || method.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => IsNativeImportAttribute(method, attribute)))
        {
            CollectNativeImport(method, declaringType);
            return;
        }
        if (method.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            PreparePartialMethods(declaringType);
            if (partialImplementations.Contains(method)) return;
        }
        if (method.TypeParameterList is not null && genericBinding is null)
        {
            CollectGenericMethod(method, declaringType);
            return;
        }
        if (method.TypeParameterList is null && method.ConstraintClauses.Count != 0)
            diagnostics.Report("SHP3038", "非泛型方法不能声明类型参数约束。", method);
        var container = declaringType.FullName;
        var isStatic = method.Modifiers.Any(SyntaxKind.StaticKeyword);
        var (receiverReadOnly, noInlining) = BindMemberAttributes(method, isStatic);
        if (partialMethodBodies.GetValueOrDefault(method) is { } implementation)
        {
            var attributes = BindMemberAttributes(implementation, isStatic);
            if (receiverReadOnly && attributes.ReadOnly || noInlining && attributes.NoInlining)
                Unsupported(implementation, "partial 方法的同一受支持属性不能在定义与实现中重复声明");
            receiverReadOnly |= attributes.ReadOnly;
            noInlining |= attributes.NoInlining;
        }
        var explicitReadOnly = method.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
        if (explicitReadOnly && (isStatic || !declaringType.IsStruct)) Unsupported(method, "readonly 方法仅用于 struct 实例");
        var readOnly = receiverReadOnly || explicitReadOnly || declaringType.IsReadOnly && !isStatic;
        if (!isStatic && declaringType.IsStatic) Unsupported(method, "静态类中的实例方法");
        if (declaringType.IsInterface && noInlining) Unsupported(method, "接口签名上的 NoInlining");
        if (declaringType.IsInterface && isStatic && !method.Modifiers.Any(SyntaxKind.AbstractKeyword))
            diagnostics.Report("SHP3040", "静态接口方法须声明为无函数体的 static abstract。", method);
        CheckModifiers(method.Modifiers, method, declaringType.IsInterface ? [SyntaxKind.PublicKeyword, SyntaxKind.AbstractKeyword, SyntaxKind.StaticKeyword, SyntaxKind.NewKeyword] : IsRecordToString(method) && declaringType.IsReadOnlyRecord
            ? [SyntaxKind.PublicKeyword, SyntaxKind.OverrideKeyword]
            : [SyntaxKind.PublicKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.InternalKeyword, SyntaxKind.StaticKeyword, SyntaxKind.ReadOnlyKeyword]);
        if ((declaringType.IsInterface ? method.Body is not null || method.ExpressionBody is not null : method.Body is null && method.ExpressionBody is null && !partialMethodBodies.ContainsKey(method)) || method.ExplicitInterfaceSpecifier is not null)
        {
            Unsupported(method, "泛型、属性、外部方法或显式接口实现");
            return;
        }
        var returnReference = method.ReturnType as RefTypeSyntax;
        var returnMode = returnReference is null ? ParameterMode.Value :
            returnReference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
        var resultType = BindType(returnReference?.Type ?? method.ReturnType, allowVoid: returnReference is null, container);
        if (resultType.IsBorrowedValue && returnMode != ParameterMode.Value)
            diagnostics.Report("SHP3013", "视图按值返回；ref 视图句柄返回尚未开放。", method);
        var parameters = new List<VariableSymbol>();
        var receiver = isStatic ? null : new VariableSymbol(nextVariable++, "this", declaringType,
            SourceLocation.At(method.Identifier.GetLocation()), readOnly ? ParameterMode.In : ParameterMode.Ref);
        if (receiver is not null) parameters.Add(receiver);
        var extension = method.ParameterList.Parameters.Any(p => p.Modifiers.Any(SyntaxKind.ThisKeyword));
        if (extension && (!isStatic || !declaringType.IsStatic || declaringType.TypeArguments.Count != 0 ||
            method.Parent?.Parent is not (CompilationUnitSyntax or BaseNamespaceDeclarationSyntax) ||
            !method.ParameterList.Parameters[0].Modifiers.Any(SyntaxKind.ThisKeyword)))
            diagnostics.Report("SHP3054", "扩展方法需要非嵌套、非泛型 static class 中的 static 方法，this 只能修饰首个参数。", method);
        bool optionalSeen = false;
        foreach (var parameter in method.ParameterList.Parameters)
        {
            var modifiers = parameter.Modifiers.Where(m => !m.IsKind(SyntaxKind.ThisKeyword) && !m.IsKind(SyntaxKind.ParamsKeyword) && !m.IsKind(SyntaxKind.ScopedKeyword)).ToArray();
            var mode = modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.InKeyword)
                ? ParameterMode.In : modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.RefKeyword)
                    ? ParameterMode.Ref : modifiers.Length == 1 && modifiers[0].IsKind(SyntaxKind.OutKeyword)
                        ? ParameterMode.Out : ParameterMode.Value;
            if ((modifiers.Length != 0 && mode == ParameterMode.Value) || parameter.AttributeLists.Count != 0)
                Unsupported(parameter, "in/ref/out 之外的参数修饰符或属性");
            if (parameter.Modifiers.Any(SyntaxKind.ThisKeyword) &&
                (parameter != method.ParameterList.Parameters[0] || parameter.Modifiers.Count(m => m.IsKind(SyntaxKind.ThisKeyword)) != 1 ||
                    mode == ParameterMode.Out || parameter.Default is not null))
                diagnostics.Report("SHP3054", "扩展接收者只允许首个非可选的按值、in 或 ref 参数。", parameter);
            if (parameter.Default is not null)
            {
                optionalSeen = true;
                if (mode is ParameterMode.Ref or ParameterMode.Out)
                    diagnostics.Report("SHP3050", "ref/out 参数不能声明默认值。", parameter);
            }
            else if (optionalSeen && !parameter.Modifiers.Any(SyntaxKind.ParamsKeyword))
                diagnostics.Report("SHP3050", "必需参数不能出现在可选参数之后。", parameter);
            if (parameters.Any(p => p.Name == parameter.Identifier.ValueText))
                diagnostics.Report("SHP1003", "参数名称重复。", parameter);
            var parameterType = BindType(parameter.Type!, allowVoid: false, container);
            parameters.Add(new(nextVariable++, parameter.Identifier.ValueText, parameterType, SourceLocation.At(parameter), mode)
                { IsParams = BindParamsModifier(parameter, parameterType), IsScoped = BindScopedModifier(parameter, parameterType, mode) });
        }
        foreach (var parameter in parameters.Where(p => p.Type.IsBorrowedValue && p.Mode != ParameterMode.Value && p != receiver))
            diagnostics.Report("SHP3013", "视图参数按值重借用；in/ref/out 视图句柄参数尚未开放。", parameter.Location);
        var sourceName = method.Identifier.ValueText;
        var explicitParameters = declaringType.IsReadOnlyRecord && declaringType.GenericDefinition is null
            ? parameters.Skip(receiver is null ? 0 : 1).ToArray() : [];
        var recordDeconstruct = declaringType.IsReadOnlyRecord && declaringType.GenericDefinition is null &&
            MatchesRecordDeconstruct(declaringType, method, explicitParameters);
        if (recordDeconstruct && (receiver is null || !method.Modifiers.Any(SyntaxKind.PublicKeyword) ||
            resultType != TypeSymbol.Void || returnMode != ParameterMode.Value || explicitParameters.Any(p => p.Mode != ParameterMode.Out)))
        {
            diagnostics.Report("SHP3028", "完整位置 Deconstruct 必须是 public 实例 void 方法，参数须按位置类型全部声明为 out。", method);
            return;
        }
        var groupName = Join(container, sourceName);
        if (!methodGroups.TryGetValue(groupName, out var group)) methodGroups.Add(groupName, group = []);
        if (declaringType.IsReadOnlyRecord && declaringType.GenericDefinition is null &&
            ReplacesRecordMember(declaringType, method, explicitParameters))
        {
            diagnostics.Report("SHP1003", "精确替换记录合成成员尚未开放；请使用不同签名的重载。", method);
            return;
        }
        if (declaringType.GenericDefinition is null && group.Any(existing =>
            SameMethodSignature(existing, parameters, receiver is null ? 0 : 1, genericBinding?.Arguments ?? [])))
        {
            diagnostics.Report("SHP1003", "方法签名重复；返回类型、参数名称、默认值、接收者及 in/ref/out 之间的差异不能区分签名。", method);
            return;
        }
        var internalName = group.Count == 0 ? genericBinding?.InstanceName ?? sourceName : $"<overload:{sourceName}:{group.Count}>";
        var symbol = new FunctionSymbol(functions.Count, internalName, container,
            resultType, parameters, SourceLocation.At(method),
            method.Modifiers.Any(SyntaxKind.PublicKeyword) || method.Modifiers.Any(SyntaxKind.InternalKeyword), returnMode)
            { Receiver = receiver, NoInlining = noInlining, SourceName = sourceName,
                TypeArguments = genericBinding?.Arguments ?? [], GenericTemplate = genericBinding?.Definition?.Symbol, IsErasedPartial = IsErasedPartial(method) };
        if (declaringType.IsInterface)
        {
            interfaceMethods.Add(symbol);
            BindBorrowContract(symbol, method);
        }
        if (!functions.TryAdd(symbol.FullName, symbol))
            diagnostics.Report("SHP1003", $"重复的成员 {symbol.FullName}。", method);
        else
        {
            group.Add(symbol);
            if (recordDeconstruct) explicitRecordDeconstructs.Add(declaringType);
            if (group.Count > 1) foreach (var member in group) member.IsOverloaded = true;
            if (!declaringType.IsInterface) declarations.Add((symbol, method));
            if (optionalSeen) optionalMethods.Add(symbol, (method.ParameterList, null));
            LinkTypeMember(symbol, declaringType);
            if (extension && genericBinding?.Definition is null) RegisterExtensionMethod(symbol, method);
            if (genericBinding is not null) genericBindings.Add(symbol, genericBinding);
        }
    }

    private void CheckModifiers(SyntaxTokenList modifiers, SyntaxNode node, params SyntaxKind[] allowed)
    {
        foreach (var modifier in modifiers)
            if (!allowed.Contains(modifier.Kind()) && !(modifier.IsKind(SyntaxKind.UnsafeKeyword) &&
                node is TypeDeclarationSyntax or BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax) &&
                !(modifier.IsKind(SyntaxKind.PartialKeyword) && node is ClassDeclarationSyntax or StructDeclarationSyntax or InterfaceDeclarationSyntax or RecordDeclarationSyntax or MethodDeclarationSyntax))
                Unsupported(node, $"修饰符 {modifier.ValueText}");
    }

    private TypeSymbol BindType(TypeSyntax syntax, bool allowVoid, string container)
    {
        if (syntax is IdentifierNameSyntax parameter && activeTypeArguments?.GetValueOrDefault(parameter.Identifier.ValueText) is { } argument)
            return argument;
        if (syntax is NameSyntax && ResolveType(syntax.ToString(), container, syntax) is { } named)
        {
            if (named is NamedTypeSymbol { IsInterface: true } && !bindingInterfaceType)
                diagnostics.Report("SHP3040", "当前接口用于实现和泛型约束；动态接口值、借用与装箱尚未开放。", syntax);
            if (named is NamedTypeSymbol { IsStatic: true }) diagnostics.Report("SHP1004", $"静态类型 {named} 不能用作值。", syntax);
            if (named is EnumTypeSymbol enumeration) CheckEnumAccess(enumeration, container, syntax);
            if (named is DelegateTypeSymbol { Owner: { } owner, IsAccessibleOutsideOwner: false } && container != owner)
                diagnostics.Report("SHP1006", "不能访问私有委托类型。", syntax);
            return named;
        }
        if (NativeIntegerType(syntax) is { } native) return native;
        if (syntax is IdentifierNameSyntax && ResolveNamespaceName(syntax.ToString(), syntax) is not null)
        {
            diagnostics.Report("SHP1004", "命名空间不能用作值类型。", syntax);
            return TypeSymbol.Int;
        }
        if (syntax is NullableTypeSyntax nullable) return BindNullableType(nullable, container);
        if (syntax is TupleTypeSyntax tuple) return BindTupleType(tuple, container);
        if (VariantName(syntax) is { } variant) return BindVariant(variant, container);
        var generic = BuiltinGenericName(syntax, "System");
        if (generic is not null && (generic.Identifier.ValueText == "Func" && generic.TypeArgumentList.Arguments.Count >= 1 ||
            generic.Identifier.ValueText == "Action"))
            return BuiltinDelegate(generic.Identifier.ValueText == "Action", generic.TypeArgumentList.Arguments.Select(a => BindType(a, false, container)).ToArray(), SourceLocation.At(syntax));
        if (generic is { Identifier.ValueText: "Predicate", TypeArgumentList.Arguments.Count: 1 })
            return BuiltinDelegate(false, [BindType(generic.TypeArgumentList.Arguments[0], false, container)], SourceLocation.At(syntax), predicate: true);
        if (generic is { Identifier.ValueText: "Converter", TypeArgumentList.Arguments.Count: 2 })
            return BuiltinDelegate(false, generic.TypeArgumentList.Arguments.Select(a => BindType(a, false, container)).ToArray(), SourceLocation.At(syntax), converter: true);
        if (generic is { Identifier.ValueText: "Comparison", TypeArgumentList.Arguments.Count: 1 })
            return BuiltinDelegate(false, [BindType(generic.TypeArgumentList.Arguments[0], false, container)], SourceLocation.At(syntax), comparison: true);
        if (BuiltinTypeName(syntax, "System") is IdentifierNameSyntax { Identifier.ValueText: "Action" }) return BuiltinDelegate(true, [], SourceLocation.At(syntax));
        if (generic is { TypeArgumentList.Arguments.Count: 1 } && generic.Identifier.ValueText is "Span" or "ReadOnlySpan")
            return SpanOf(BindType(generic.TypeArgumentList.Arguments[0], false, container), generic.Identifier.ValueText == "ReadOnlySpan");
        var listGeneric = BuiltinGenericName(syntax, "System.Collections.Generic");
        if (listGeneric is { Identifier.ValueText: "List", TypeArgumentList.Arguments.Count: 1 })
            return ListOf(BindType(listGeneric.TypeArgumentList.Arguments[0], false, container));
        var iteratorGeneric = BuiltinGenericName(syntax, "Sharpest.Collections");
        if (iteratorGeneric is { Identifier.ValueText: "OwnedIterator", TypeArgumentList.Arguments.Count: 1 })
            return IteratorOf(BindType(iteratorGeneric.TypeArgumentList.Arguments[0], false, container));
        if (syntax is ArrayTypeSyntax array)
        {
            if (array.RankSpecifiers.Any(rank => rank.Sizes.Count != 1))
                Unsupported(syntax, "矩形多维数组");
            var element = BindType(array.ElementType, false, container);
            foreach (var rank in array.RankSpecifiers) element = ArrayOf(element);
            return element;
        }
        if (syntax is PredefinedTypeSyntax predefined)
        {
            if (NumericTypes.FromKeyword(predefined.Keyword.Kind()) is { } number) return number;
            if (predefined.Keyword.IsKind(SyntaxKind.BoolKeyword)) return TypeSymbol.Bool;
            if (predefined.Keyword.IsKind(SyntaxKind.StringKeyword)) return TypeSymbol.String;
            if (allowVoid && predefined.Keyword.IsKind(SyntaxKind.VoidKeyword)) return TypeSymbol.Void;
        }
        Unsupported(syntax, $"类型 {syntax}");
        return TypeSymbol.Int;
    }

    private GenericNameSyntax? VariantName(SyntaxNode syntax) => syntax is ExpressionSyntax expression &&
        BuiltinGenericName(expression, "Sharpest") is { Identifier.ValueText: "Option" or "Result" } generic ? generic : null;

    private TypeSymbol BindVariant(GenericNameSyntax syntax, string container)
    {
        var args = syntax.TypeArgumentList.Arguments;
        if (args.Count != (syntax.Identifier.ValueText == "Option" ? 1 : 2))
        {
            diagnostics.Report("SHP3019", "Option 需要一个类型实参，Result 需要两个类型实参。", syntax);
            return TypeSymbol.Int;
        }
        var value = BindType(args[0], false, container);
        var error = args.Count == 2 ? BindType(args[1], false, container) : null;
        if (value.IsBorrowedValue || error?.IsBorrowedValue == true)
            diagnostics.Report("SHP3019", "失败值不能拥有借用视图负载。", syntax);
        return VariantOf(value, error);
    }

    private VariantTypeSymbol VariantOf(TypeSymbol value, TypeSymbol? error, bool nullable = false)
    {
        if (!variants.TryGetValue((value, error, nullable), out var type))
            variants.Add((value, error, nullable), type = new(variants.Count, value, error, nullable));
        return type;
    }

    private ArrayTypeSymbol ArrayOf(TypeSymbol element)
    {
        if (!arrays.TryGetValue(element, out var array)) arrays.Add(element, array = new(element));
        return array;
    }

    private ListTypeSymbol ListOf(TypeSymbol element)
    {
        if (!lists.TryGetValue(element, out var list)) lists.Add(element, list = new(element));
        return list;
    }

    private IteratorTypeSymbol IteratorOf(TypeSymbol element)
    {
        if (!iterators.TryGetValue(element, out var iterator)) iterators.Add(element, iterator = new(element));
        return iterator;
    }

    private SpanTypeSymbol SpanOf(TypeSymbol element, bool readOnly)
    {
        if (!spans.TryGetValue((element, readOnly), out var span)) spans.Add((element, readOnly), span = new(element, readOnly));
        return span;
    }

    private TypeSymbol? ResolveType(string name, string container, SyntaxNode context)
    {
        if (activeTypeArguments?.GetValueOrDefault(name) is { } argument) return argument;
        if (ResolveGenericType(name, container, context) is { } constructed) return constructed;
        if (name.StartsWith("global::", StringComparison.Ordinal)) return types.GetValueOrDefault(name[8..]);
        var (first, rest, qualified) = AliasNameParts(name);
        if (!qualified && types.TryGetValue(Join(container, name), out var nested)) return nested;
        foreach (var (prefix, declaration) in NamespaceScopes(context))
        {
            var alias = CanUseImports(context, declaration) ? UsingAliasAt(first, declaration, prefix) : null;
            var declared = types.ContainsKey(Join(prefix, first)) || nameOfNamespaces.Contains(Join(prefix, first));
            if (alias is not null)
            {
                if (!qualified && declared)
                {
                    diagnostics.Report("SHP1007", "using 别名与同层类型或命名空间声明冲突。", context);
                    return null;
                }
                return AliasType(alias, rest, qualified, context);
            }
            if (qualified) continue;
            if (types.TryGetValue(Join(prefix, name), out var direct)) return direct;
            if (declared) return null;
            if (!CanUseImports(context, declaration)) continue;
            var imported = new HashSet<TypeSymbol>();
            foreach (var import in NamespaceImports(declaration, prefix))
            {
                // A namespace import exposes types, not child namespaces.
                var separator = name.IndexOf('.');
                if (separator >= 0 && !types.ContainsKey(Join(import, name[..separator]))) continue;
                if (types.TryGetValue(Join(import, name), out var type)) imported.Add(type);
            }
            imported.UnionWith(StaticImportedTypes(name, declaration, prefix));
            if (imported.Count == 1) return imported.Single();
            if (imported.Count > 1)
            {
                diagnostics.Report("SHP1007", $"类型 {name} 的 using 引入存在歧义。", context);
                return null;
            }
        }
        return null;
    }

    private void Unsupported(SyntaxNode node, string feature) =>
        diagnostics.Report("SHP0002", $"当前原型不支持：{feature}。", node);

    private static string Join(string prefix, string name) => prefix.Length == 0 ? name : $"{prefix}.{name}";

    private sealed class Scope(Scope? parent)
    {
        public Scope? Parent { get; } = parent;
        public Dictionary<string, VariableSymbol> Locals { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, FunctionSymbol> Functions { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Descendants { get; } = new(StringComparer.Ordinal);
        public HashSet<string> NonlocalUses { get; } = new(StringComparer.Ordinal);
        public VariableSymbol? Lookup(string name) => Locals.GetValueOrDefault(name) ?? Parent?.Lookup(name);
        public FunctionSymbol? LookupFunction(string name) => Locals.ContainsKey(name) ? null
            : Functions.GetValueOrDefault(name) ?? Parent?.LookupFunction(name);
        public bool Declares(string name) => Lookup(name) is not null || LookupFunction(name) is not null;
    }

    private sealed partial class BodyBinder(Frontend frontend, DiagnosticBag diagnostics, FunctionSymbol function)
    {
        private Scope scope = CreateRoot(function);
        private VariableSymbol? constructorReceiver;
        private VariableSymbol? Receiver => constructorReceiver ?? function.Receiver;
        private VariableSymbol? InitializationReceiver => constructorReceiver ?? (frontend.initSetters.Contains(function) ? function.Receiver : null);
        private int loopDepth;
        private int switchDepth;

        private static Scope CreateRoot(FunctionSymbol function)
        {
            var root = new Scope(null);
            foreach (var parameter in function.Parameters) root.Locals.TryAdd(parameter.Name, parameter);
            return root;
        }

        public HirBlock BindBlock(BlockSyntax block, bool newScope = true)
        {
            if (newScope) scope = new(scope);
            var localFunctions = CollectLocalFunctions(block.Statements);
            var result = new HirBlock(block.Statements.Select(BindStatement).ToArray(), SourceLocation.At(block),
                SourceLocation.At(block.CloseBraceToken.GetLocation()));
            foreach (var (symbol, syntax) in localFunctions) BindLocalFunction(symbol, syntax);
            if (newScope) PopScope();
            return result;
        }

        public HirBlock BindExpressionBody(ExpressionSyntax expression) =>
            (HirBlock)BindOutputStatement(() => BindExpressionBodyCore(expression));

        private HirBlock BindExpressionBodyCore(ExpressionSyntax expression)
        {
            if (function.ReturnMode != ParameterMode.Value)
                return new([BindReturn(expression, expression)], SourceLocation.At(expression));
            if (function.ReturnType == TypeSymbol.Void)
                return new([BindStatementExpression(expression)], SourceLocation.At(expression));
            var value = BindExpression(expression, function.ReturnType);
            RequireType(value, function.ReturnType, expression);
            return new([new HirReturn(value, value.Location)], value.Location);
        }

        private HirStatement BindStatement(StatementSyntax statement) =>
            BindOutputStatement(() => BindStatementCore(statement));

        private HirStatement BindStatementCore(StatementSyntax statement)
        {
            var location = SourceLocation.At(statement);
            switch (statement)
            {
                case BlockSyntax block: return BindBlock(block);
                case LocalFunctionStatementSyntax localFunction:
                    if (localFunction.Parent is not BlockSyntax && !IsTopLevelStatement(localFunction))
                        diagnostics.Report("SHP3059", "局部函数需要声明在显式块或顶层程序内。", localFunction);
                    return new HirEmpty(location);
                case LocalDeclarationStatementSyntax local:
                    var isConstant = local.Modifiers.Any(SyntaxKind.ConstKeyword);
                    if (local.Modifiers.Any(modifier => !modifier.IsKind(SyntaxKind.ConstKeyword)) || !local.AwaitKeyword.IsKind(SyntaxKind.None))
                        frontend.Unsupported(local, "await 或其他局部修饰符");
                    if (!local.UsingKeyword.IsKind(SyntaxKind.None)) return BindUsingDeclaration(local.Declaration);
                    return isConstant ? BindConstantDeclaration(local.Declaration) : BindDeclaration(local.Declaration);
                case UsingStatementSyntax resource: return BindUsing(resource);
                case ExpressionStatementSyntax expression:
                    if (expression.Expression is AssignmentExpressionSyntax deconstruction && HasTupleDeclarations(deconstruction.Left))
                        return IsTupleDeclaration(deconstruction.Left) ? BindTupleDeclaration(deconstruction) : BindMixedTupleDeclaration(deconstruction);
                    return BindStatementExpression(expression.Expression);
                case ReturnStatementSyntax ret:
                    return BindReturn(ret.Expression, ret);
                case IfStatementSyntax branch:
                    return new HirIf(BindCondition(branch.Condition), BindEmbedded(branch.Statement),
                        branch.Else is null ? null : BindEmbedded(branch.Else.Statement), location);
                case WhileStatementSyntax loop: return BindWhile(loop);
                case DoStatementSyntax loop: return BindDoWhile(loop);
                case SwitchStatementSyntax selection: return BindSwitchStatement(selection);
                case GotoStatementSyntax jump when jump.IsKind(SyntaxKind.GotoCaseStatement) || jump.IsKind(SyntaxKind.GotoDefaultStatement):
                    return BindGotoCase(jump);
                case ForStatementSyntax loop: return BindFor(loop);
                case ForEachStatementSyntax loop: return BindForEach(loop);
                case ForEachVariableStatementSyntax loop: return BindForEach(loop);
                case BreakStatementSyntax:
                    if (loopDepth == 0 && switchDepth == 0) diagnostics.Report("SHP1005", "break 只能用于循环或 switch 语句内。", statement);
                    return new HirBreak(location);
                case ContinueStatementSyntax:
                    if (loopDepth == 0) diagnostics.Report("SHP1005", "continue 只能用于循环内。", statement);
                    return new HirContinue(location);
                case EmptyStatementSyntax: return new HirEmpty(location);
                case CheckedStatementSyntax check:
                    return BindBlock(check.Block);
                case UnsafeStatementSyntax context:
                    return BindBlock(context.Block);
                default:
                    frontend.Unsupported(statement, statement.Kind().ToString());
                    return new HirEmpty(location);
            }
        }

        private HirExpressionStatement BindStatementExpression(ExpressionSyntax expression)
        {
            var expr = BindExpression(expression);
            if (expression is InvocationExpressionSyntax && expr is (HirView or HirRange))
                return new HirExpressionStatement(expr, SourceLocation.At(expression));
            if (expr is HirConditionalAccess && !IsConditionalInvocation(expression))
                diagnostics.Report("SHP1004", "独立条件访问语句必须以调用结束。", expression);
            if (expr is not HirVariant { Payload: not null } and not HirVariantUnwrap and not HirIntoIterator and not HirIntoArray and not HirSpanToArray and not HirSpanCopy and not HirSpanReverse and not HirArrayReverse and not HirArrayCopy and not HirSequenceForEach and not HirSpanFill and not HirSequenceEqual and not HirIndexOfAny and not HirIndexOfAnyValues and not HirBinarySearch and not HirSort and not HirListAdd and not HirListAddRange and not HirPatternListRange and not HirListInsertRange and not HirListInsert and not HirListClear and not HirListCopyTo and not HirListGetRange and not HirListReverse and not HirListConvertAll and not HirListPredicateQuery and not HirListIndexSearch and not HirListRemoveAll and not HirListRemove and not HirListRemoveAt and not HirListRemoveRange and not HirListEnsureCapacity and not HirListTrimExcess and not HirNewList and not HirCall and not HirAssign and not HirPropertyWrite and not HirPropertyUpdate and not HirDispose and not HirObjectInitialization and not HirDiscardAssignment and not HirTupleAssignment and not HirCoalesceAssign and not HirConditionalAccess and not HirIncrement and not HirNullableUpdate and not HirNullableDefault and not HirNewStruct and not HirNewObject)
                diagnostics.Report("SHP1004", "表达式不能独立作为语句。", expression);
            return new HirExpressionStatement(expr, SourceLocation.At(expression));
        }

        private HirStatement BindEmbedded(StatementSyntax syntax)
        {
            if (syntax is LocalDeclarationStatementSyntax || syntax is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax declaration } &&
                HasTupleDeclarations(declaration.Left))
                diagnostics.Report("SHP1004", "嵌入语句不能直接声明局部变量，请使用大括号。", syntax);
            scope = new(scope);
            var result = BindOutputStatement(() => BindStatementCore(syntax), createsScope: true);
            PopScope();
            return result;
        }

        private HirReturn BindReturn(ExpressionSyntax? expression, SyntaxNode context)
        {
            if (lambdaResults is not null) return CollectLambdaResult(expression, context);
            var location = SourceLocation.At(context);
            if (constructorReceiver is not null)
            {
                if (expression is not null) frontend.Unsupported(context, "构造函数不能返回表达式");
                return new(new HirVariable(constructorReceiver, location), location);
            }
            if (function.ReturnMode != ParameterMode.Value)
            {
                if (expression is not RefExpressionSyntax reference)
                {
                    diagnostics.Report("SHP3009", "借用返回必须使用 return ref 位置或 => ref 位置。", context);
                    return new(null, location, function.ReturnMode);
                }
                return BindReferenceReturn(BindExpression(reference.Expression), context);
            }
            var value = expression is null ? null : BindExpression(expression, function.ReturnType);
            if ((value?.Type ?? TypeSymbol.Void) != function.ReturnType ||
                (function.ReturnType == TypeSymbol.Void && value is not null))
                diagnostics.Report("SHP1004", "返回值类型与函数签名不一致。", context);
            return new(value, location);
        }

        private HirReturn BindReferenceReturn(HirExpression place, SyntaxNode context)
        {
            RequireType(place, function.ReturnType, context);
            if (!IsPlace(place)) diagnostics.Report("SHP3009", "借用返回需要变量、字段或借用调用位置。", context);
            if (function.ReturnMode == ParameterMode.Ref && (IsReadOnlyPlace(place) || IsIterationStorage(place) || IsClassReceiver(place) || IsUsingBinding(place)))
                diagnostics.Report("SHP3006", "不能将只读位置返回为可写 ref。", context);
            return new(place, SourceLocation.At(context), function.ReturnMode);
        }

        private HirStatement BindDeclaration(VariableDeclarationSyntax declaration)
        {
            var isScoped = declaration.Type is ScopedTypeSyntax;
            var declaredType = declaration.Type is ScopedTypeSyntax scoped ? scoped.Type : declaration.Type;
            if (declaredType is RefTypeSyntax reference) return BindReferenceDeclaration(declaration, reference, isScoped);
            var statements = new List<HirStatement>();
            foreach (var item in declaration.Variables)
            {
                var name = item.Identifier.ValueText;
                var inferred = declaredType.IsVar;
                var type = inferred ? TypeSymbol.Int : frontend.BindType(declaredType, allowVoid: false, function.Container);
                if (inferred && (declaration.Variables.Count != 1 || item.Initializer is null))
                    diagnostics.Report("SHP1004", "var 需要单个带初始值的变量。", item);
                TypeSymbol? target = inferred ? null : type;
                if (inferred && item.Initializer is { Value: var expression })
                    target = WithoutParentheses(expression) switch
                    {
                        AnonymousFunctionExpressionSyntax lambda => NaturalLambdaType(lambda),
                        SimpleNameSyntax or MemberAccessExpressionSyntax when NeedsDelegateTarget(expression) => NaturalMethodGroupType(WithoutParentheses(expression)),
                        _ => null
                    };
                var initializer = BindOutputLocals(() => item.Initializer is null ? null : BindExpression(item.Initializer.Value, target), out var outputs);
                statements.AddRange(outputs.Select(OutputDeclaration));
                if (inferred && initializer is not null) type = initializer.Type;
                if (type == TypeSymbol.Void)
                    diagnostics.Report("SHP1004", "变量不能为 void 类型。", item);
                if (isScoped && !type.IsBorrowedValue)
                    diagnostics.Report("SHP3069", "scoped 局部需要按值借用类型或 ref/ref readonly 绑定。", declaration.Type);
                if (initializer is not null) RequireType(initializer, type, item);
                if (type.IsBorrowedValue && initializer is null) diagnostics.Report("SHP3013", "当前视图局部必须在声明处绑定来源。", item);
                if (scope.Declares(name) || scope.Descendants.Contains(name))
                    diagnostics.Report("SHP1003", $"局部变量 {name} 与当前或嵌套声明空间冲突。", item);
                if (name == "_" && scope.NonlocalUses.Contains(name))
                    diagnostics.Report("SHP1002", "局部变量 _ 不能在声明之前用作 out 丢弃位置。", item);
                var variable = new VariableSymbol(frontend.nextVariable++, name, type, SourceLocation.At(item))
                {
                    IsScoped = isScoped,
                    IsUsingVariable = declaration.Parent is UsingStatementSyntax ||
                        declaration.Parent is LocalDeclarationStatementSyntax local && !local.UsingKeyword.IsKind(SyntaxKind.None)
                };
                scope.Locals.TryAdd(name, variable);
                statements.Add(new HirDeclare(variable, initializer, SourceLocation.At(item)));
            }
            return new HirBlock(statements, SourceLocation.At(declaration), CreatesScope: false);
        }

        private HirStatement BindReferenceDeclaration(VariableDeclarationSyntax declaration, RefTypeSyntax reference, bool isScoped)
        {
            var statements = new List<HirStatement>();
            var mode = reference.ReadOnlyKeyword.IsKind(SyntaxKind.ReadOnlyKeyword) ? ParameterMode.In : ParameterMode.Ref;
            foreach (var item in declaration.Variables)
            {
                var name = item.Identifier.ValueText;
                if (item.Initializer?.Value is not RefExpressionSyntax initializer)
                {
                    diagnostics.Report("SHP3008", "ref 局部必须用 ref 位置初始化。", item);
                    continue;
                }
                var inferred = reference.Type.IsVar;
                if (inferred && declaration.Variables.Count != 1)
                    diagnostics.Report("SHP1004", "ref var 需要单个带初始值的变量。", declaration);
                var type = inferred ? null : frontend.BindType(reference.Type, allowVoid: false, function.Container);
                var source = BindExpression(initializer.Expression);
                if (!IsPlace(source)) diagnostics.Report("SHP3008", "ref 局部来源必须是已有局部、参数、字段或合法借用调用位置。", initializer);
                if (mode == ParameterMode.Ref && (IsReadOnlyPlace(source) || IsIterationStorage(source) || IsClassReceiver(source) || IsUsingBinding(source)))
                    diagnostics.Report("SHP3006", "不能从只读借用建立可写 ref 局部。", initializer);
                type ??= source.Type;
                if (type.IsBorrowedValue) diagnostics.Report("SHP3013", "ref 借用值句柄局部尚未开放。", item);
                RequireType(source, type, initializer);
                if (scope.Declares(name) || scope.Descendants.Contains(name))
                    diagnostics.Report("SHP1003", $"局部变量 {name} 与当前或嵌套声明空间冲突。", item);
                if (name == "_" && scope.NonlocalUses.Contains(name))
                    diagnostics.Report("SHP1002", "局部变量 _ 不能在声明之前用作 out 丢弃位置。", item);
                var variable = new VariableSymbol(frontend.nextVariable++, name, type, SourceLocation.At(item), mode) { IsScoped = isScoped };
                scope.Locals.TryAdd(name, variable);
                statements.Add(new HirDeclare(variable, new HirBorrowArgument(source, mode, SourceLocation.At(initializer)), SourceLocation.At(item)));
            }
            return new HirBlock(statements, SourceLocation.At(declaration), CreatesScope: false);
        }

        private HirStatement BindFor(ForStatementSyntax loop)
        {
            scope = new(scope);
            HirStatement? initializer = loop.Declaration is not null ? BindDeclaration(loop.Declaration) : null;
            if (loop.Initializers.Count != 0)
                initializer = new HirBlock(loop.Initializers.Select(e =>
                    BindOutputStatement(() => e is AssignmentExpressionSyntax deconstruction && HasTupleDeclarations(deconstruction.Left)
                        ? IsTupleDeclaration(deconstruction.Left) ? BindTupleDeclaration(deconstruction) : BindMixedTupleDeclaration(deconstruction)
                        : new HirExpressionStatement(BindExpression(e), SourceLocation.At(e)))).ToArray(),
                    SourceLocation.At(loop), CreatesScope: false);
            var condition = BindOutputLocals(() => loop.Condition is null ? null : BindCondition(loop.Condition), out var conditionOutputs);
            var incrementors = BindOutputLocals(() => loop.Incrementors.Select(BindExpression).ToArray(), out var incrementOutputs);
            if (conditionOutputs.Count != 0 || incrementOutputs.Count != 0)
                initializer = new HirBlock([..initializer is null ? Array.Empty<HirStatement>() : new[] { initializer },
                    ..conditionOutputs.Concat(incrementOutputs).Select(OutputDeclaration)], SourceLocation.At(loop), CreatesScope: false);
            loopDepth++;
            var body = BindEmbedded(loop.Statement);
            loopDepth--;
            PopScope();
            return new HirFor(initializer, condition, incrementors, body, SourceLocation.At(loop));
        }

        private HirStatement BindForEachCore(ForEachStatementSyntax loop, HirExpression input)
        {
            var source = BindForEachSource(loop, input, loop.Type as RefTypeSyntax, out var element, out var mode);
            var (variable, body) = BindForEachBody(loop, element, mode);
            return new HirForEach(variable, source, body, SourceLocation.At(loop));
        }

        private (VariableSymbol Variable, HirStatement Body) BindForEachBody(ForEachStatementSyntax loop,
            TypeSymbol element, ParameterMode mode)
        {
            var reference = loop.Type as RefTypeSyntax;
            var typeSyntax = reference?.Type ?? loop.Type;
            var type = typeSyntax.IsVar ? element : frontend.BindType(typeSyntax, false, function.Container);
            var convert = reference is null && !typeSyntax.IsVar && (type != element ||
                frontend.conversionBindings.ContainsKey((typeSyntax, "", true)));
            if (reference is not null && type != element)
                diagnostics.Report("SHP1004", "ref foreach 变量类型必须与元素类型相同。", loop.Type);
            var name = loop.Identifier.ValueText;
            scope = new(scope);
            if (scope.Declares(name) || scope.Descendants.Contains(name))
                diagnostics.Report("SHP1003", $"迭代变量 {name} 与当前或嵌套声明空间冲突。", loop);
            var variable = new VariableSymbol(frontend.nextVariable++, name, type, SourceLocation.At(loop),
                Mode: convert ? ParameterMode.Value : mode, IsIterationVariable: mode != ParameterMode.Ref);
            scope.Locals.TryAdd(name, variable);
            // Keep the actual element type and permission on the loop's storage.
            // Only the user binding contains the converted value.
            var storage = convert ? new VariableSymbol(frontend.nextVariable++, "<each>", element,
                SourceLocation.At(loop), Mode: mode, IsIterationVariable: true) : variable;
            var initializer = convert ? BindForEachConversion(new HirVariable(storage, SourceLocation.At(loop)), type, typeSyntax) : null;
            loopDepth++;
            var body = BindEmbedded(loop.Statement);
            loopDepth--;
            PopScope();
            if (initializer is not null)
                body = new HirBlock([new HirDeclare(variable, initializer, SourceLocation.At(loop)), body], SourceLocation.At(loop));
            return (storage, body);
        }

        private void PopScope()
        {
            var child = scope;
            scope = child.Parent!;
            scope.Descendants.UnionWith(child.Locals.Keys);
            scope.Descendants.UnionWith(child.Functions.Keys);
            scope.Descendants.UnionWith(child.Descendants);
            scope.NonlocalUses.UnionWith(child.NonlocalUses);
        }

        private HirExpression BindCondition(ExpressionSyntax expression)
        {
            const string path = "/condition/true";
            var preserved = frontend.operatorBindings.ContainsKey((expression, path)) || frontend.constraintOperatorBindings.ContainsKey((expression, path));
            var value = BindExpression(expression, preserved ? null : TypeSymbol.Bool);
            if (value.Type != TypeSymbol.Bool)
                value = BindUserOperator(SyntaxKind.TrueKeyword, [value], expression, [expression], path) ?? value;
            RequireType(value, TypeSymbol.Bool, expression);
            if (lambdaResults is not null && Constant(expression) is { Type: var type } constant && type == TypeSymbol.Bool)
                return constant;
            return value;
        }

        private HirExpression BindExpression(ExpressionSyntax expression) => BindExpression(expression, null);

        private HirExpression BindExpression(ExpressionSyntax expression, TypeSymbol? expectedType) =>
            ConvertExpression(BindExpressionCore(expression, expectedType), expression, expectedType);

        private HirExpression ConvertExpression(HirExpression value, ExpressionSyntax expression, TypeSymbol? expectedType,
            string conversionPath = "", bool userConversions = true)
        {
            if (userConversions && expectedType is not null && (PreserveUserConversion(value, expression, conversionPath) ||
                !HasStandardArgumentConversion(value.Type, expectedType, expression)) &&
                BindUserConversion(value, expectedType, expression, path: conversionPath) is { } converted) return converted;
            if (expectedType is ArrayTypeSymbol && value.Type != expectedType && TupleArrayIdentity.Matches(value.Type, expectedType))
                return new HirUnary(UnaryOperator.Identity, value, expectedType, value.Location);
            if (value.Type is NamedTypeSymbol { IsTuple: true } && expectedType is NamedTypeSymbol { IsTuple: true } target && value.Type != target)
                return ConvertTuple(value, target, expression, conversionPath);
            if (expectedType is VariantTypeSymbol { IsNullable: true } nullable && value.Type != nullable)
                return value.Type is VariantTypeSymbol { IsNullable: true }
                    ? MapNullableConversion(value, nullable, expression, payload => ConvertExpression(payload, expression, nullable.ValueType, conversionPath, userConversions: false))
                    : LiftNullable(value, nullable, expression);
            if (expectedType is EnumTypeSymbol && EnumOperations.IsZero(Constant(expression)))
                value = ConvertScalar(value, expectedType, value.Location);
            if (expectedType is not null && value.Type != expectedType &&
                (NumericTypes.Implicit(value.Type, expectedType) ||
                Constant(expression, !IsUnchecked(expression)) is { } number && NumericTypes.ConstantConversion(number, expectedType)))
                value = ConvertScalar(value, expectedType, value.Location);
            return ConvertView(value, expectedType, expression);
        }

        private static bool IsInteger(TypeSymbol type) => IntegerTypes.IsInteger(type);
        private static bool IsNumeric(TypeSymbol type) => NumericTypes.IsNumeric(type);
        private static HirExpression PromoteByte(HirExpression value) => IntegerTypes.IsNarrow(value.Type)
            ? new HirUnary(IntegerTypes.Widen(value.Type), value, TypeSymbol.Int, value.Location) : value;
        private static bool IsPatternScalar(TypeSymbol type) => IsScalar(type) || NumericTypes.IsFloating(type);
        private static ScalarPatternRange ScalarDomain(TypeSymbol type) => ScalarPatterns.Domain(type);
        private static bool PatternConstantFits(HirConstant constant, TypeSymbol type) =>
            constant.Type == type || type is EnumTypeSymbol && EnumOperations.IsZero(constant) || IntegerTypes.ConstantConversion(constant, type) ||
            NumericTypes.IsFloating(type) && NumericTypes.Implicit(constant.Type, type);

        private HirExpression BindExpressionCore(ExpressionSyntax expression, TypeSymbol? expectedType)
        {
            var callableType = expectedType as DelegateTypeSymbol ?? (expectedType as VariantTypeSymbol)?.ValueType as DelegateTypeSymbol;
            if (expression is AnonymousFunctionExpressionSyntax lambda) return BindLambda(lambda, callableType);
            if (callableType is not null && expression is IdentifierNameSyntax or GenericNameSyntax or MemberAccessExpressionSyntax &&
                BindMethodGroup(expression, callableType) is { } methodGroup) return methodGroup;
            var location = SourceLocation.At(expression);
            switch (expression)
            {
                case RangeExpressionSyntax range:
                    return BindRangeValue(range);
                case PrefixUnaryExpressionSyntax prefix when prefix.IsKind(SyntaxKind.IndexExpression):
                    return BindIndexValue(prefix.Operand);
                case CollectionExpressionSyntax collection:
                    return BindCollection(collection, expectedType);
                case TupleExpressionSyntax tuple:
                    return BindTupleLiteral(tuple, expectedType);
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression):
                    return BindNull(expectedType, literal);
                case LiteralExpressionSyntax literal when literal.Token.Value is int number:
                    return new HirConstant(number, TypeSymbol.Int, location);
                case LiteralExpressionSyntax literal when literal.Token.Value is uint unsigned:
                    return new HirConstant(unchecked((int)unsigned), TypeSymbol.UInt, location);
                case LiteralExpressionSyntax literal when literal.Token.Value is long wide:
                    return new HirConstant(wide, TypeSymbol.Long, location);
                case LiteralExpressionSyntax literal when literal.Token.Value is ulong unsignedWide:
                    return new HirConstant(unchecked((long)unsignedWide), TypeSymbol.ULong, location);
                case LiteralExpressionSyntax literal when literal.Token.Value is float single:
                    return new HirConstant(NumericTypes.Encode(single, TypeSymbol.Float), TypeSymbol.Float, location);
                case LiteralExpressionSyntax literal when literal.Token.Value is double real:
                    return new HirConstant(NumericTypes.Encode(real, TypeSymbol.Double), TypeSymbol.Double, location);
                case LiteralExpressionSyntax literal when literal.Token.Value is bool boolean:
                    return new HirConstant(boolean ? 1 : 0, TypeSymbol.Bool, location);
                case LiteralExpressionSyntax literal when literal.Token.Value is char character:
                    return new HirConstant(character, TypeSymbol.Char, location);
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                    try { return new HirStringLiteral(new UTF8Encoding(false, true).GetBytes(literal.Token.ValueText), location); }
                    catch (EncoderFallbackException)
                    {
                        diagnostics.Report("SHP3024", "string 字面量包含不成对 UTF-16 代理项；有效 UTF-8 文本不能表示该值。", literal);
                        return new HirStringLiteral([], location);
                    }
                case InterpolatedStringExpressionSyntax interpolation:
                    return BindStringInterpolation(interpolation);
                case IdentifierNameSyntax identifier:
                    if (scope.Lookup(identifier.Identifier.ValueText) is { } captured && !localConstants.ContainsKey(captured) && Captures(captured, identifier))
                        return new HirConstant(0, TypeSymbol.Int, location);
                    return BindIdentifier(identifier);
                case ThisExpressionSyntax self:
                    return BindThis(self);
                case ParenthesizedExpressionSyntax parentheses:
                    return BindExpressionCore(parentheses.Expression, expectedType);
                case CastExpressionSyntax cast:
                    return BindCast(cast);
                case SizeOfExpressionSyntax sizeOf:
                    return BindSizeOf(sizeOf);
                case MemberAccessExpressionSyntax member:
                    return BindField(member);
                case ConditionalAccessExpressionSyntax access:
                    return BindConditionalAccess(access);
                case MemberBindingExpressionSyntax member when conditionalReceiver is not null:
                    return BindMember(conditionalReceiver, member.Name, member);
                case ElementBindingExpressionSyntax element when conditionalReceiver is not null:
                    return BindIndex(conditionalReceiver, element.ArgumentList, element);
                case StackAllocArrayCreationExpressionSyntax stack:
                    if (stack.Type is not ArrayTypeSyntax { RankSpecifiers.Count: 1 } stackType || stackType.RankSpecifiers[0].Sizes.Count != 1)
                    {
                        diagnostics.Report("SHP3047", "stackalloc 需要一维 unmanaged 元素数组。", stack);
                        return new HirConstant(0, TypeSymbol.Int, location);
                    }
                    var stackElement = frontend.BindType(stackType.ElementType, false, function.Container);
                    var stackSize = stackType.RankSpecifiers[0].Sizes[0];
                    return BindStackAlloc(stackElement, stackSize is OmittedArraySizeExpressionSyntax ? null : stackSize,
                        stack.Initializer, stack, expectedType);
                case ImplicitStackAllocArrayCreationExpressionSyntax stack:
                    return BindStackAlloc(null, null, stack.Initializer, stack, expectedType);
                case ArrayCreationExpressionSyntax array:
                    var arrayType = (ArrayTypeSymbol)frontend.BindType(array.Type, false, function.Container);
                    var size = array.Type.RankSpecifiers[0].Sizes[0];
                    return BindArray(arrayType, size is OmittedArraySizeExpressionSyntax ? null : size, array.Initializer, array);
                case ImplicitArrayCreationExpressionSyntax array:
                    var elements = array.Initializer.Expressions.Select(BindExpression).ToArray();
                    if (elements.Length == 0) diagnostics.Report("SHP1004", "隐式数组需要至少一个元素。", array);
                    var elementType = elements.All(e => IsNumeric(e.Type)) && elements.Any(e => NumericTypes.IsFloating(e.Type)) ? elements.Any(e => e.Type == TypeSymbol.Double) ? TypeSymbol.Double : TypeSymbol.Float : elements.Any(e => e.Type == TypeSymbol.ULong) && elements.All(e => IsInteger(e.Type)) ? TypeSymbol.ULong : elements.Any(e => e.Type == TypeSymbol.Long) && elements.All(e => IsInteger(e.Type)) ? TypeSymbol.Long : elements.Any(e => e.Type == TypeSymbol.NUInt) && elements.All(e => IsInteger(e.Type)) ? TypeSymbol.NUInt : elements.Any(e => e.Type == TypeSymbol.NInt) && elements.All(e => IsInteger(e.Type)) ? TypeSymbol.NInt : elements.Any(e => e.Type == TypeSymbol.UInt) && elements.All(e => IsInteger(e.Type)) ? TypeSymbol.UInt
                        : elements.Any(e => e.Type == TypeSymbol.Int) && elements.All(e => IsInteger(e.Type))
                            ? TypeSymbol.Int : elements.FirstOrDefault()?.Type ?? TypeSymbol.Int;
                    if (elementType == TypeSymbol.Int) elements = elements.Select(PromoteByte).ToArray();
                    if (elementType == TypeSymbol.UInt || IntegerTypes.Is64(elementType) || NumericTypes.IsFloating(elementType)) elements = elements.Select(value => NumericTypes.Implicit(value.Type, elementType)
                        ? ConvertScalar(value, elementType, value.Location) : value).ToArray();
                    var inferredArray = frontend.ArrayOf(elementType);
                    foreach (var element in elements) RequireType(element, inferredArray.ElementType, array);
                    return new HirNewArray(inferredArray, new HirConstant(elements.Length, TypeSymbol.Int, location), elements, location);
                case InitializerExpressionSyntax initializer when expectedType is ArrayTypeSymbol array:
                    return BindArray(array, null, initializer, initializer);
                case ElementAccessExpressionSyntax element:
                    var receiver = BindExpression(element.Expression);
                    return BindIndex(receiver, element.ArgumentList, element);
                case ObjectCreationExpressionSyntax creation:
                    return BindNewStruct(frontend.BindType(creation.Type, false, function.Container),
                        creation.ArgumentList, creation.Initializer, creation);
                case ImplicitObjectCreationExpressionSyntax creation when expectedType is not null:
                    return BindNewStruct(expectedType is VariantTypeSymbol { IsNullable: true } targetNullable ? targetNullable.ValueType : expectedType, creation.ArgumentList, creation.Initializer, creation);
                case DefaultExpressionSyntax value:
                    return BindDefault(frontend.BindType(value.Type, false, function.Container), value);
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.DefaultLiteralExpression) && expectedType is not null:
                    return BindDefault(expectedType, literal);
                case PrefixUnaryExpressionSyntax prefix when prefix.IsKind(SyntaxKind.UnaryMinusExpression) &&
                    prefix.Operand is LiteralExpressionSyntax { Token.Value: uint magnitude } numberLiteral && magnitude == 2147483648 && ScalarPatterns.IsIntMinimumLiteral(numberLiteral):
                    return new HirConstant(int.MinValue, TypeSymbol.Int, location);
                case PrefixUnaryExpressionSyntax prefix when prefix.IsKind(SyntaxKind.UnaryMinusExpression) &&
                    prefix.Operand is LiteralExpressionSyntax { Token.Value: ulong wideMagnitude } wideLiteral && wideMagnitude == 9223372036854775808UL && ScalarPatterns.IsLongMinimumLiteral(wideLiteral):
                    return new HirConstant(long.MinValue, TypeSymbol.Long, location);
                case PrefixUnaryExpressionSyntax prefix when prefix.IsKind(SyntaxKind.PreIncrementExpression) ||
                    prefix.IsKind(SyntaxKind.PreDecrementExpression):
                    return BindIncrement(prefix.Operand, prefix.IsKind(SyntaxKind.PreIncrementExpression) ? 1 : -1, false, prefix);
                case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.PostIncrementExpression) ||
                    postfix.IsKind(SyntaxKind.PostDecrementExpression):
                    return BindIncrement(postfix.Operand, postfix.IsKind(SyntaxKind.PostIncrementExpression) ? 1 : -1, true, postfix);
                case PrefixUnaryExpressionSyntax prefix:
                    var operand = BindExpression(prefix.Operand);
                    var unary = prefix.Kind() switch
                    {
                        SyntaxKind.UnaryPlusExpression => UnaryOperator.Identity,
                        SyntaxKind.UnaryMinusExpression => UnaryOperator.Negate,
                        SyntaxKind.LogicalNotExpression => UnaryOperator.Not,
                        SyntaxKind.BitwiseNotExpression => UnaryOperator.Complement,
                        _ => (UnaryOperator?)null
                    };
                    if (unary is null) break;
                    return BindUnary(operand, unary.Value, prefix);
                case IsPatternExpressionSyntax pattern:
                    return BindIsPattern(pattern);
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsExpression):
                    return BindIsType(binary);
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression):
                    return BindCoalesce(binary);
                case BinaryExpressionSyntax binary when (IsNull(binary.Left) || IsNull(binary.Right)) &&
                    binary.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression:
                    return BindNullComparison(binary);
                case BinaryExpressionSyntax binary:
                    return BindBinary(binary.Left, binary.OperatorToken.Kind(), binary.Right, location);
                case AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression):
                    return BindCoalesceAssignment(assignment);
                case AssignmentExpressionSyntax assignment:
                    return BindAssignment(assignment);
                case InvocationExpressionSyntax invocation:
                    return BindCall(invocation);
                case SwitchExpressionSyntax selection:
                    return BindSwitch(selection, expectedType);
                case WithExpressionSyntax copy:
                    return BindRecordWith(copy);
                case ConditionalExpressionSyntax conditional when conditional.WhenTrue is RefExpressionSyntax || conditional.WhenFalse is RefExpressionSyntax:
                    var referenceCondition = BindCondition(conditional.Condition);
                    if (conditional.WhenTrue is not RefExpressionSyntax trueReference || conditional.WhenFalse is not RefExpressionSyntax falseReference)
                    {
                        diagnostics.Report("SHP3008", "条件 ref 表达式的两个分支都必须使用 ref 位置。", conditional);
                        return new HirConstant(0, TypeSymbol.Int, location);
                    }
                    var truePlace = BindExpression(trueReference.Expression);
                    var falsePlace = BindExpression(falseReference.Expression);
                    if (!IsPlace(truePlace) || !IsPlace(falsePlace))
                        diagnostics.Report("SHP3008", "条件 ref 的两个分支都必须是已有位置。", conditional);
                    RequireType(falsePlace, truePlace.Type, conditional.WhenFalse);
                    if (truePlace.Type.IsBorrowedValue)
                        diagnostics.Report("SHP3013", "ref 视图句柄的条件合并尚未开放。", conditional);
                    return new HirConditionalReference(referenceCondition, truePlace, falsePlace, location, IsReadOnlyPlace(truePlace) || IsReadOnlyPlace(falsePlace));
                case ConditionalExpressionSyntax conditional:
                    return BindConditional(conditional, expectedType);
                case CheckedExpressionSyntax check:
                    return BindExpressionCore(check.Expression, expectedType);
            }
            frontend.Unsupported(expression, expression.Kind().ToString());
            return new HirConstant(0, TypeSymbol.Int, location);
        }

        private HirExpression BindCast(CastExpressionSyntax cast)
        {
            var target = frontend.BindType(cast.Type, false, function.Container);
            var value = BindExpressionCore(cast.Expression, target);
            if (NumericTypes.IsFloating(value.Type) && (IsInteger(target) || target is EnumTypeSymbol) &&
                Constant(cast, !IsUnchecked(cast)) is { } floatingConstant) return floatingConstant;
            if (!PreserveUserConversion(value, cast.Expression, explicitCast: true) && HasStandardCast(value.Type, target, cast.Expression))
                return ConvertStandardCast(value, target, cast.Expression);
            if (BindUserConversion(value, target, cast.Expression, explicitCast: true) is { } converted) return converted;
            diagnostics.Report("SHP1004", $"不支持从 {value.Type} 转换为 {target}。", cast);
            return value;
        }

        private HirExpression BindSwitch(SwitchExpressionSyntax syntax, TypeSymbol? expectedType, bool inferOnly = false)
        {
            if (switchInputs.ContainsKey(syntax)) return CompleteSwitch(syntax, expectedType);
            var input = BindExpression(syntax.GoverningExpression);
            if (IsPositionalSwitch(input.Type, syntax.Arms.Select(arm => arm.Pattern)))
                return BindPositionalSwitch(syntax, input, expectedType, inferOnly);
            if (input.Type is VariantTypeSymbol variant) return BindVariantSwitch(syntax, input, variant, expectedType, inferOnly);
            IReadOnlyDictionary<ExpressionSyntax, int>? stringLabels = null;
            if (input.Type == TypeSymbol.String)
                input = BindStringDiscriminant(input, syntax.Arms.SelectMany(arm => arm.Pattern.DescendantNodesAndSelf()
                    .OfType<ConstantPatternSyntax>()).Select(pattern => pattern.Expression), out stringLabels);
            if (!IsPatternScalar(input.Type))
                diagnostics.Report("SHP3020", "当前 switch 表达式的选择值必须为已支持的数值、bool、枚举、string、显式可空值或 Option/Result。", syntax.GoverningExpression);
            ScalarPatternRange[] domain = input is HirStringDiscriminant text ? [new(0, text.Values.Count)] : [ScalarDomain(input.Type)];
            var variable = new VariableSymbol(frontend.nextVariable++, "<switch>", input.Type, SourceLocation.At(syntax));
            var arms = new List<HirSwitchArm>();
            IReadOnlyList<ScalarPatternRange> covered = [];
            var valueInputs = new List<SwitchValueInput>();
            foreach (var arm in syntax.Arms)
            {
                scope = new(scope);
                var bindings = new List<VariableSymbol>();
                var matches = stringLabels is null ? BindScalarPattern(arm.Pattern, input.Type, bindings, allowBinding: true)
                    : BindStringPattern(arm.Pattern, stringLabels, domain);
                if (ScalarPatterns.Except(matches, covered).Count == 0)
                    diagnostics.Report("SHP3022", "switch 分支不可达，模式没有剩余可匹配的选择值。", arm.Pattern);
                var previousOutputs = outputLocals; outputLocals = [];
                var guard = arm.WhenClause is null ? null : BindCondition(arm.WhenClause.Condition);
                if (arm.WhenClause is { } when && Constant(when.Condition) is { Type: var guardType } constant && guardType == TypeSymbol.Bool)
                    guard = constant;
                if (guard is null or HirConstant { Value: not 0 }) covered = ScalarPatterns.Union(covered.Concat(matches));
                var value = BindSwitchArmValue(arm.Expression, valueInputs);
                arms.Add(new(matches, bindings, guard, value) { OutputLocals = outputLocals.ToArray() });
                outputLocals = previousOutputs;
                PopScope();
            }
            if (ScalarPatterns.Except(domain, covered).Count != 0)
                diagnostics.Report("SHP3021", "switch 表达式必须覆盖所有选择值；守卫不保证匹配，请补充无守卫的兜底模式。", syntax);
            return PrepareSwitch(syntax, expectedType, valueInputs,
                new HirSwitch(input, variable, arms, TypeSymbol.Int, SourceLocation.At(syntax)), inferOnly);
        }

        private HirExpression BindVariantSwitch(SwitchExpressionSyntax syntax, HirExpression input, VariantTypeSymbol type, TypeSymbol? expectedType, bool inferOnly)
        {
            var location = SourceLocation.At(syntax);
            var snapshot = new VariableSymbol(frontend.nextVariable++, "<match>", type, location);
            var tags = type.IsOption ? new[] { 0, 1 } : new[] { 1, 2 };
            var covered = tags.ToDictionary(tag => tag, _ => (IReadOnlyList<ScalarPatternRange>)[]);
            var arms = new List<HirVariantSwitchArm>();
            var valueInputs = new List<SwitchValueInput>();
            foreach (var arm in syntax.Arms)
            {
                scope = new(scope);
                var bindings = new List<VariantPatternBinding>();
                var cases = BindVariantPattern(arm.Pattern, type, bindings);
                if (cases.All(c => ScalarPatterns.Except(c.Matches, covered[c.Tag]).Count == 0))
                    diagnostics.Report("SHP3022", "switch 分支不可达，活动分支与负载模式没有剩余匹配值。", arm.Pattern);
                if (bindings.Count(b => !b.Variable.Type.IsCopy) > 1 ||
                    !type.IsCopy && bindings.Any(b => b.Tag == -1) && bindings.Count > 1)
                    diagnostics.Report("SHP3023", "同一拥有负载不能在一个模式中绑定多个拥有者。", arm.Pattern);
                // Owned bindings are immutable observations until the guard accepts.
                foreach (var binding in bindings.Where(b => b.GuardVariable is not null))
                    scope.Locals[binding.Variable.Name] = binding.GuardVariable!;
                var previousOutputs = outputLocals; outputLocals = [];
                var guard = arm.WhenClause is null ? null : BindCondition(arm.WhenClause.Condition);
                if (arm.WhenClause is { } when && Constant(when.Condition) is { Type: var guardType } constant && guardType == TypeSymbol.Bool)
                    guard = constant;
                foreach (var binding in bindings) scope.Locals[binding.Variable.Name] = binding.Variable;
                if (guard is null or HirConstant { Value: not 0 })
                    foreach (var item in cases) covered[item.Tag] = ScalarPatterns.Union(covered[item.Tag].Concat(item.Matches));
                var value = BindSwitchArmValue(arm.Expression, valueInputs);
                arms.Add(new(cases, bindings, guard, value) { OutputLocals = outputLocals.ToArray() });
                outputLocals = previousOutputs;
                PopScope();
            }
            if (tags.Any(tag => ScalarPatterns.Except([VariantPatternDomain(type, tag)], covered[tag]).Count != 0))
                diagnostics.Report("SHP3021", "switch 必须覆盖所有活动分支和负载值；守卫不保证匹配。", syntax);
            return PrepareSwitch(syntax, expectedType, valueInputs,
                new HirVariantSwitch(input, snapshot, arms, TypeSymbol.Int, location), inferOnly);
        }

        private IReadOnlyList<ScalarPatternRange> BindScalarPattern(PatternSyntax pattern, TypeSymbol inputType, List<VariableSymbol> bindings, bool allowBinding)
        {
            ScalarPatternRange[] domain = [ScalarDomain(inputType)];
            switch (pattern)
            {
                case DiscardPatternSyntax: return domain;
                case ParenthesizedPatternSyntax parentheses: return BindScalarPattern(parentheses.Pattern, inputType, bindings, allowBinding);
                case UnaryPatternSyntax negated when negated.IsKind(SyntaxKind.NotPattern):
                    return ScalarPatterns.Except(domain, BindScalarPattern(negated.Pattern, inputType, bindings, false));
                case BinaryPatternSyntax binary:
                    var isAnd = binary.IsKind(SyntaxKind.AndPattern);
                    var left = BindScalarPattern(binary.Left, inputType, bindings, allowBinding && isAnd);
                    var right = BindScalarPattern(binary.Right, inputType, bindings, allowBinding && isAnd);
                    return isAnd ? ScalarPatterns.Intersect(left, right) : ScalarPatterns.Union(left.Concat(right));
                case VarPatternSyntax capture:
                    BindName(capture.Designation, bindings, allowBinding);
                    return domain;
                case DeclarationPatternSyntax declaration:
                    if (frontend.BindType(declaration.Type, false, function.Container) != inputType)
                        diagnostics.Report("SHP3020", "标量类型模式必须与选择值类型相同。", declaration.Type);
                    BindName(declaration.Designation, bindings, allowBinding);
                    return domain;
                case TypePatternSyntax typed:
                    if (frontend.BindType(typed.Type, false, function.Container) != inputType)
                        diagnostics.Report("SHP3020", "标量类型模式必须与选择值类型相同。", typed.Type);
                    return domain;
                case ConstantPatternSyntax constant:
                    if (Constant(constant.Expression) is { } value && PatternConstantFits(value, inputType))
                        return [new(ScalarPatterns.ConstantKey(value, inputType), ScalarPatterns.ConstantKey(value, inputType))];
                    diagnostics.Report("SHP3020", "模式需要与选择值类型相同的有效编译期常量；常量运算默认检查溢出。", constant);
                    return [];
                case RelationalPatternSyntax relation:
                    if ((IsNumeric(inputType) || inputType is EnumTypeSymbol) && Constant(relation.Expression) is { } bound && PatternConstantFits(bound, inputType))
                    {
                        Int128 low = domain[0].Min, high = domain[0].Max;
                        var boundary = ScalarPatterns.ConstantKey(bound, inputType);
                        if (NumericTypes.IsFloating(inputType))
                        {
                            if (boundary == high)
                            {
                                diagnostics.Report("SHP3020", "NaN 不能作为浮点关系模式的边界。", relation.Expression);
                                return [];
                            }
                            high--; // Ordered relations never include the NaN class.
                        }
                        switch (relation.OperatorToken.Kind())
                        {
                            case SyntaxKind.LessThanToken: if (boundary == domain[0].Min) return []; high = boundary - 1; break;
                            case SyntaxKind.LessThanEqualsToken: high = boundary; break;
                            case SyntaxKind.GreaterThanToken: if (boundary == high) return []; low = boundary + 1; break;
                            case SyntaxKind.GreaterThanEqualsToken: low = boundary; break;
                        }
                        return low <= high ? [new(low, high)] : [];
                    }
                    diagnostics.Report("SHP3020", "关系模式需要已支持的数值或枚举选择值，以及可隐式转换的有效编译期常量。", relation);
                    return [];
                default:
                    frontend.Unsupported(pattern, "尚未支持的 switch 模式");
                    return [];
            }

            void BindName(VariableDesignationSyntax designation, List<VariableSymbol> bindings, bool allowBinding)
            {
                if (designation is DiscardDesignationSyntax) return;
                if (designation is not SingleVariableDesignationSyntax named)
                {
                    frontend.Unsupported(designation, "switch 模式解构");
                    return;
                }
                if (!allowBinding) diagnostics.Report("SHP3020", "not/or 模式中不能声明变量。", named);
                var name = named.Identifier.ValueText;
                if (scope.Declares(name) || scope.Descendants.Contains(name))
                    diagnostics.Report("SHP1003", $"模式变量 {name} 与已有声明空间冲突。", named);
                var binding = new VariableSymbol(frontend.nextVariable++, name, inputType, SourceLocation.At(named));
                scope.Locals.TryAdd(name, binding);
                bindings.Add(binding);
            }
        }

        private VariableSymbol Lookup(ExpressionSyntax expression)
        {
            if (expression is IdentifierNameSyntax name && scope.Lookup(name.Identifier.ValueText) is { } variable)
            {
                Captures(variable, name);
                return variable;
            }
            diagnostics.Report("SHP1002", $"找不到可赋值的局部变量 {expression}。", expression);
            return new(-1, "<error>", TypeSymbol.Int, SourceLocation.At(expression));
        }

        private HirExpression BindIncrement(ExpressionSyntax expression, int delta, bool postfix, ExpressionSyntax syntax)
        {
            var target = BindPlace(expression);
            if (target is HirPropertyTarget property)
                return BindPropertyUpdate(property, syntax, local => BindIncrementTarget(local, delta, postfix, syntax));
            return BindIncrementTarget(target, delta, postfix, syntax);
        }

        private HirExpression BindIncrementTarget(HirExpression target, int delta, bool postfix, ExpressionSyntax syntax)
        {
            if (BindUserIncrement(target, delta, postfix, syntax) is { } userIncrement) return userIncrement;
            if (target.Type is VariantTypeSymbol { IsNullable: true } nullable)
                return BindNullableIncrement(target, nullable, delta, postfix, syntax);
            if (!IsNumeric(target.Type) && target.Type is not EnumTypeSymbol) diagnostics.Report("SHP1004", "递增/递减需要 int、byte、char 或枚举。", syntax);
            return new HirIncrement(target, delta, postfix, SourceLocation.At(syntax)) { IsChecked = !NumericTypes.IsFloating(target.Type) && IsChecked(syntax) };
        }

        private HirExpression BindAssignment(AssignmentExpressionSyntax assignment)
        {
            if (IsDiscardAssignment(assignment)) return BindDiscardAssignment(assignment);
            if (assignment.Left is TupleExpressionSyntax tuple) return BindTupleAssignment(assignment, tuple);
            if (assignment.Left is DeclarationExpressionSyntax)
            {
                diagnostics.Report("SHP3052", "声明式解构需要独立语句；已有目标和新声明混用尚未开放。", assignment);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(assignment));
            }
            var target = BindPlace(assignment.Left);
            if (target is HirPropertyTarget property) return BindPropertyWrite(property, assignment);
            return BindAssignmentTarget(assignment, target);
        }

        private HirExpression BindAssignmentTarget(AssignmentExpressionSyntax assignment, HirExpression target)
        {
            if (target.Type.IsBorrowedValue && !(constructorReceiver is not null && target is HirField { IsConstructorTarget: true } &&
                assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && assignment.Parent is ExpressionStatementSyntax))
                diagnostics.Report("SHP3013", "借用值句柄重新绑定尚未开放；借用字段仅可在构造函数的独立赋值语句中初始化。", assignment);
            var location = SourceLocation.At(assignment);
            HirExpression value;
            if (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)) value = BindExpression(assignment.Right, target.Type);
            else
            {
                var op = assignment.OperatorToken.Kind() switch
                {
                    SyntaxKind.PlusEqualsToken => SyntaxKind.PlusToken,
                    SyntaxKind.MinusEqualsToken => SyntaxKind.MinusToken,
                    SyntaxKind.AsteriskEqualsToken => SyntaxKind.AsteriskToken,
                    SyntaxKind.SlashEqualsToken => SyntaxKind.SlashToken,
                    SyntaxKind.PercentEqualsToken => SyntaxKind.PercentToken,
                    SyntaxKind.AmpersandEqualsToken => SyntaxKind.AmpersandToken,
                    SyntaxKind.BarEqualsToken => SyntaxKind.BarToken,
                    SyntaxKind.CaretEqualsToken => SyntaxKind.CaretToken,
                    SyntaxKind.LessThanLessThanEqualsToken => SyntaxKind.LessThanLessThanToken,
                    SyntaxKind.GreaterThanGreaterThanEqualsToken => SyntaxKind.GreaterThanGreaterThanToken,
                    SyntaxKind.GreaterThanGreaterThanGreaterThanEqualsToken => SyntaxKind.GreaterThanGreaterThanGreaterThanToken,
                    _ => SyntaxKind.None
                };
                if (target.Type is VariantTypeSymbol { IsNullable: true } nullable)
                    return BindNullableCompound(target, nullable, op, assignment);
                if (target.Type is EnumTypeSymbol enumeration)
                {
                    var rhs = BindExpression(assignment.Right);
                    if (BindUserCompound(target, op, rhs, assignment) is { } enumUserCompound) return enumUserCompound;
                    if (Constant(assignment.Right) is { } constant) rhs = constant;
                    rhs = ConvertEnumOffset(rhs, enumeration.UnderlyingType);
                    var enumOp = op switch { SyntaxKind.PlusToken => BinaryOperator.Add, SyntaxKind.MinusToken => BinaryOperator.Subtract,
                        SyntaxKind.AmpersandToken => BinaryOperator.BitAnd, SyntaxKind.BarToken => BinaryOperator.BitOr,
                        SyntaxKind.CaretToken => BinaryOperator.BitXor, _ => (BinaryOperator?)null };
                    if (enumOp is null)
                    {
                        diagnostics.Report("SHP1004", "该复合赋值运算不适用于枚举。", assignment);
                        return new HirAssign(target, rhs, location);
                    }
                    if (enumOp is BinaryOperator.BitAnd or BinaryOperator.BitOr or BinaryOperator.BitXor && EnumOperations.IsZero(Constant(assignment.Right)))
                        rhs = ConvertScalar(rhs, enumeration, rhs.Location);
                    if (EnumOperations.Result(target.Type, enumOp.Value, rhs.Type) is null)
                        diagnostics.Report("SHP1004", "枚举复合赋值的右侧类型不匹配。", assignment);
                    return new HirAssign(target, ConvertScalar(rhs, IntegerTypes.IsNarrow(enumeration.UnderlyingType) ? TypeSymbol.Int : enumeration.UnderlyingType, rhs.Location), location, enumOp) { IsChecked = IsChecked(assignment) };
                }
                var narrowAssignment = (IntegerTypes.IsNarrow(target.Type) || NumericTypes.IsFloating(target.Type)) &&
                    op is not (SyntaxKind.LessThanLessThanToken or SyntaxKind.GreaterThanGreaterThanToken or SyntaxKind.GreaterThanGreaterThanGreaterThanToken);
                var right = BindExpression(assignment.Right, IsNull(assignment.Right)
                    ? target.Type is VariantTypeSymbol { IsNullable: true } ? target.Type : frontend.VariantOf(target.Type, null, nullable: true) : null);
                if (BindUserCompound(target, op, right, assignment) is { } userCompound) return userCompound;
                if (narrowAssignment)
                {
                    right = ConvertExpression(right, assignment.Right, target.Type);
                    RequireType(right, target.Type, assignment.Right);
                }
                value = BindBinary(target, op, right, assignment);
            }
            if (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) ||
                !IntegerTypes.IsNarrow(target.Type) || value.Type != TypeSymbol.Int)
                RequireType(value, target.Type, assignment);
            return !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && value is HirBinary binary
                ? new HirAssign(target, binary.Right, location, binary.Operator) { IsChecked = IsChecked(assignment) } : new HirAssign(target, value, location);
        }

        private HirExpression BindPlace(ExpressionSyntax syntax)
        {
            var expression = BindInitializationTarget(syntax) ?? BindMutationExpression(syntax);
            if (IsUsingBinding(expression)) diagnostics.Report("SHP3070", "不能重新赋值 using 资源绑定。", syntax);
            if (expression is HirPropertyTarget) return expression;
            bool constructorTarget = expression is HirField { IsConstructorTarget: true };
            if (!constructorTarget) expression = BindAutoPropertyTarget(expression, syntax);
            bool setterTarget = expression is HirField { IsPropertySetTarget: true };
            if (!constructorTarget && !setterTarget && !IsPlace(expression)) diagnostics.Report("SHP3004", "赋值或增减需要可写局部位置，不能修改结构体临时值。", syntax);
            if (IsClassReceiver(expression))
                diagnostics.Report("SHP3004", "class 的 this 不能重新赋值。", syntax);
            if (!constructorTarget && IsReadOnlyPlace(expression) || IsIterationStorage(expression))
                diagnostics.Report("SHP3006", "不能通过只读借用修改其位置或负载，也不能将其再借用为 ref。", syntax);
            return expression;
        }

        private static bool IsReadOnlyPlace(HirExpression expression) => expression switch
        {
            HirVariable variable => variable.Variable.Mode == ParameterMode.In,
            HirUnary { Operator: UnaryOperator.Identity, Type: ArrayTypeSymbol } identity => IsReadOnlyPlace(identity.Operand),
            HirField field => field.Field.IsReadOnly || !field.IsPropertySetTarget && field.Field.IsAutoProperty || IsReadOnlyPlace(field.Receiver),
            HirAssign { IsPostfix: false, Target: HirField { IsPropertySetTarget: true } } => true,
            HirCoalesceAssign { Type.IsCopy: false } => true,
            HirIndex index => index.Receiver.Type is SpanTypeSymbol { ReadOnly: true } || IsReadOnlyPlace(index.Receiver),
            HirVariantPeek peek => IsReadOnlyPlace(peek.Receiver),
            HirCall call => call.Function.ReturnMode == ParameterMode.In,
            HirConditionalReference choice => IsReadOnlyPlace(choice.WhenTrue) || IsReadOnlyPlace(choice.WhenFalse),
            _ => false
        };

        private static bool IsIterationStorage(HirExpression expression) => expression switch
        {
            HirVariable variable => variable.Variable.IsIterationVariable,
            HirVariantPeek peek => IsIterationStorage(peek.Receiver),
            HirConditionalReference choice => IsIterationStorage(choice.WhenTrue) || IsIterationStorage(choice.WhenFalse),
            HirField { Receiver.Type: NamedTypeSymbol { IsStruct: true } } field => IsIterationStorage(field.Receiver),
            _ => false
        };

        private static bool IsPlace(HirExpression expression) => expression switch
        {
            HirVariable => true,
            HirField field => !field.Field.IsAutoProperty && IsPlace(field.Receiver),
            HirIndex index => index.Receiver.Type is SpanTypeSymbol || IsPlace(ArrayIdentitySource(index.Receiver)),
            HirCall call => call.Function.ReturnMode != ParameterMode.Value,
            HirConditionalReference choice => IsPlace(choice.WhenTrue) && IsPlace(choice.WhenFalse),
            _ => false
        };

        private static HirExpression ArrayIdentitySource(HirExpression expression) => expression is
            HirUnary { Operator: UnaryOperator.Identity, Type: ArrayTypeSymbol } identity ? ArrayIdentitySource(identity.Operand) : expression;

        private static bool IsBorrowPlace(HirExpression expression) => expression switch
        {
            HirVariable => true,
            HirVariantPeek peek => IsBorrowPlace(peek.Receiver),
            HirField field => !field.Field.IsAutoProperty && (field.Receiver.Type is NamedTypeSymbol { IsStruct: false } || IsBorrowPlace(field.Receiver)),
            HirIndex index => index.Receiver.Type is SpanTypeSymbol || IsBorrowPlace(ArrayIdentitySource(index.Receiver)),
            HirCall call => call.Function.ReturnMode != ParameterMode.Value,
            HirConditionalReference choice => IsPlace(choice.WhenTrue) && IsPlace(choice.WhenFalse),
            _ => false
        };

        private HirExpression BindField(MemberAccessExpressionSyntax syntax)
        {
            if (ResolveStaticConstraintMember(syntax, syntax, out var constrainedGetter, out _, getter: true))
                return constrainedGetter is not null ? ReadStaticProperty(constrainedGetter, syntax) :
                    new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            if ((ResolveConstantValue(syntax) ?? Constant(syntax)) is { } constant) return constant;
            if (NativeIntegerMember(syntax) is { } nativeMember) return nativeMember;
            if (syntax.Name is IdentifierNameSyntax { Identifier.ValueText: "Empty" } && EmptyViewType(syntax.Expression) is { } emptyType)
                return new HirEmptyView(emptyType, SourceLocation.At(syntax));
            if (!IsValueReceiver(syntax.Expression) && syntax.Name is IdentifierNameSyntax &&
                frontend.ResolveType(syntax.Expression.ToString(), function.Container, syntax.Expression) is NamedTypeSymbol owner &&
                frontend.staticProperties.TryGetValue(Join(owner.FullName, syntax.Name.Identifier.ValueText), out var getter))
                return ReadStaticProperty(getter, syntax);
            if (StaticVariantType(syntax.Expression) is { } type)
            {
                if (type is VariantTypeSymbol { IsOption: true } option && syntax.Name.Identifier.ValueText == "None")
                    return new HirVariant(option, 0, null, SourceLocation.At(syntax));
                diagnostics.Report("SHP3019", "只有 Option<T>.None 是失败值的静态属性。", syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            return BindMember(BindExpression(syntax.Expression, null), syntax.Name, syntax);
        }

        private HirExpression BindMember(HirExpression receiver, SimpleNameSyntax memberName, SyntaxNode syntax)
        {
            if (receiver.Type is NamedTypeSymbol { IsTuple: true } tuple && memberName is IdentifierNameSyntax tupleName)
            {
                var elementName = tupleName.Identifier.ValueText;
                var index = tuple.TupleNames!.ToList().IndexOf(elementName);
                if (index >= 0) return ReadField(receiver, tuple.Fields[index], SourceLocation.At(syntax));
            }
            if (receiver.Type is VariantTypeSymbol { IsNullable: true } nullable)
                return BindNullableMember(receiver, nullable, memberName, syntax);
            if (receiver.Type == TypeSymbol.String)
            {
                if (memberName.Identifier.ValueText == "ByteLength") return new HirArrayLength(receiver, SourceLocation.At(syntax));
                if (memberName.Identifier.ValueText == "RuneCount") return TextCall("CountRunes", [receiver], SourceLocation.At(syntax));
                if (memberName.Identifier.ValueText == "Length")
                    diagnostics.Report("SHP3024", "string.Length 的 UTF-16 码元语义需要迁移；请选择 ByteLength、RuneCount 或显式 UTF-16 类型。", syntax);
            }
            if (receiver.Type is VariantTypeSymbol variant && memberName is IdentifierNameSyntax query &&
                (variant.IsOption ? query.Identifier.ValueText is "IsSome" or "IsNone" : query.Identifier.ValueText is "IsOk" or "IsErr"))
                return new HirVariantTest(receiver, query.Identifier.ValueText is "IsSome" or "IsOk" ? 1 : variant.IsOption ? 0 : 2, SourceLocation.At(syntax));
            if (receiver.Type is ListTypeSymbol && memberName is IdentifierNameSyntax { Identifier.ValueText: "Capacity" })
                return new HirListCapacity(receiver, SourceLocation.At(syntax));
            if (receiver.Type is ListTypeSymbol && memberName is IdentifierNameSyntax { Identifier.ValueText: "Count" } ||
                receiver.Type is ArrayTypeSymbol or SpanTypeSymbol && memberName is IdentifierNameSyntax { Identifier.ValueText: "Length" })
                return new HirArrayLength(receiver, SourceLocation.At(syntax));
            if (receiver.Type is NamedTypeSymbol named && memberName is IdentifierNameSyntax name &&
                named.Fields.SingleOrDefault(f => f.Name == name.Identifier.ValueText) is { } field)
            {
                CheckFieldAccessibility(field, syntax);
                return ReadField(receiver, field, SourceLocation.At(syntax));
            }
            if (receiver.Type is TypeParameterSymbol propertyParameter && memberName is IdentifierNameSyntax constrainedName &&
                frontend.ResolveConstraintMethod(propertyParameter, constrainedName.Identifier.ValueText, syntax, getter: true) is { Parameters.Count: 1 } constrainedGetter)
            {
                RecordConstraintBinding(constrainedGetter, syntax);
                return ReadInstanceProperty(constrainedGetter, receiver, [], syntax);
            }
            if (receiver.Type is NamedTypeSymbol implementation && frontend.IsConcreteGenericFunction(function) &&
                frontend.constraintCallBindings.TryGetValue(syntax, out var binding))
            {
                var getter = frontend.ResolveConstraintImplementation(implementation, binding, ConstraintTypeContext(), syntax);
                if (getter is not null) return ReadInstanceProperty(getter, receiver, [], syntax);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            if (receiver.Type is NamedTypeSymbol propertyOwner && memberName is IdentifierNameSyntax propertyName &&
                frontend.instanceProperties.TryGetValue(Join(propertyOwner.FullName, propertyName.Identifier.ValueText), out var instanceGetter))
                return ReadInstanceProperty(instanceGetter, receiver, [], syntax);
            diagnostics.Report("SHP3003", $"类型 {receiver.Type} 不包含可用字段 {memberName}。", syntax);
            return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
        }

        private TypeSymbol? StaticVariantType(ExpressionSyntax syntax)
        {
            if (frontend.VariantName(syntax) is { } generic) return frontend.BindVariant(generic, function.Container);
            return !IsValueReceiver(syntax) && frontend.ResolveType(syntax.ToString(), function.Container, syntax) is VariantTypeSymbol { IsNullable: false } variant
                ? variant : null;
        }

        private SpanTypeSymbol? EmptyViewType(ExpressionSyntax syntax)
        {
            var generic = frontend.BuiltinGenericName(syntax, "System");
            if (generic is { Identifier.ValueText: "Span" or "ReadOnlySpan", TypeArgumentList.Arguments.Count: 1 })
                return (SpanTypeSymbol)frontend.BindType(generic, false, function.Container);
            return !IsValueReceiver(syntax) ? frontend.ResolveType(syntax.ToString(), function.Container, syntax) as SpanTypeSymbol : null;
        }

        private HirExpression BindIndex(HirExpression receiver, BracketedArgumentListSyntax arguments, SyntaxNode element)
        {
            var location = SourceLocation.At(element);
            if (receiver.Type is NamedTypeSymbol implementation && frontend.IsConcreteGenericFunction(function) &&
                frontend.constraintCallBindings.TryGetValue(arguments, out var binding))
            {
                var getter = frontend.ResolveConstraintImplementation(implementation, binding, ConstraintTypeContext(), arguments);
                return getter is not null && BindIndexerArguments(getter, arguments) is { } inputs
                    ? ReadIndexer(getter, receiver, inputs, element) : new HirConstant(0, TypeSymbol.Int, location);
            }
            if (receiver.Type is TypeParameterSymbol indexedParameter)
            {
                var overloads = frontend.ConstraintIndexers(indexedParameter, arguments);
                if (BindIndexer(overloads, arguments, constrained: true) is not { } selected)
                    return new HirConstant(0, TypeSymbol.Int, location);
                if (selected.Symbol.Getter is { } getter) RecordConstraintBinding(getter, arguments);
                return ReadIndexer(selected.Symbol.Getter, receiver, (selected.Values, selected.Order), element);
            }
            if (receiver.Type is NamedTypeSymbol indexed && frontend.indexers.ContainsKey(indexed))
                return BindIndexer(indexed, arguments) is { } selected
                    ? ReadIndexer(selected.Symbol.Getter, receiver, (selected.Values, selected.Order), element)
                    : new HirConstant(0, TypeSymbol.Int, location);
            if (receiver.Type == TypeSymbol.String)
                diagnostics.Report("SHP3024", "string 整数索引的 UTF-16 语义需要迁移；请选择 AsBytes 或 Unicode 标量解码。", element);
            var indices = arguments.Arguments;
            if (receiver.Type is not SequenceTypeSymbol || indices.Count != 1)
            {
                diagnostics.Report("SHP3012", "索引需要一维数组和单个 int 下标。", element);
                return new HirConstant(0, TypeSymbol.Int, location);
            }
            if (indices[0].NameColon is not null || !indices[0].RefKindKeyword.IsKind(SyntaxKind.None))
                frontend.Unsupported(indices[0], "带名称或修饰符的数组下标");
            return BindSequenceIndex(receiver, indices[0].Expression, location);
        }

        private HirExpression BindSequenceIndex(HirExpression receiver, ExpressionSyntax syntax, SourceLocation location)
        {
            while (syntax is ParenthesizedExpressionSyntax parentheses) syntax = parentheses.Expression;
            if (syntax is RangeExpressionSyntax range)
            {
                var array = receiver.Type as ArrayTypeSymbol;
                var span = receiver.Type as SpanTypeSymbol ?? (array is null ? null : frontend.SpanOf(array.ElementType, true));
                if (span is null)
                {
                    diagnostics.Report("SHP3013", "范围访问需要数组或 Span/ReadOnlySpan。", syntax);
                    return new HirConstant(0, TypeSymbol.Int, location);
                }
                if (array is not null && !array.ElementType.IsCopy)
                    diagnostics.Report("SHP3035", "数组范围复制仅支持 Copy 元素；拥有元素不能隐式克隆。", syntax);
                var (start, startFromEnd, startEncoded) = Endpoint(range.LeftOperand);
                var (end, endFromEnd, endEncoded) = Endpoint(range.RightOperand);
                var slice = new HirRange(span, receiver, start, end, startFromEnd, endFromEnd, location)
                    { StartEncoded = startEncoded, EndEncoded = endEncoded };
                return array is null ? slice : new HirSpanToArray(array, slice, location);
            }
            var (index, fromEnd, encoded) = Endpoint(syntax);
            if (index?.Type == frontend.rangeValueType)
            {
                var array = receiver.Type as ArrayTypeSymbol;
                var span = receiver.Type as SpanTypeSymbol ?? (array is null ? null : frontend.SpanOf(array.ElementType, true));
                if (span is null)
                {
                    diagnostics.Report("SHP3013", "Range 值访问需要数组或 Span/ReadOnlySpan。", syntax);
                    return new HirConstant(0, TypeSymbol.Int, location);
                }
                if (array is not null && !array.ElementType.IsCopy)
                    diagnostics.Report("SHP3035", "数组范围复制仅支持 Copy 元素；拥有元素不能隐式克隆。", syntax);
                var slice = new HirRange(span, receiver, null, null, false, false, location) { RangeValue = index };
                return array is null ? slice : new HirSpanToArray(array, slice, location);
            }
            if ((fromEnd || encoded) && receiver.Type is not (ArrayTypeSymbol or SpanTypeSymbol))
                diagnostics.Report("SHP3013", "从末尾索引需要数组或 Span/ReadOnlySpan。", syntax);
            return new HirIndex(receiver, index!, location, fromEnd) { EncodedIndex = encoded };

            (HirExpression? Value, bool FromEnd, bool Encoded) Endpoint(ExpressionSyntax? endpoint)
            {
                if (endpoint is null) return (null, false, false);
                while (endpoint is ParenthesizedExpressionSyntax parentheses) endpoint = parentheses.Expression;
                var fromEnd = endpoint is PrefixUnaryExpressionSyntax prefix && prefix.IsKind(SyntaxKind.IndexExpression);
                if (fromEnd) endpoint = ((PrefixUnaryExpressionSyntax)endpoint).Operand;
                var value = PromoteByte(BindExpression(endpoint, TypeSymbol.Int));
                if (!fromEnd && value.Type == frontend.indexValueType)
                    return (new HirField(value, frontend.indexValueType!.Fields[0], value.Location), false, true);
                if (!fromEnd && syntax is not RangeExpressionSyntax && value.Type == frontend.rangeValueType)
                    return (value, false, false);
                if (receiver.Type is ArrayTypeSymbol && syntax is not RangeExpressionSyntax && !fromEnd && value.Type == TypeSymbol.UInt)
                    value = ConvertScalar(value, TypeSymbol.Int, value.Location);
                RequireType(value, TypeSymbol.Int, endpoint);
                return (value, fromEnd, false);
            }
        }

        private HirExpression BindStackAlloc(TypeSymbol? element, ExpressionSyntax? size,
            InitializerExpressionSyntax? initializer, SyntaxNode context, TypeSymbol? expectedType)
        {
            var location = SourceLocation.At(context);
            var values = initializer?.Expressions.Select(value => BindExpression(value, element)).ToArray() ?? [];
            if (element is null)
            {
                if (values.Length == 0) diagnostics.Report("SHP3047", "隐式 stackalloc 需要至少一个可推断类型的元素。", context);
                element = values.All(v => IsNumeric(v.Type)) && values.Any(v => NumericTypes.IsFloating(v.Type)) ? values.Any(v => v.Type == TypeSymbol.Double) ? TypeSymbol.Double : TypeSymbol.Float : values.Any(v => v.Type == TypeSymbol.ULong) && values.All(v => IsInteger(v.Type)) ? TypeSymbol.ULong : values.Any(v => v.Type == TypeSymbol.Long) && values.All(v => IsInteger(v.Type)) ? TypeSymbol.Long : values.Any(v => v.Type == TypeSymbol.NUInt) && values.All(v => IsInteger(v.Type)) ? TypeSymbol.NUInt : values.Any(v => v.Type == TypeSymbol.NInt) && values.All(v => IsInteger(v.Type)) ? TypeSymbol.NInt : values.Any(v => v.Type == TypeSymbol.UInt) && values.All(v => IsInteger(v.Type)) ? TypeSymbol.UInt
                    : values.Any(v => v.Type == TypeSymbol.Int) && values.All(v => IsInteger(v.Type))
                        ? TypeSymbol.Int : values.FirstOrDefault()?.Type ?? TypeSymbol.Int;
                if (element == TypeSymbol.Int) values = values.Select(PromoteByte).ToArray();
                if (element == TypeSymbol.UInt || IntegerTypes.Is64(element) || NumericTypes.IsFloating(element)) values = values.Select(value => NumericTypes.Implicit(value.Type, element)
                    ? ConvertScalar(value, element, value.Location) : value).ToArray();
            }
            if (!IsUnmanaged(element)) diagnostics.Report("SHP3047", "stackalloc 元素必须满足 unmanaged；不能含拥有值、视图或可空变体。", context);
            foreach (var value in values) RequireType(value, element, context);
            var length = size is null ? new HirConstant(values.Length, TypeSymbol.Int, location) : BindExpression(size, TypeSymbol.Int);
            RequireType(length, TypeSymbol.Int, context);
            if (size is null && initializer is null)
                diagnostics.Report("SHP3047", "stackalloc 必须给出长度或初始化列表。", context);
            if (size is not null && Constant(size) is { } folded && folded.Type == TypeSymbol.Int) length = folded;
            if (size is not null && initializer is not null && (length is not HirConstant constant || constant.Value != values.Length))
                diagnostics.Report("SHP3047", "stackalloc 初始化列表需要与元素数相同的显式整数常量长度。", context);
            if (length is HirConstant { Value: < 0 }) diagnostics.Report("SHP3047", "stackalloc 长度不能为负数。", context);
            return new HirStackAlloc(frontend.SpanOf(element, expectedType is SpanTypeSymbol { ReadOnly: true }), length, values, location);
        }

        private HirExpression BindArray(ArrayTypeSymbol type, ExpressionSyntax? size,
            InitializerExpressionSyntax? initializer, SyntaxNode context)
        {
            var location = SourceLocation.At(context);
            var values = initializer?.Expressions.Select(value => BindExpression(value, type.ElementType)).ToArray() ?? [];
            foreach (var value in values) RequireType(value, type.ElementType, context);
            var length = size is null ? new HirConstant(values.Length, TypeSymbol.Int, location) : BindExpression(size, TypeSymbol.Int);
            if (length.Type == TypeSymbol.UInt)
                length = size is not null && Constant(size) is { } count ? new HirConstant(count.Value, TypeSymbol.Int, location)
                    : ConvertScalar(length, TypeSymbol.Int, location);
            RequireType(length, TypeSymbol.Int, context);
            if (size is null && initializer is null)
                diagnostics.Report("SHP3012", "数组构造必须给出长度或初始化列表。", context);
            if (size is not null && initializer is not null && (length is not HirConstant constant || constant.Value != values.Length))
                diagnostics.Report("SHP3012", "带初始化列表的显式长度当前必须是与元素数相同的整数常量。", context);
            if (!type.ElementType.HasDefaultValue && initializer is null && length is not HirConstant { Value: 0 })
                diagnostics.Report("SHP3012", "拥有型元素数组必须提供完整初始化列表；不能把未初始化元素暴露为有效值。", context);
            return new HirNewArray(type, length, values, location);
        }

        private void CheckFieldAccessibility(FieldSymbol field, SyntaxNode context)
        {
            if (!field.IsAccessibleOutsideType && !frontend.SameTypeDefinition(field.DeclaringType.FullName, function.Container))
                diagnostics.Report("SHP1006", $"无法访问私有字段 {field.DeclaringType}.{field.Name}。", context);
        }

        private HirExpression BindDefault(TypeSymbol type, SyntaxNode syntax)
        {
            if (!type.HasDefaultValue) diagnostics.Report("SHP3005", $"类型 {type} 没有合法默认值。", syntax);
            return new HirDefault(type, SourceLocation.At(syntax));
        }

        private HirExpression BindNewStruct(TypeSymbol type, ArgumentListSyntax? arguments,
            InitializerExpressionSyntax? initializer, SyntaxNode syntax)
        {
            if (initializer is { Expressions.Count: 0 }) initializer = null;
            if (type is TypeParameterSymbol parameter) return BindTypeParameterConstruction(parameter, arguments, initializer, syntax);
            if ((IsScalar(type) || IsNumeric(type)) && type is not EnumTypeSymbol)
            {
                if (arguments is { Arguments.Count: > 0 } || initializer is not null)
                    diagnostics.Report("SHP1004", "标量构造需要零实参及空初始化器。", syntax);
                return new HirDefault(type, SourceLocation.At(syntax));
            }
            if (type is DelegateTypeSymbol callable) return BindDelegateCreation(callable, arguments, initializer, syntax);
            if (type is ListTypeSymbol list) return BindListConstruction(list, arguments, initializer, syntax);
            if (type is SpanTypeSymbol span)
            {
                var values = arguments?.Arguments.Select(a => BindExpression(a.Expression)).ToArray() ?? [];
                if (initializer is not null || arguments?.Arguments.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)) == true ||
                    values.Length is not (1 or 3) || values[0].Type is not ArrayTypeSymbol array || array.ElementType != span.ElementType)
                {
                    diagnostics.Report("SHP3013", "视图构造需要匹配元素的数组和可选的 start,length。", syntax);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
                }
                return MakeView(span, values[0], values.Length == 3 ? values[1] : null, values.Length == 3 ? values[2] : null, syntax);
            }
            if (type is EnumTypeSymbol && arguments is not { Arguments.Count: > 0 } && initializer is null)
                return new HirConstant(0, type, SourceLocation.At(syntax));
            if (type is VariantTypeSymbol { IsNullable: true } nullable)
                return BindNullableConstruction(nullable, arguments, initializer, syntax);
            if (type is NamedTypeSymbol { IsReadOnlyRecord: true } record)
                return BindRecordConstruction(record, arguments, initializer, syntax);
            if (type is not NamedTypeSymbol named || named.IsStatic)
            {
                frontend.Unsupported(syntax, "需要可构造的具名类型");
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(syntax));
            }
            var constructor = BindConstructorCall(named, arguments, syntax);
            if (named.IsRefLike && (constructor is null || initializer is not null))
                diagnostics.Report("SHP3034", "借用聚合需要显式构造，不支持默认构造或对象初始化器。", syntax);
            var fields = new List<HirFieldInitializer>();
            var declarationFields = new HashSet<int>();
            if (constructor is null && !named.IsStruct)
                foreach (var field in named.Fields)
                    if (frontend.memberInitializers.TryGetValue(field, out var declaration))
                    {
                        fields.Add(new(field, new HirCall(declaration, [], declaration.Location)));
                        declarationFields.Add(field.Index);
                    }
            return BindObjectInitializers(named, constructor, fields, declarationFields, initializer, syntax);
        }

        private HirExpression BindBinary(ExpressionSyntax left, SyntaxKind token, ExpressionSyntax right, SourceLocation location)
        {
            if (token is SyntaxKind.EqualsEqualsToken or SyntaxKind.ExclamationEqualsToken &&
                (WithoutParentheses(left) is TupleExpressionSyntax || WithoutParentheses(right) is TupleExpressionSyntax))
                return BindTupleComparison(BindTupleComparisonInput(left), token, BindTupleComparisonInput(right), left.Parent!, location);
            var equality = token is SyntaxKind.EqualsEqualsToken or SyntaxKind.ExclamationEqualsToken;
            var first = IsNull(left) || equality && WithoutParentheses(left).IsKind(SyntaxKind.DefaultLiteralExpression) ? null : BindExpression(left);
            var second = IsNull(right) || equality && WithoutParentheses(right).IsKind(SyntaxKind.DefaultLiteralExpression) ? null : BindExpression(right);
            if (equality && (first is not null && IsTupleValue(first.Type) || second is not null && IsTupleValue(second.Type)))
                return BindTupleComparison(first is null ? BindTupleComparisonInput(left) : new(first), token,
                    second is null ? BindTupleComparisonInput(right) : new(second), left.Parent!, location);
            if (first is null && !IsNull(left)) first = BindExpression(left);
            if (second is null && !IsNull(right)) second = BindExpression(right);
            if (first is not null && second is not null)
                return BindBinary(first, token, second, left.Parent!, location);
            var other = first ?? second;
            var nullable = other?.Type as VariantTypeSymbol;
            if (nullable is not { IsNullable: true } && other is not null && ConversionValueType(other.Type))
                nullable = frontend.VariantOf(other.Type, null, nullable: true);
            first ??= BindNull(nullable, left);
            second ??= BindNull(nullable, right);
            return BindBinary(first, token, second, left.Parent!, location);
        }

        private HirExpression BindBinary(HirExpression left, SyntaxKind token, HirExpression right,
            SyntaxNode node, SourceLocation? location = null, string conversionPath = "")
        {
            if (token is SyntaxKind.AmpersandAmpersandToken or SyntaxKind.BarBarToken &&
                BindUserLogical(token, left, right, node) is { } userLogical) return userLogical;
            if (BindUserOperator(token, [left, right], node, bindingPath: conversionPath) is { } userOperator) return userOperator;
            var op = token switch
            {
                SyntaxKind.PlusToken => BinaryOperator.Add, SyntaxKind.MinusToken => BinaryOperator.Subtract,
                SyntaxKind.AsteriskToken => BinaryOperator.Multiply, SyntaxKind.SlashToken => BinaryOperator.Divide,
                SyntaxKind.PercentToken => BinaryOperator.Remainder, SyntaxKind.LessThanLessThanToken => BinaryOperator.ShiftLeft,
                SyntaxKind.GreaterThanGreaterThanToken => BinaryOperator.ShiftRight,
                SyntaxKind.GreaterThanGreaterThanGreaterThanToken => BinaryOperator.UnsignedShiftRight, SyntaxKind.AmpersandToken => BinaryOperator.BitAnd,
                SyntaxKind.BarToken => BinaryOperator.BitOr, SyntaxKind.CaretToken => BinaryOperator.BitXor,
                SyntaxKind.EqualsEqualsToken => BinaryOperator.Equal, SyntaxKind.ExclamationEqualsToken => BinaryOperator.NotEqual,
                SyntaxKind.LessThanToken => BinaryOperator.Less, SyntaxKind.LessThanEqualsToken => BinaryOperator.LessOrEqual,
                SyntaxKind.GreaterThanToken => BinaryOperator.Greater, SyntaxKind.GreaterThanEqualsToken => BinaryOperator.GreaterOrEqual,
                SyntaxKind.AmpersandAmpersandToken => BinaryOperator.LogicalAnd,
                SyntaxKind.BarBarToken => BinaryOperator.LogicalOr, _ => (BinaryOperator?)null
            };
            if (op is null)
            {
                frontend.Unsupported(node, $"运算符 {token}");
                return left;
            }
            if (op is BinaryOperator.Equal or BinaryOperator.NotEqual && (IsTupleValue(left.Type) || IsTupleValue(right.Type)))
                return BindTupleComparison(new(left), token, new(right), node, location ?? SourceLocation.At(node));
            if (left.Type is VariantTypeSymbol { IsNullable: true } || right.Type is VariantTypeSymbol { IsNullable: true })
                return BindLiftedBinary(left, token, right, op.Value, node, location ?? SourceLocation.At(node), conversionPath);
            if (left.Type is NamedTypeSymbol { IsReadOnlyRecord: true } record && left.Type == right.Type && op is BinaryOperator.Equal or BinaryOperator.NotEqual)
            {
                if (!frontend.recordEquality.TryGetValue(record, out var comparisonFunction))
                {
                    diagnostics.Report("SHP3031", "此记录含尚未定义结构相等的拥有成员；不隐式比较地址或消费资源。", node);
                    return new HirConstant(0, TypeSymbol.Bool, location ?? SourceLocation.At(node));
                }
                var inputs = comparisonFunction.Parameters[0].Mode == ParameterMode.In
                    ? new HirExpression[] { new HirBorrowArgument(left, ParameterMode.In, left.Location), new HirBorrowArgument(right, ParameterMode.In, right.Location) }
                    : [left, right];
                var equal = new HirCall(comparisonFunction, inputs, location ?? SourceLocation.At(node));
                return op == BinaryOperator.Equal ? equal : new HirUnary(UnaryOperator.Not, equal, TypeSymbol.Bool, equal.Location);
            }
            if (left.Type is EnumTypeSymbol || right.Type is EnumTypeSymbol)
            {
                // Fold only operands proved constant; no side effects are removed.
                if (node is BinaryExpressionSyntax syntax)
                {
                    if (Constant(syntax.Left) is { } lc) left = lc;
                    if (Constant(syntax.Right) is { } rc) right = rc;
                }
                return BindEnumBinary(left, op.Value, right, node, location ?? SourceLocation.At(node));
            }
            if (op == BinaryOperator.Add && left.Type == TypeSymbol.String && right.Type == TypeSymbol.String)
            {
                if (left is HirStringLiteral first && right is HirStringLiteral second)
                    return new HirStringLiteral([.. first.Utf8, .. second.Utf8], location ?? SourceLocation.At(node));
                return new HirBinary(left, op.Value, right, TypeSymbol.String, location ?? SourceLocation.At(node))
                {
                    HasStableStringOperands = StringConcatenation.StableInput(left) && StringConcatenation.StableInput(right)
                };
            }
            var equality = op is BinaryOperator.Equal or BinaryOperator.NotEqual;
            if (equality && left.Type == TypeSymbol.String && right.Type == TypeSymbol.String)
            {
                var equal = TextCall("Equal", [left, right], location ?? SourceLocation.At(node));
                return op == BinaryOperator.Equal ? equal : new HirUnary(UnaryOperator.Not, equal, TypeSymbol.Bool, equal.Location);
            }
            var comparison = op is BinaryOperator.Less or BinaryOperator.LessOrEqual or BinaryOperator.Greater or BinaryOperator.GreaterOrEqual;
            var logical = op is BinaryOperator.LogicalAnd or BinaryOperator.LogicalOr;
            var bitwise = op is BinaryOperator.BitAnd or BinaryOperator.BitOr or BinaryOperator.BitXor;
            if (node is BinaryExpressionSyntax binary && (!IsScalar(left.Type) || !IsScalar(right.Type)))
            {
                TypeSymbol[] targets = frontend.predefinedBinaryBindings.TryGetValue((node, conversionPath), out var predefined)
                    ? [predefined] : logical ? [TypeSymbol.Bool] : equality || bitwise ? [TypeSymbol.Int, TypeSymbol.UInt, TypeSymbol.Long, TypeSymbol.ULong, TypeSymbol.NInt, TypeSymbol.NUInt, TypeSymbol.Float, TypeSymbol.Double, TypeSymbol.Bool] : [TypeSymbol.Int, TypeSymbol.UInt, TypeSymbol.Long, TypeSymbol.ULong, TypeSymbol.NInt, TypeSymbol.NUInt, TypeSymbol.Float, TypeSymbol.Double];
                var applicable = targets.Where(target => (!IntegerTypes.IsNative(target) || left.Type == target || right.Type == target) &&
                    HasConstructorArgumentConversion(left.Type, target, binary.Left) &&
                    HasConstructorArgumentConversion(right.Type, target, binary.Right)).ToArray();
                applicable = applicable.Where(target => !applicable.Any(other => other != target &&
                    BetterConstructorTarget(other, target) && !BetterConstructorTarget(target, other))).ToArray();
                if (applicable.Length == 1)
                {
                    left = ConvertExpression(left, binary.Left, applicable[0], conversionPath + "/left");
                    right = ConvertExpression(right, binary.Right, applicable[0], conversionPath + "/right");
                }
                else if (applicable.Length > 1) diagnostics.Report("SHP3066", "隐式转换后存在多个适用的内建运算符。", node);
            }
            if ((NumericTypes.IsFloating(left.Type) || NumericTypes.IsFloating(right.Type)) && IsNumeric(left.Type) && IsNumeric(right.Type))
                return BindFloatingBinary(left, op.Value, right, node, location ?? SourceLocation.At(node), conversionPath);
            var shift = op is BinaryOperator.ShiftLeft or BinaryOperator.ShiftRight or BinaryOperator.UnsignedShiftRight;
            if (!shift && IsInteger(left.Type) && IsInteger(right.Type))
            {
                var leftConstant = left as HirConstant ?? (node is BinaryExpressionSyntax lcSyntax ? Constant(lcSyntax.Left) : null);
                var rightConstant = right as HirConstant ?? (node is BinaryExpressionSyntax rcSyntax ? Constant(rcSyntax.Right) : null);
                var numericType = IntegerTypes.BinaryType(left.Type, right.Type, leftConstant, rightConstant);
                if (numericType is null)
                    diagnostics.Report("SHP1004", "该整数混合运算没有受支持的公共类型。", node);
                else
                {
                    left = ConvertScalar(left, numericType, left.Location);
                    right = ConvertScalar(right, numericType, right.Location);
                }
            }
            else
            {
                left = PromoteByte(left);
                right = PromoteByte(right);
            }
            if ((!shift && left.Type != right.Type) || (shift && right.Type != TypeSymbol.Int) ||
                (!IsInteger(left.Type) && left.Type != TypeSymbol.Bool) || (logical && left.Type != TypeSymbol.Bool) ||
                (!equality && !logical && !bitwise && !IsInteger(left.Type)))
                diagnostics.Report("SHP1004", $"运算符 {token} 不适用于 {left.Type} 与 {right.Type}。", node);
            if (frontend.IsOpenFunction(function))
            {
                // Keep both the predefined choice and operand type during concrete rebinding.
                frontend.predefinedBinaryBindings.TryAdd((node, conversionPath), left.Type);
                if (logical && left.Type == TypeSymbol.Bool && right.Type == TypeSymbol.Bool) frontend.booleanLogicalBindings.Add(node);
            }
            if (op is BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply) CheckConstantArithmetic(node);
            if (IntegerTypes.IsNative(left.Type) && node is ExpressionSyntax nativeSyntax && Constant(nativeSyntax, !IsUnchecked(nativeSyntax)) is { } nativeConstant)
                return nativeConstant;
            return new HirBinary(left, op.Value, right,
                equality || comparison || logical ? TypeSymbol.Bool : left.Type, location ?? SourceLocation.At(node)) { IsChecked = IsChecked(node) };
        }

        private HirExpression? BindTextCall(InvocationExpressionSyntax invocation, HirExpression? instanceReceiver)
        {
            if (invocation.Expression is MemberAccessExpressionSyntax textFactory &&
                (textFactory.Expression is PredefinedTypeSyntax keyword && keyword.Keyword.IsKind(SyntaxKind.StringKeyword) ||
                    !IsValueReceiver(textFactory.Expression) && frontend.ResolveType(textFactory.Expression.ToString(), function.Container, textFactory.Expression) == TypeSymbol.String))
            {
                var args = invocation.ArgumentList.Arguments;
                if (textFactory.Name is not IdentifierNameSyntax || textFactory.Name.Identifier.ValueText != "FromUtf8" || args.Count != 1 ||
                    args.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                {
                    diagnostics.Report("SHP3024", "string.FromUtf8 需要一个按值消费的 byte[] 参数。", invocation);
                    return new HirStringLiteral([], SourceLocation.At(invocation));
                }
                var bytes = BindExpression(args[0].Expression);
                RequireType(bytes, frontend.ArrayOf(TypeSymbol.Byte), args[0]);
                return new HirStringFromUtf8(frontend.VariantOf(TypeSymbol.String, TypeSymbol.Int), bytes,
                    frontend.functions["Sharpest.CompilerRuntime.Text.Utf8.TryCountRunes"], SourceLocation.At(invocation));
            }
            if (CalledMember(invocation) is { Identifier.ValueText: "AsBytes" } bytesMember && instanceReceiver is not null)
            {
                var text = instanceReceiver;
                if (text.Type != TypeSymbol.String || bytesMember is not IdentifierNameSyntax || invocation.ArgumentList.Arguments.Count != 0)
                    diagnostics.Report("SHP3024", "AsBytes 需要 string 接收者且没有实参，返回只读字节视图。", invocation);
                return MakeView(frontend.SpanOf(TypeSymbol.Byte, true), text, null, null, invocation);
            }
            return null;
        }

        private HirExpression? BindSpanSearch(InvocationExpressionSyntax invocation, HirExpression? instanceReceiver)
        {
            if (CalledMember(invocation) is not { } member ||
                member.Identifier.ValueText is not ("IndexOfAny" or "IndexOf" or "Contains" or "LastIndexOf" or "LastIndexOfAny") ||
                instanceReceiver is null) return null;
            var receiver = instanceReceiver;
            if (receiver.Type is not SpanTypeSymbol span) return null;
            var args = invocation.ArgumentList.Arguments;
            var element = span.ElementType;
            var equality = ResolveEquality(element);
            var single = member.Identifier.ValueText is not ("IndexOfAny" or "LastIndexOfAny");
            var reverse = member.Identifier.ValueText is "LastIndexOf" or "LastIndexOfAny";
            var values = !single && args.Count == 1;
            var count = single || values ? 1 : args.Count == 3 ? 3 : 2;
            var arrayFacade = single && frontend.IsArrayAlgorithm(function) &&
                frontend.ArrayAlgorithmDeclaration(function)!.Identifier.ValueText is "IndexOf" or "LastIndexOf";
            var arrayElement = arrayFacade && (element is EnumTypeSymbol || frontend.bindingOpenTemplate && element is TypeParameterSymbol);
            var valid = member is IdentifierNameSyntax && args.Count == count &&
                (IsNumeric(element) || element == TypeSymbol.Bool || arrayElement || equality is not null);
            var used = 0;
            var outOfPosition = false;
            for (var i = 0; i < args.Count; i++)
            {
                var name = args[i].NameColon?.Name.Identifier.ValueText;
                var position = name is null ? i : single || values ? name == (values ? "values" : "value") ? 0 : -1 :
                    name switch { "value0" => 0, "value1" => 1, "value2" => 2, _ => -1 };
                if (position < 0 || position >= count || (used & (1 << position)) != 0 ||
                    name is null && outOfPosition || !args[i].RefKindKeyword.IsKind(SyntaxKind.None)) valid = false;
                else used |= 1 << position;
                if (name is not null && position != i) outOfPosition = true;
            }
            if (!valid)
            {
                diagnostics.Report("SHP3045", single ? "IndexOf／Contains／LastIndexOf 需要标量或 IEquatable<T> 视图和一个按值 value 元素。" :
                    "IndexOfAny／LastIndexOfAny 需要标量或 IEquatable<T> 视图，以及两个／三个按值元素或一个 values 只读视图。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (equality is not null && (!element.IsCopy || element.IsBorrowedValue))
            {
                diagnostics.Report("SHP3057", "视图默认相等比较需要非借用 Copy 元素。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            var source = span.ReadOnly ? receiver : MakeView(frontend.SpanOf(element, true), receiver, null, null, member);
            if (values)
            {
                var type = frontend.SpanOf(element, true);
                var needles = BindExpression(args[0].Expression, type);
                RequireType(needles, type, args[0]);
                return new HirIndexOfAnyValues(source, needles, SourceLocation.At(invocation), equality, reverse);
            }
            if (single && member.Identifier.ValueText != "Contains" && !arrayFacade)
                return BindSpanIndexSearch(source, span, args[0].Expression, equality, reverse, invocation);
            // Equality with either needle is symmetric; retain textual evaluation order even for reversed names.
            var first = BindExpression(args[0].Expression, element);
            RequireType(first, element, args[0]);
            var second = single ? null : BindExpression(args[1].Expression, element);
            if (second is not null) RequireType(second, element, args[1]);
            var third = count == 3 ? BindExpression(args[2].Expression, element) : null;
            if (third is not null) RequireType(third, element, args[2]);
            return new HirIndexOfAny(source, first, second, SourceLocation.At(invocation),
                ReturnsFound: member.Identifier.ValueText == "Contains", Third: third, Equality: equality, Reverse: reverse);
        }

        private HirExpression? BindSequenceEqual(InvocationExpressionSyntax invocation, HirExpression? instanceReceiver)
        {
            if (CalledMember(invocation) is { Identifier.ValueText: "SequenceEqual" } equalMember && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is SpanTypeSymbol span)
                {
                    var args = invocation.ArgumentList.Arguments;
                    var element = span.ElementType;
                    var equality = ResolveEquality(element);
                    if (equalMember is not IdentifierNameSyntax ||
                        !IsNumeric(element) && element != TypeSymbol.Bool && equality is null ||
                        args.Count != 1 || args.Any(a => a.NameColon is not null && a.NameColon.Name.Identifier.ValueText != "other" ||
                            !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                    {
                        diagnostics.Report("SHP3037", "SequenceEqual 需要标量或 IEquatable<T> 视图和一个按值 other 视图。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (equality is not null && (!element.IsCopy || element.IsBorrowedValue))
                    {
                        diagnostics.Report("SHP3057", "SequenceEqual 需要非借用 Copy 元素。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    var type = frontend.SpanOf(element, true);
                    var left = span.ReadOnly ? receiver : MakeView(type, receiver, null, null, equalMember);
                    var right = BindExpression(args[0].Expression, type);
                    RequireType(right, type, args[0]);
                    return new HirSequenceEqual(left, right, SourceLocation.At(invocation), equality);
                }
            }
            return null;
        }

        // Tier 0 frames of this large recursive binder exhaust the host stack on cold deep calls.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private HirExpression BindCall(InvocationExpressionSyntax invocation)
        {
            if (IsNameOfOperator(invocation)) return BindNameOf(invocation);
            if (BindNumericClamp(invocation) is { } clamp) return clamp;
            if (BindFloatingCall(invocation) is { } floatingCall) return floatingCall;
            var calledMember = CalledMember(invocation);
            HirExpression? instanceReceiver = invocation.Expression is MemberBindingExpressionSyntax ? conditionalReceiver : null;
            if (invocation.Expression is MemberAccessExpressionSyntax instance &&
                instance.Expression is not PredefinedTypeSyntax && frontend.VariantName(instance.Expression) is null && IsValueReceiver(instance.Expression))
                instanceReceiver = BindExpression(instance.Expression);
            if (BindDelegateCall(invocation, instanceReceiver) is { } delegateCall) return delegateCall;
            if (instanceReceiver is not null)
            {
                if (instanceReceiver.Type is NamedTypeSymbol or TypeParameterSymbol ||
                    frontend.IsConcreteGenericFunction(function) && frontend.extensionBindings.ContainsKey(invocation))
                    return BindUserCall(invocation, instanceReceiver);
                // Inapplicable intrinsic names do not reserve that name on unrelated types.
                var otherReceiver = calledMember!.Identifier.ValueText switch
                {
                    "AsBytes" => instanceReceiver.Type != TypeSymbol.String,
                    "GetValueOrDefault" => !IsNullableDefaultReceiver(instanceReceiver.Type),
                    "Unwrap" => instanceReceiver.Type is not VariantTypeSymbol { IsNullable: false },
                    "UnwrapErr" => instanceReceiver.Type is not VariantTypeSymbol { IsNullable: false, IsOption: false },
                    "IntoIter" => instanceReceiver.Type is not (ArrayTypeSymbol or ListTypeSymbol),
                    "IntoArray" or "Add" => instanceReceiver.Type is not ListTypeSymbol,
                    "Slice" => instanceReceiver.Type is not SpanTypeSymbol,
                    "AsSpan" => instanceReceiver.Type is not ArrayTypeSymbol,
                    "Split" or "SplitAny" => !IsSpanSplitReceiver(instanceReceiver.Type),
                    "Contains" or "LastIndexOf" => instanceReceiver.Type is not (SpanTypeSymbol or ListTypeSymbol),
                    "StartsWith" or "EndsWith" or "SequenceCompareTo" or "Trim" or "TrimStart" or "TrimEnd" => instanceReceiver.Type is not SpanTypeSymbol,
                    "LastIndexOfAny" => instanceReceiver.Type is not SpanTypeSymbol,
                    "BinarySearch" => instanceReceiver.Type is not (SpanTypeSymbol or ListTypeSymbol),
                    "Sort" => instanceReceiver.Type is not (SpanTypeSymbol or ListTypeSymbol),
                    _ => false
                };
                if (otherReceiver && ResolveExtensionMethods(invocation, instanceReceiver.Type) is { Count: > 0 } extensionCandidates)
                    return BindUserCall(invocation, instanceReceiver, extensionCandidates);
            }
            if (BindNullableDefaultCall(invocation, instanceReceiver) is { } nullableDefault) return nullableDefault;
            if (BindTextCall(invocation, instanceReceiver) is { } textCall) return textCall;
            if (BindSequenceEqual(invocation, instanceReceiver) is { } equal) return equal;
            if (BindSpanSplit(invocation, instanceReceiver) is { } split) return split;
            if (BindSpanTrim(invocation, instanceReceiver) is { } trimmedSpan) return trimmedSpan;
            if (BindSpanAffix(invocation, instanceReceiver) is { } affix) return affix;
            if (BindSequenceCompare(invocation, instanceReceiver) is { } sequenceComparison) return sequenceComparison;
            if (BindBinarySearch(invocation, instanceReceiver) is { } binarySearch) return binarySearch;
            if (BindSort(invocation, instanceReceiver) is { } sorted) return sorted;
            if (BindSpanSearch(invocation, instanceReceiver) is { } search) return search;
            if (BindListIndexSearch(invocation, instanceReceiver) is { } listIndex) return listIndex;
            if (BindListSearch(invocation, instanceReceiver) is { } listSearch) return listSearch;
            if (BindListRemoveAll(invocation, instanceReceiver) is { } removeAll) return removeAll;
            if (BindListPredicateQuery(invocation, instanceReceiver) is { } query) return query;
            if (BindListConvertAll(invocation, instanceReceiver) is { } convertedList) return convertedList;
            if (BindListForEach(invocation, instanceReceiver) is { } traversedList) return traversedList;
            if (BindListTrimExcess(invocation, instanceReceiver) is { } trimmedList) return trimmedList;
            if (BindListGetRange(invocation, instanceReceiver) is { } copiedRange) return copiedRange;
            if (BindListReverse(invocation, instanceReceiver) is { } reversedList) return reversedList;
            if (BindListCopyTo(invocation, instanceReceiver) is { } copiedList) return copiedList;
            if (invocation.Expression is MemberAccessExpressionSyntax factory && StaticVariantType(factory.Expression) is { } bound)
            {
                var args = invocation.ArgumentList.Arguments;
                var branchName = factory.Name.Identifier.ValueText;
                if (bound is not VariantTypeSymbol type || factory.Name is not IdentifierNameSyntax ||
                    (type.IsOption ? branchName != "Some" : branchName is not ("Ok" or "Err")) ||
                    args.Count != 1 || args.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                {
                    diagnostics.Report("SHP3019", "失败值工厂需要有效分支名和一个按值实参。", invocation);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                }
                var tag = branchName == "Err" ? 2 : 1;
                var payloadType = tag == 2 ? type.ErrorType! : type.ValueType;
                var payload = BindExpression(args[0].Expression, payloadType);
                RequireType(payload, payloadType, args[0]);
                return new HirVariant(type, tag, payload, SourceLocation.At(invocation));
            }
            if (calledMember is IdentifierNameSyntax unwrap && unwrap.Identifier.ValueText is "Unwrap" or "UnwrapErr" && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is not VariantTypeSymbol type || type.IsNullable || type.IsOption && unwrap.Identifier.ValueText == "UnwrapErr" ||
                    invocation.ArgumentList.Arguments.Count != 0)
                {
                    diagnostics.Report("SHP3019", "Unwrap 需要 Option/Result，UnwrapErr 需要 Result；两者均不接收实参。", invocation);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                }
                if (!type.IsCopy && IsReadOnlyPlace(receiver)) diagnostics.Report("OWN2006", "不能消费只读借用的失败值。", invocation);
                return new HirVariantUnwrap(receiver, unwrap.Identifier.ValueText == "UnwrapErr" ? 2 : 1, SourceLocation.At(invocation));
            }
            if (QualifiedName(invocation.Expression) is "CollectionsMarshal.AsSpan" or "System.Runtime.InteropServices.CollectionsMarshal.AsSpan")
            {
                var args = invocation.ArgumentList.Arguments;
                if (args.Count == 1 && args[0].NameColon is null && args[0].RefKindKeyword.IsKind(SyntaxKind.None))
                {
                    var receiver = BindExpression(args[0].Expression);
                    if (receiver.Type is ListTypeSymbol list)
                        return MakeView(frontend.SpanOf(list.ElementType, false), receiver, null, null, invocation);
                }
                diagnostics.Report("SHP3013", "CollectionsMarshal.AsSpan 需要一个按值拼写的 List 来源。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "IntoIter" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is not (ArrayTypeSymbol or ListTypeSymbol) || invocation.ArgumentList.Arguments.Count != 0)
                {
                    diagnostics.Report("SHP3017", "IntoIter 需要数组或 List 接收者且不接受实参。", invocation);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                }
                if (IsReadOnlyPlace(receiver)) diagnostics.Report("OWN2006", "不能消费只读借用的数组或 List。", invocation);
                return new HirIntoIterator(frontend.IteratorOf(((SequenceTypeSymbol)receiver.Type).ElementType), receiver, SourceLocation.At(invocation));
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "Reverse" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is SpanTypeSymbol span)
                {
                    if (invocation.ArgumentList.Arguments.Count != 0)
                    {
                        diagnostics.Report("SHP3048", "Span.Reverse 不接受实参。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (span.ReadOnly || IsReadOnlyPlace(receiver))
                        diagnostics.Report("OWN2006", "不能通过只读视图或只读位置反转底层元素。", invocation);
                    return new HirSpanReverse(receiver, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax fillName && fillName.Identifier.ValueText is "Fill" or "Clear" && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is SpanTypeSymbol span)
                {
                    var args = invocation.ArgumentList.Arguments;
                    var clear = fillName.Identifier.ValueText == "Clear";
                    var arrayTemplate = frontend.bindingOpenTemplate && span.ElementType is TypeParameterSymbol &&
                        frontend.IsArrayAlgorithm(function, clear ? "Clear" : "Fill");
                    if (!arrayTemplate && !span.ElementType.IsCopy || args.Count != (clear ? 0 : 1) || args.Any(a =>
                        a.NameColon is not null && a.NameColon.Name.Identifier.ValueText != "value" || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                    {
                        diagnostics.Report("SHP3046", "Span.Fill 需要一个按值 value 实参，Clear 不接受实参；两者仅支持 Copy 元素。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (span.ReadOnly || IsReadOnlyPlace(receiver))
                        diagnostics.Report("OWN2006", "不能通过只读视图或只读位置填充底层元素。", invocation);
                    if (clear && !arrayTemplate && !span.ElementType.HasDefaultValue)
                    {
                        diagnostics.Report("SHP3005", "Span.Clear 需要元素具有合法默认值，不能生成空的非空委托或必需字段。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    var value = clear ? new HirDefault(span.ElementType, SourceLocation.At(invocation))
                        : BindExpression(args[0].Expression, span.ElementType);
                    RequireType(value, span.ElementType, invocation);
                    return new HirSpanFill(receiver, value, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax copyName && copyName.Identifier.ValueText is "CopyTo" or "TryCopyTo" && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is SpanTypeSymbol span)
                {
                    var args = invocation.ArgumentList.Arguments;
                    if (!span.ElementType.IsCopy || args.Count != 1 || args.Any(a =>
                        a.NameColon is not null && a.NameColon.Name.Identifier.ValueText != "destination" || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                    {
                        diagnostics.Report("SHP3036", "Span.CopyTo/TryCopyTo 仅支持 Copy 元素和一个可写 destination 视图。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    var type = frontend.SpanOf(span.ElementType, false);
                    var target = BindExpression(args[0].Expression, type);
                    RequireType(target, type, args[0]);
                    return new HirSpanCopy(receiver, target, copyName.Identifier.ValueText == "TryCopyTo", SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "ToArray" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is SpanTypeSymbol or ListTypeSymbol)
                {
                    var element = ((SequenceTypeSymbol)receiver.Type).ElementType;
                    if (invocation.ArgumentList.Arguments.Count != 0 || !element.IsCopy)
                    {
                        diagnostics.Report("SHP3035", "Span/List.ToArray 仅支持 Copy 元素且不接受实参；拥有元素不能隐式克隆。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    var view = receiver.Type is ListTypeSymbol
                        ? MakeView(frontend.SpanOf(element, true), receiver, null, null, invocation) : receiver;
                    return new HirSpanToArray(frontend.ArrayOf(element), view, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "IntoArray" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is not ListTypeSymbol list || invocation.ArgumentList.Arguments.Count != 0)
                {
                    diagnostics.Report("SHP3016", "IntoArray 需要 List 接收者且不接受实参。", invocation);
                    return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                }
                if (IsReadOnlyPlace(receiver)) diagnostics.Report("OWN2006", "不能消费只读借用的 List。", invocation);
                return new HirIntoArray(frontend.ArrayOf(list.ElementType), receiver, SourceLocation.At(invocation));
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "Clear" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is ListTypeSymbol)
                {
                    if (invocation.ArgumentList.Arguments.Count != 0)
                    {
                        diagnostics.Report("SHP3015", "List.Clear 不接受实参。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用清空 List。", invocation);
                    return new HirListClear(receiver, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "AddRange" } && instanceReceiver?.Type is ListTypeSymbol rangeList)
                return BindListAddRange(instanceReceiver, rangeList, invocation);
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "InsertRange" } && instanceReceiver?.Type is ListTypeSymbol insertRangeList)
                return BindListInsertRange(instanceReceiver, insertRangeList, invocation);
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "Insert" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is ListTypeSymbol list)
                {
                    var args = invocation.ArgumentList.Arguments;
                    var itemFirst = args.Count == 2 && args[0].NameColon?.Name.Identifier.ValueText == "item" &&
                        args[1].NameColon?.Name.Identifier.ValueText == "index";
                    if (args.Count != 2 || args.Any(a => !a.RefKindKeyword.IsKind(SyntaxKind.None)) ||
                        !itemFirst && args.Where((a, i) => a.NameColon is not null &&
                            a.NameColon.Name.Identifier.ValueText != (i == 0 ? "index" : "item")).Any())
                    {
                        diagnostics.Report("SHP3015", "List.Insert 需要按值 int index、T item 参数。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用插入 List 元素。", invocation);
                    var first = BindExpression(args[0].Expression, itemFirst ? list.ElementType : TypeSymbol.Int);
                    var second = BindExpression(args[1].Expression, itemFirst ? TypeSymbol.Int : list.ElementType);
                    if (itemFirst) second = PromoteByte(second); else first = PromoteByte(first);
                    RequireType(first, itemFirst ? list.ElementType : TypeSymbol.Int, args[0]);
                    RequireType(second, itemFirst ? TypeSymbol.Int : list.ElementType, args[1]);
                    return new HirListInsert(receiver, itemFirst ? second : first, itemFirst ? first : second,
                        itemFirst, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "RemoveRange" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is ListTypeSymbol)
                {
                    var args = invocation.ArgumentList.Arguments;
                    var countFirst = args.Count == 2 && args[0].NameColon?.Name.Identifier.ValueText == "count" &&
                        args[1].NameColon?.Name.Identifier.ValueText == "index";
                    if (args.Count != 2 || args.Any(a => !a.RefKindKeyword.IsKind(SyntaxKind.None)) ||
                        !countFirst && args.Where((a, i) => a.NameColon is not null &&
                            a.NameColon.Name.Identifier.ValueText != (i == 0 ? "index" : "count")).Any())
                    {
                        diagnostics.Report("SHP3015", "List.RemoveRange 需要按值 int index、count 参数。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用删除 List 元素。", invocation);
                    var first = PromoteByte(BindExpression(args[0].Expression, TypeSymbol.Int));
                    var second = PromoteByte(BindExpression(args[1].Expression, TypeSymbol.Int));
                    RequireType(first, TypeSymbol.Int, args[0]);
                    RequireType(second, TypeSymbol.Int, args[1]);
                    return new HirListRemoveRange(receiver, countFirst ? second : first, countFirst ? first : second,
                        countFirst, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "RemoveAt" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is ListTypeSymbol)
                {
                    var args = invocation.ArgumentList.Arguments;
                    if (args.Count != 1 || args.Any(a => a.NameColon is not null && a.NameColon.Name.Identifier.ValueText != "index" ||
                        !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                    {
                        diagnostics.Report("SHP3015", "List.RemoveAt 需要一个按值 int index 参数。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用删除 List 元素。", invocation);
                    var index = PromoteByte(BindExpression(args[0].Expression));
                    RequireType(index, TypeSymbol.Int, args[0]);
                    return new HirListRemoveAt(receiver, index, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "EnsureCapacity" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is ListTypeSymbol)
                {
                    var args = invocation.ArgumentList.Arguments;
                    if (args.Count != 1 || args.Any(a => a.NameColon is not null && a.NameColon.Name.Identifier.ValueText != "capacity" ||
                        !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                    {
                        diagnostics.Report("SHP3015", "List.EnsureCapacity 需要一个按值 int capacity 参数。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用预留 List 容量。", invocation);
                    var capacity = PromoteByte(BindExpression(args[0].Expression));
                    RequireType(capacity, TypeSymbol.Int, args[0]);
                    return new HirListEnsureCapacity(receiver, capacity, SourceLocation.At(invocation));
                }
            }
            if (calledMember is IdentifierNameSyntax { Identifier.ValueText: "Add" } && instanceReceiver is not null)
            {
                var receiver = instanceReceiver;
                if (receiver.Type is ListTypeSymbol list)
                {
                    var args = invocation.ArgumentList.Arguments;
                    if (args.Count != 1 || args.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
                    {
                        diagnostics.Report("SHP3015", "List.Add 需要一个按值传入的元素。", invocation);
                        return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
                    }
                    if (IsReadOnlyPlace(receiver)) diagnostics.Report("SHP3006", "不能通过只读借用向 List 添加元素。", invocation);
                    var value = BindExpression(args[0].Expression, list.ElementType);
                    RequireType(value, list.ElementType, invocation);
                    return new HirListAdd(receiver, value, SourceLocation.At(invocation));
                }
                diagnostics.Report("SHP3015", "Add 接收者必须是 List。", invocation);
                return new HirConstant(0, TypeSymbol.Int, SourceLocation.At(invocation));
            }
            if (calledMember is IdentifierNameSyntax method && method.Identifier.ValueText is "Slice" or "AsSpan" && instanceReceiver is not null)
                return BindSequenceView(invocation, instanceReceiver, method.Identifier.ValueText);
            return BindUserCall(invocation, instanceReceiver);
        }

        private HirExpression TextCall(string method, HirExpression[] values, SourceLocation location) =>
            new HirCall(frontend.functions[$"Sharpest.CompilerRuntime.Text.Operations.{method}"],
                values.Select(v => (HirExpression)new HirBorrowArgument(v, ParameterMode.In, v.Location)).ToArray(), location);

        private bool IsValueReceiver(ExpressionSyntax expression) => expression switch
        {
            IdentifierNameSyntax identifier => scope.Lookup(identifier.Identifier.ValueText) is not null ||
                frontend.FindMemberConstant(identifier.Identifier.ValueText, function.Container, identifier) is not null ||
                ImplicitField(identifier.Identifier.ValueText) is not null ||
                frontend.instanceProperties.ContainsKey(Join(function.Container, identifier.Identifier.ValueText)) ||
                frontend.staticProperties.ContainsKey(Join(function.Container, identifier.Identifier.ValueText)) ||
                frontend.propertySetters.ContainsKey(Join(function.Container, identifier.Identifier.ValueText)) ||
                frontend.ImportedStaticValue(identifier.Identifier.ValueText, function.Container, identifier) is { Type: null },
            GenericNameSyntax generic => frontend.ResolveGenericType(generic.ToString(), function.Container, generic) is null,
            AliasQualifiedNameSyntax => false,
            MemberAccessExpressionSyntax member => IsValueReceiver(member.Expression) ||
                member.Expression is IdentifierNameSyntax parameter && frontend.activeTypeArguments?.ContainsKey(parameter.Identifier.ValueText) == true ||
                frontend.ResolveMemberConstant(member, function.Container) is not null ||
                frontend.ResolveType(member.Expression.ToString(), function.Container, member.Expression) is NamedTypeSymbol owner &&
                frontend.staticProperties.ContainsKey(Join(owner.FullName, member.Name.Identifier.ValueText)),
            QualifiedNameSyntax qualified => IsValueReceiver(qualified.Left) ||
                frontend.ResolveMemberConstant(qualified, function.Container) is not null ||
                frontend.ResolveType(qualified.Left.ToString(), function.Container, qualified.Left) is NamedTypeSymbol owner &&
                frontend.staticProperties.ContainsKey(Join(owner.FullName, qualified.Right.Identifier.ValueText)),
            _ => true
        };

        private HirExpression ConvertView(HirExpression value, TypeSymbol? expectedType, SyntaxNode context)
        {
            if (expectedType is SpanTypeSymbol span && value.Type != span &&
                value.Type is SequenceTypeSymbol sequence && TupleArrayIdentity.SameElement(sequence.ElementType, span.ElementType) &&
                (value.Type is ArrayTypeSymbol || span.ReadOnly && value.Type is SpanTypeSymbol { ReadOnly: false }))
                return value switch
                {
                    HirSwitch choice => new HirSwitch(choice.Input, choice.Variable, choice.Arms.Select(arm =>
                        arm with { Value = ConvertView(arm.Value, span, context) }).ToArray(), span, choice.Location)
                        { PreservesCopyReceiver = choice.PreservesCopyReceiver },
                    HirVariantSwitch choice => new HirVariantSwitch(choice.Input, choice.Variable, choice.Arms.Select(arm =>
                        arm with { Value = ConvertView(arm.Value, span, context) }).ToArray(), span, choice.Location),
                    _ => MakeView(span, value, null, null, context)
                };
            return value;
        }

        private HirView MakeView(SpanTypeSymbol type, HirExpression receiver, HirExpression? start, HirExpression? length, SyntaxNode context)
        {
            if (start is not null) start = PromoteByte(start);
            if (length is not null) length = PromoteByte(length);
            if (!type.ReadOnly && (receiver.Type is SpanTypeSymbol { ReadOnly: true } || IsReadOnlyPlace(receiver)))
                diagnostics.Report("SHP3006", "不能从只读来源创建可写视图。", context);
            if (start is not null) RequireType(start, TypeSymbol.Int, context);
            if (length is not null) RequireType(length, TypeSymbol.Int, context);
            return new HirView(type, receiver, start, length, SourceLocation.At(context));
        }

        private static string? QualifiedName(ExpressionSyntax expression) => expression switch
        {
            IdentifierNameSyntax name => name.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText + "::" + alias.Name.Identifier.ValueText,
            MemberAccessExpressionSyntax { Name: IdentifierNameSyntax name } member when QualifiedName(member.Expression) is { } prefix =>
                Join(prefix, name.Identifier.ValueText),
            _ => null
        };

        private void RequireType(HirExpression value, TypeSymbol type, SyntaxNode node)
        {
            if (!TupleArrayIdentity.Matches(value.Type, type)) diagnostics.Report("SHP1004", $"需要 {type}，实际为 {value.Type}。", node);
        }
    }
}
