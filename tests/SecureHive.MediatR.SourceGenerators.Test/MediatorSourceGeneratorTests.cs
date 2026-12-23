using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SecureHive.MediatR.SourceGenerators.Test;

public sealed class MediatorSourceGeneratorTests
{
    [Fact]
    public void Generate_CommandRequest_GeneratesConcreteSendAsync()
    {
        const string Source = """
            using SecureHive.MediatR;

            namespace Sample;

            public sealed record CreateUser(string Name) : ICommand<System.Guid>;
            """;

        var result = RunGenerator(Source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        Assert.Contains("public static global::System.Threading.Tasks.ValueTask<global::System.Guid> SendAsync(this global::SecureHive.MediatR.IMediator mediator, global::Sample.CreateUser request", generated);
        Assert.Contains("GetRequiredService<global::SecureHive.MediatR.IRequestHandler<global::Sample.CreateUser, global::System.Guid>>", generated);
        Assert.DoesNotContain("RequestHandlerDelegate", generated);
        Assert.Empty(result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_QueryRequest_GeneratesConcreteSendAsync()
    {
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            internal sealed class GetUserName : IQuery<string>;
            """;

        var result = RunGenerator(Source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        Assert.Contains("internal static global::System.Threading.Tasks.ValueTask<global::System.String> SendAsync(this global::SecureHive.MediatR.IMediator mediator, global::Sample.GetUserName request", generated);
        Assert.Contains("GetRequiredService<global::SecureHive.MediatR.IRequestHandler<global::Sample.GetUserName, global::System.String>>", generated);
        Assert.Empty(result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_RequestWithoutResponse_GeneratesConcreteSendAsync()
    {
        const string Source = """
            using SecureHive.MediatR;

            public readonly record struct RebuildIndex : ICommand;
            """;

        var result = RunGenerator(Source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        Assert.Contains("public static global::System.Threading.Tasks.ValueTask SendAsync(this global::SecureHive.MediatR.IMediator mediator, global::RebuildIndex request", generated);
        Assert.Contains("GetRequiredService<global::SecureHive.MediatR.IRequestHandler<global::RebuildIndex>>", generated);
        Assert.Empty(result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_RequestWithHandler_CompilesWithMediatorContracts()
    {
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record Increment(int Value) : ICommand<int>;

            public sealed class IncrementHandler : ICommandHandler<Increment, int>
            {
                public ValueTask<int> HandleAsync(Increment request, CancellationToken cancellationToken)
                {
                    return ValueTask.FromResult(request.Value + 1);
                }
            }
            """;

        var result = RunGenerator(Source);
        var compilation = result.Compilation;

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_PlainRequestWithHandler_CompilesWithMediatorContracts()
    {
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record Increment(int Value) : IRequest<int>;

            public sealed class IncrementHandler : IRequestHandler<Increment, int>
            {
                public ValueTask<int> HandleAsync(Increment request, CancellationToken cancellationToken)
                {
                    return ValueTask.FromResult(request.Value + 1);
                }
            }
            """;

        var result = RunGenerator(Source);
        var compilation = result.Compilation;

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_RequestPipelineBehaviorAttribute_DoesNotGeneratePipelineMetadata()
    {
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            [PipelineBehavior(typeof(AuditBehavior), Order = 5)]
            public sealed record Increment(int Value) : ICommand<int>;

            public sealed class AuditBehavior;
            """;

        var result = RunGenerator(Source);
        var generated = result.GeneratedTrees
            .Select(tree => tree.GetText(TestContext.Current.CancellationToken).ToString())
            .SingleOrDefault(text => text.Contains("GeneratedPipelineBehaviorAttribute", StringComparison.Ordinal));

        Assert.Null(generated);
    }

    [Fact]
    public void Generate_HandlerPipelineBehaviorAttribute_GeneratesStaticWrapper()
    {
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record Increment(int Value) : ICommand<int>;

            [PipelineBehavior(typeof(AuditBehavior), Order = 10)]
            public sealed class IncrementHandler : ICommandHandler<Increment, int>
            {
                public ValueTask<int> HandleAsync(Increment request, CancellationToken cancellationToken)
                {
                    return ValueTask.FromResult(request.Value + 1);
                }
            }

            public sealed class AuditBehavior : IPipelineBehavior<Increment, int>
            {
                public static ValueTask<int> HandleAsync(System.IServiceProvider serviceProvider, Increment request, RequestHandlerDelegate<int> next, CancellationToken cancellationToken)
                {
                    return next();
                }
            }
            """;

        var result = RunGenerator(Source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        Assert.Contains("global::Sample.AuditBehavior.HandleAsync(serviceProvider, request, nextBehavior, cancellationToken)", generated);
        Assert.DoesNotContain("GeneratedPipelineBehaviorAttribute", generated);
    }

    [Fact]
    public void Generate_OrderedGenericBehaviorAttributes_GeneratesStaticWrappersInOrder()
    {
        // Arrange
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record Increment(int Value) : ICommand<int>;

            [PipelineBehavior(typeof(OuterBehavior<,>), Order = 1)]
            [PipelineBehavior(typeof(InnerBehavior<,>), Order = 2)]
            public sealed class IncrementHandler : ICommandHandler<Increment, int>
            {
                public ValueTask<int> HandleAsync(Increment request, CancellationToken cancellationToken)
                {
                    return ValueTask.FromResult(request.Value + 1);
                }
            }

            public sealed class OuterBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
            {
                public static ValueTask<TResponse> HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
                {
                    return next();
                }
            }

            public sealed class InnerBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
            {
                public static ValueTask<TResponse> HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
                {
                    return next();
                }
            }
            """;

        // Act
        var result = RunGenerator(Source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        // Assert
        const string OuterCall = "global::Sample.OuterBehavior<global::Sample.Increment, global::System.Int32>.HandleAsync(serviceProvider, request, nextBehavior, cancellationToken)";
        const string InnerCall = "global::Sample.InnerBehavior<global::Sample.Increment, global::System.Int32>.HandleAsync(serviceProvider, request, nextBehavior, cancellationToken)";
        Assert.Contains(OuterCall, generated);
        Assert.Contains(InnerCall, generated);
        Assert.True(generated.IndexOf(InnerCall, StringComparison.Ordinal) < generated.IndexOf(OuterCall, StringComparison.Ordinal));
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_DuplicateHandlers_ReportsWarning()
    {
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record Increment(int Value) : ICommand<int>;

            public sealed class FirstIncrementHandler : ICommandHandler<Increment, int>
            {
                public ValueTask<int> HandleAsync(Increment request, CancellationToken cancellationToken)
                {
                    return ValueTask.FromResult(request.Value + 1);
                }
            }

            public sealed class SecondIncrementHandler : ICommandHandler<Increment, int>
            {
                public ValueTask<int> HandleAsync(Increment request, CancellationToken cancellationToken)
                {
                    return ValueTask.FromResult(request.Value + 2);
                }
            }
            """;

        var result = RunGenerator(Source);
        var diagnostic = Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "SHMED001"));

        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("global::Sample.Increment", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("global::Sample.FirstIncrementHandler", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("global::Sample.SecondIncrementHandler", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_GlobalPipelineBehavior_GeneratesStaticWrapper()
    {
        const string Source = """
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            internal interface IAuditedCommand : ICommand;

            public sealed record Increment(int Value) : ICommand, IAuditedCommand;

            public sealed record Reset : ICommand;

            internal sealed class AuditBehavior<TRequest> : IPipelineBehavior<TRequest>
                where TRequest : IAuditedCommand
            {
                public static ValueTask HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate next, CancellationToken cancellationToken)
                {
                    return next();
                }
            }
            """;

        var result = RunGenerator(Source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        Assert.Contains("global::Sample.AuditBehavior<global::Sample.Increment>.HandleAsync(serviceProvider, request, nextBehavior, cancellationToken)", generated);
        Assert.DoesNotContain("PipelineBehaviorInvoker", generated);
        Assert.DoesNotContain("PipelineBehaviorRegistration", generated);
        Assert.DoesNotContain("GetServices", generated);
        Assert.DoesNotContain("global::Sample.AuditBehavior<global::Sample.Reset>", generated);
        Assert.Empty(result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_NullableResponse_PreservesNullableAnnotation()
    {
        // Arrange
        const string Source = """
            #nullable enable
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record FindName(int Id) : IQuery<string?>;

            public sealed class PassThroughBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
            {
                public static ValueTask<TResponse> HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
                {
                    return next();
                }
            }
            """;

        // Act
        var result = RunGenerator(Source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        // Assert
        Assert.Contains("ValueTask<global::System.String?> SendAsync(", generated);
        Assert.Contains("global::Sample.PassThroughBehavior<global::Sample.FindName, global::System.String?>.HandleAsync(", generated);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[PipelineBehavior(typeof(ResultBehavior<,>), Order = 1)]")]
    public void Generate_BehaviorForWrappedResponse_InfersWrappedType(string handlerAttribute)
    {
        // Arrange
        var source = $$"""
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public readonly record struct Result<T>(T Value);

            public sealed record Wrapped : IQuery<Result<int>>;

            public sealed record Plain : IQuery<int>;

            {{handlerAttribute}}
            public sealed class WrappedHandler : IQueryHandler<Wrapped, Result<int>>
            {
                public ValueTask<Result<int>> HandleAsync(Wrapped request, CancellationToken cancellationToken)
                {
                    return ValueTask.FromResult(new Result<int>(1));
                }
            }

            public sealed class ResultBehavior<TRequest, TValue> : IPipelineBehavior<TRequest, Result<TValue>>
                where TRequest : IRequest<Result<TValue>>
            {
                public static ValueTask<Result<TValue>> HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<Result<TValue>> next, CancellationToken cancellationToken)
                {
                    return next();
                }
            }
            """;

        // Act
        var result = RunGenerator(source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        // Assert
        Assert.Single(generated.Split('\n'), line => line.Contains("ResultBehavior", StringComparison.Ordinal));
        Assert.Contains("global::Sample.ResultBehavior<global::Sample.Wrapped, global::System.Int32>.HandleAsync(", generated);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    private static GeneratorRunResult RunGenerator(string source)
    {
        var compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)],
            references: GetReferences(),
            options: new(OutputKind.DynamicallyLinkedLibrary));

        var generator = new MediatorSourceGenerator();
        var driver = CSharpGeneratorDriver.Create(generator)
            .RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out _);

        var runResult = driver.GetRunResult()
            .Results
            .Single();

        return new(
            [.. runResult.GeneratedSources.Select(sourceText => sourceText.SyntaxTree)],
            runResult.Diagnostics,
            updatedCompilation);
    }

    private static string GetGeneratedText(GeneratorRunResult result, string marker)
    {
        return result.GeneratedTrees
            .Select(tree => tree.GetText(TestContext.Current.CancellationToken).ToString())
            .Single(text => text.Contains(marker, StringComparison.Ordinal));
    }

    private static ImmutableArray<MetadataReference> GetReferences()
    {
        var trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?.Split(Path.PathSeparator) ?? [];
        var references = trustedAssemblies
            .Select(path => MetadataReference.CreateFromFile(path))
            .ToList();

        references.Add(MetadataReference.CreateFromFile(typeof(IRequest).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Task).GetTypeInfo().Assembly.Location));

        return [.. references];
    }

    private sealed record GeneratorRunResult(
        ImmutableArray<SyntaxTree> GeneratedTrees,
        ImmutableArray<Diagnostic> Diagnostics,
        Compilation Compilation);
}
