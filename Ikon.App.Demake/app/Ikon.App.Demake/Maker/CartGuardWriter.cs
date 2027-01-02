using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Ikon.App.Demake;

/// <summary>Writes the calls to <see cref="CartGuard"/> into a game that has already compiled.</summary>
internal sealed class CartGuardWriter : CSharpSyntaxRewriter
{
    private const string Guard = "global::Ikon.App.Demake.CartGuard";

    private static readonly StatementSyntax Step = ParseStatement($"{Guard}.Step();");
    private static readonly StatementSyntax Enter = ParseStatement($"{Guard}.Enter();");

    private readonly SemanticModel _model;
    private int _marks;

    private CartGuardWriter(SemanticModel model) => _model = model;

    /// <exception cref="ArgumentException">The game has a finalizer, or a constructor that could call itself before the guard runs.</exception>
    public static SyntaxTree Guarded(SemanticModel model, SyntaxTree tree) =>
        tree.WithRootAndOptions(new CartGuardWriter(model).Visit(tree.GetRoot()), tree.Options);

    public override SyntaxNode? VisitForStatement(ForStatementSyntax node)
    {
        var loop = (ForStatementSyntax)base.VisitForStatement(node)!;
        return loop.WithStatement(With(Step, loop.Statement));
    }

    public override SyntaxNode? VisitForEachStatement(ForEachStatementSyntax node)
    {
        var loop = (ForEachStatementSyntax)base.VisitForEachStatement(node)!;
        return loop.WithStatement(With(Step, loop.Statement));
    }

    public override SyntaxNode? VisitForEachVariableStatement(ForEachVariableStatementSyntax node)
    {
        var loop = (ForEachVariableStatementSyntax)base.VisitForEachVariableStatement(node)!;
        return loop.WithStatement(With(Step, loop.Statement));
    }

    public override SyntaxNode? VisitWhileStatement(WhileStatementSyntax node)
    {
        var loop = (WhileStatementSyntax)base.VisitWhileStatement(node)!;
        return loop.WithStatement(With(Step, loop.Statement));
    }

    public override SyntaxNode? VisitDoStatement(DoStatementSyntax node)
    {
        var loop = (DoStatementSyntax)base.VisitDoStatement(node)!;
        return loop.WithStatement(With(Step, loop.Statement));
    }

    public override SyntaxNode? VisitArrayCreationExpression(ArrayCreationExpressionSyntax node)
    {
        var made = (ArrayCreationExpressionSyntax)base.VisitArrayCreationExpression(node)!;
        var ranks = made.Type.RankSpecifiers;

        // With its values written out, an array is as long as the source says
        if (made.Initializer != null || ranks[0].Sizes.Any(size => size is OmittedArraySizeExpressionSyntax))
        {
            return made;
        }

        var element = (ranks.Count == 1 ? made.Type.ElementType : (TypeSyntax)made.Type.WithRankSpecifiers(ranks.RemoveAt(0))).WithoutTrivia();
        var sizes = ranks[0].Sizes.Select((size, dimension) => Call(dimension == 0 ? "Size" : "Times", element, size));
        return made.WithType(made.Type.WithRankSpecifiers(ranks.Replace(ranks[0], ranks[0].WithSizes(SeparatedList(sizes)))));
    }

    public override SyntaxNode? VisitArgument(ArgumentSyntax node)
    {
        var argument = (ArgumentSyntax)base.VisitArgument(node)!;
        return _model.GetOperation(node) is IArgumentOperation { Parameter: { } parameter } && IsCount(parameter)
            ? argument.WithExpression(Call("Count", null, argument.Expression))
            : argument;
    }

    public override SyntaxNode? VisitAssignmentExpression(AssignmentExpressionSyntax node)
    {
        var assignment = (AssignmentExpressionSyntax)base.VisitAssignmentExpression(node)!;
        return CartFence.IsSize(_model.GetSymbolInfo(node.Left).Symbol) ? assignment.WithRight(Call("Count", null, assignment.Right)) : assignment;
    }

    // The names that the framework gives a parameter that sets how long a new text, list or sequence is
    private static bool IsCount(IParameterSymbol parameter) =>
        parameter is { Type.SpecialType: SpecialType.System_Int32, RefKind: RefKind.None, Name: "capacity" or "count" or "repeatCount" or "totalWidth" or "newSize" } &&
        !parameter.Locations.Any(l => l.IsInSource);

    private static ExpressionSyntax Call(string method, TypeSyntax? of, ExpressionSyntax value) =>
        InvocationExpression(
            of == null ? ParseExpression($"{Guard}.{method}") : ParseExpression($"{Guard}.{method}<{of}>"),
            ArgumentList(SingletonSeparatedList(Argument(value.WithoutTrivia())))).WithTriviaFrom(value);

    public override SyntaxNode? VisitGotoStatement(GotoStatementSyntax node) => Block(Step, (GotoStatementSyntax)base.VisitGotoStatement(node)!);

    public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
    {
        var method = (MethodDeclarationSyntax)base.VisitMethodDeclaration(node)!;
        return method.ExpressionBody == null && method.Body == null
            ? method
            : method.WithBody(Body(node, method.Body, method.ExpressionBody)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitConstructorDeclaration(ConstructorDeclarationSyntax node)
    {
        // What this(...) is given is worked out before anything else in the constructor, the guard included
        if (node.Initializer is { } initializer && initializer.IsKind(SyntaxKind.ThisConstructorInitializer) &&
            initializer.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>().Any(made => _model.GetTypeInfo(made).Type?.Locations.Any(l => l.IsInSource) == true))
        {
            throw new ArgumentException($"The constructor of {node.Identifier.Text} cannot make the game's own objects inside this(...)");
        }

        var constructor = (ConstructorDeclarationSyntax)base.VisitConstructorDeclaration(node)!;
        return constructor.ExpressionBody == null && constructor.Body == null
            ? constructor
            : constructor.WithBody(Body(node, constructor.Body, constructor.ExpressionBody)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitOperatorDeclaration(OperatorDeclarationSyntax node)
    {
        var method = (OperatorDeclarationSyntax)base.VisitOperatorDeclaration(node)!;
        return method.ExpressionBody == null && method.Body == null
            ? method
            : method.WithBody(Body(node, method.Body, method.ExpressionBody)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax node)
    {
        var method = (ConversionOperatorDeclarationSyntax)base.VisitConversionOperatorDeclaration(node)!;
        return method.ExpressionBody == null && method.Body == null
            ? method
            : method.WithBody(Body(node, method.Body, method.ExpressionBody)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitLocalFunctionStatement(LocalFunctionStatementSyntax node)
    {
        var function = (LocalFunctionStatementSyntax)base.VisitLocalFunctionStatement(node)!;
        return function.ExpressionBody == null && function.Body == null
            ? function
            : function.WithBody(Body(node, function.Body, function.ExpressionBody)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitAccessorDeclaration(AccessorDeclarationSyntax node)
    {
        var accessor = (AccessorDeclarationSyntax)base.VisitAccessorDeclaration(node)!;
        return accessor.ExpressionBody == null && accessor.Body == null
            ? accessor
            : accessor.WithBody(Body(node, accessor.Body, accessor.ExpressionBody)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitPropertyDeclaration(PropertyDeclarationSyntax node)
    {
        var property = (PropertyDeclarationSyntax)base.VisitPropertyDeclaration(node)!;
        return property.ExpressionBody is not { } value
            ? property
            : property.WithAccessorList(Getter(value.Expression)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitIndexerDeclaration(IndexerDeclarationSyntax node)
    {
        var indexer = (IndexerDeclarationSyntax)base.VisitIndexerDeclaration(node)!;
        return indexer.ExpressionBody is not { } value
            ? indexer
            : indexer.WithAccessorList(Getter(value.Expression)).WithExpressionBody(null).WithSemicolonToken(default);
    }

    public override SyntaxNode? VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node) => Lambda(node, (LambdaExpressionSyntax)base.VisitSimpleLambdaExpression(node)!);

    public override SyntaxNode? VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node) =>
        Lambda(node, (LambdaExpressionSyntax)base.VisitParenthesizedLambdaExpression(node)!);

    public override SyntaxNode? VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node)
    {
        var method = (AnonymousMethodExpressionSyntax)base.VisitAnonymousMethodExpression(node)!;
        return method.WithBlock(With(Enter, method.Block));
    }

    public override SyntaxNode? VisitDestructorDeclaration(DestructorDeclarationSyntax node) =>
        throw new ArgumentException($"{node.Identifier.Text} cannot have a finalizer");

    public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
    {
        var type = (ClassDeclarationSyntax)base.VisitClassDeclaration(node)!;
        return node.Modifiers.Any(SyntaxKind.StaticKeyword) ? type : Marked(type);
    }

    public override SyntaxNode? VisitStructDeclaration(StructDeclarationSyntax node)
    {
        var type = (StructDeclarationSyntax)base.VisitStructDeclaration(node)!;
        return HasStartingValues(node) ? Marked(type) : type;
    }

    public override SyntaxNode? VisitRecordDeclaration(RecordDeclarationSyntax node)
    {
        var symbol = _model.GetDeclaredSymbol(node)!;
        var type = (RecordDeclarationSyntax)base.VisitRecordDeclaration(node)!;

        if (!symbol.IsValueType || HasStartingValues(node))
        {
            type = (RecordDeclarationSyntax)Marked(type);
        }

        // The text of a record is written by the compiler. This is the same text, with the guard first
        if (ReferenceEquals(symbol.DeclaringSyntaxReferences[0].GetSyntax(), node) && !WritesItsOwnText(symbol))
        {
            type = Opened(type).AddMembers(ParseMemberDeclaration($$"""
                public override string ToString()
                {
                    {{Guard}}.Enter();
                    var text = new global::System.Text.StringBuilder("{{symbol.Name}} { ");
                    if (PrintMembers(text)) { text.Append(' '); }
                    return text.Append('}').ToString();
                }
                """)!);
        }

        return type;
    }

    private static bool WritesItsOwnText(INamedTypeSymbol record)
    {
        for (var type = record; type != null; type = type.BaseType)
        {
            if (type.GetMembers("ToString").OfType<IMethodSymbol>().Any(m => m.Parameters.IsEmpty && !m.IsImplicitlyDeclared && (m.IsSealed || SymbolEqualityComparer.Default.Equals(type, record))))
            {
                return true;
            }
        }

        return false;
    }

    // A struct runs starting values only through a constructor of its own, and only then may it have one more
    private static bool HasStartingValues(TypeDeclarationSyntax type) =>
        type.ParameterList != null || type.Members.Any(m => m is PropertyDeclarationSyntax { Initializer: not null } ||
            m is FieldDeclarationSyntax field && !field.Modifiers.Any(SyntaxKind.StaticKeyword) && !field.Modifiers.Any(SyntaxKind.ConstKeyword) && field.Declaration.Variables.Any(v => v.Initializer != null));

    // Starting values are worked out in the order they are written, so the mark goes first
    private TypeDeclarationSyntax Marked(TypeDeclarationSyntax type)
    {
        type = Opened(type);
        return type.WithMembers(type.Members.Insert(0, ParseMemberDeclaration($"private readonly {Guard}.Mark __guard{_marks++} = {Guard}.Enter();")!));
    }

    private static T Opened<T>(T type) where T : TypeDeclarationSyntax =>
        type.OpenBraceToken.IsKind(SyntaxKind.OpenBraceToken)
            ? type
            : (T)type.WithSemicolonToken(default).WithOpenBraceToken(Token(SyntaxKind.OpenBraceToken)).WithCloseBraceToken(Token(SyntaxKind.CloseBraceToken));

    private LambdaExpressionSyntax Lambda(LambdaExpressionSyntax original, LambdaExpressionSyntax lambda) =>
        lambda.Block is { } block
            ? lambda.WithBlock(With(Enter, block))
            : lambda.WithExpressionBody(null).WithBlock(Block(Enter, Result(lambda.ExpressionBody!, _model.GetSymbolInfo(original).Symbol is IMethodSymbol { ReturnsVoid: true })));

    private BlockSyntax Body(SyntaxNode original, BlockSyntax? body, ArrowExpressionClauseSyntax? arrow) =>
        body != null ? With(Enter, body) : Block(Enter, Result(arrow!.Expression, _model.GetDeclaredSymbol(original) is IMethodSymbol { ReturnsVoid: true }));

    private static AccessorListSyntax Getter(ExpressionSyntax value) =>
        AccessorList(SingletonList(AccessorDeclaration(SyntaxKind.GetAccessorDeclaration, Block(Enter, Result(value, isVoid: false)))));

    private static StatementSyntax Result(ExpressionSyntax value, bool isVoid) => value switch
    {
        ThrowExpressionSyntax thrown => ThrowStatement(thrown.Expression),
        _ when isVoid => ExpressionStatement(value),
        _ => ReturnStatement(value),
    };

    private static BlockSyntax With(StatementSyntax guard, StatementSyntax body) =>
        body is BlockSyntax block ? block.WithStatements(block.Statements.Insert(0, guard)) : Block(guard, body);
}
