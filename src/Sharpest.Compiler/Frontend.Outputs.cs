using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sharpest.Compiler;

internal sealed partial class Frontend
{
    private sealed partial class BodyBinder
    {
        private List<VariableSymbol> outputLocals = [];

        private T BindOutputLocals<T>(Func<T> bind,out IReadOnlyList<VariableSymbol> locals)
        {
            var previous=outputLocals;outputLocals=[];
            try { var result=bind();locals=outputLocals.ToArray();return result; }
            finally { outputLocals=previous; }
        }

        private static HirDeclare OutputDeclaration(VariableSymbol variable)=>new(variable,null,variable.Location);

        private HirStatement BindOutputStatement(Func<HirStatement> bind,bool createsScope=false)
        {
            var result=BindOutputLocals(bind,out var locals);
            return locals.Count==0?result:new HirBlock([..locals.Select(OutputDeclaration),result],result.Location,CreatesScope:createsScope);
        }

        private HirStatement BindWhile(WhileStatementSyntax loop)
        {
            scope=new(scope);
            var result=BindOutputStatement(()=>
            {
                var condition=BindCondition(loop.Condition);
                loopDepth++;var body=BindEmbedded(loop.Statement);loopDepth--;
                return new HirWhile(condition,body,SourceLocation.At(loop));
            },createsScope:true);
            PopScope();return result;
        }

        private HirStatement BindForEach(CommonForEachStatementSyntax loop)
        {
            scope=new(scope);
            var result=BindOutputStatement(()=>
            {
                var source=BindExpression(loop.Expression);
                if (frontend.IsConcreteGenericFunction(function) && frontend.patternIterationExtensions.ContainsKey(loop) ||
                    source.Type is not SequenceTypeSymbol and not IteratorTypeSymbol && source.Type != TypeSymbol.String)
                    return BindPatternForEach(loop,source);
                return loop is ForEachStatementSyntax simple ? BindForEachCore(simple,source) : BindTupleForEach((ForEachVariableStatementSyntax)loop,source);
            },createsScope:true);
            PopScope();return result;
        }

        private HirStatement BindDoWhile(DoStatementSyntax loop)
        {
            scope=new(scope);
            var result=BindOutputStatement(()=>
            {
                loopDepth++;var body=BindEmbedded(loop.Statement);loopDepth--;
                var condition=BindCondition(loop.Condition);
                return new HirDoWhile(body,condition,SourceLocation.At(loop));
            },createsScope:true);
            PopScope();return result;
        }

        private HirExpression BindOutputArgument(ArgumentSyntax argument,VariableSymbol? parameter)
        {
            var syntax=argument.Expression;
            var declaration=syntax as DeclarationExpressionSyntax;
            var discard=declaration?.Designation is DiscardDesignationSyntax ||
                syntax is IdentifierNameSyntax id && id.Identifier.ValueText=="_" && scope.Lookup("_") is null && ImplicitField("_") is null &&
                    frontend.FindMemberConstant("_",function.Container,syntax) is null;
            if (declaration is null && !discard) return BindExpression(syntax);
            var type=declaration is {Type.IsVar:false}?frontend.BindType(declaration.Type,false,function.Container):parameter?.Type??TypeSymbol.Int;
            if (type.IsBorrowedValue) diagnostics.Report("SHP3013","out 声明不能输出借用视图句柄。",argument);
            if (discard)
            {
                if (declaration is null) scope.NonlocalUses.Add("_");
                return new HirVariable(new(frontend.nextVariable++,"<discard>",type,SourceLocation.At(syntax),IsDiscard:true),SourceLocation.At(syntax));
            }
            if (declaration!.Designation is not SingleVariableDesignationSyntax name)
            {
                frontend.Unsupported(declaration,"out 声明需要单个变量或丢弃位置");
                return new HirConstant(0,TypeSymbol.Int,SourceLocation.At(syntax));
            }
            if (declaration.Ancestors().TakeWhile(n=>n is not BlockSyntax and not WhileStatementSyntax and not DoStatementSyntax and not ForStatementSyntax and not ForEachStatementSyntax and not SwitchExpressionArmSyntax and not WhenClauseSyntax).Any(n=>n is SwitchSectionSyntax))
                diagnostics.Report("SHP3025","switch 分支中的 out 声明需要显式大括号。",declaration);
            var identifier=name.Identifier.ValueText;
            if (scope.NonlocalUses.Contains(identifier))
                diagnostics.Report("SHP1002",$"局部变量 {identifier} 不能在声明之前使用。",name);
            if (scope.Declares(identifier) || scope.Descendants.Contains(identifier))
                diagnostics.Report("SHP1003",$"局部变量 {identifier} 与当前或嵌套声明空间冲突。",name);
            var variable=new VariableSymbol(frontend.nextVariable++,identifier,type,SourceLocation.At(name));
            scope.Locals.TryAdd(identifier,variable);outputLocals.Add(variable);
            return new HirVariable(variable,SourceLocation.At(syntax));
        }
    }
}
