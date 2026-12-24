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
    public void Generate_ConstrainedGenericRequests_PreservesConstraintsAndEffectiveAccessibility()
    {
        // Arrange
        const string Source = """
            #nullable enable
            using SecureHive.MediatR;

            namespace Sample;

            public interface IMarker;
            public sealed record Read<T>(T Value) : IQuery<T> where T : class, IMarker, new();

            internal class Outer<T> where T : class?
            {
                public class Middle<TNumber> where TNumber : unmanaged
                {
                    public sealed record Read<TValue>(T Value, TNumber Number) : IQuery<TValue> where TValue : T;
                }
            }
            """;

        // Act
        var result = RunGenerator(Source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Contains("public static global::System.Threading.Tasks.ValueTask<T> SendAsync<T>", generated);
        Assert.Contains("where T : class, global::Sample.IMarker, new()", generated);
        Assert.Contains("internal static global::System.Threading.Tasks.ValueTask<TValue> SendAsync<T, TNumber, TValue>", generated);
        Assert.Contains("where T : class? where TNumber : unmanaged where TValue : T", generated);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    [Theory]
    [InlineData("public class Outer { private sealed record Hidden : ICommand; }")]
    [InlineData("file sealed record Hidden : ICommand;")]
    [InlineData("file class Outer { public sealed record Hidden : ICommand; }")]
    [InlineData("public class Outer { private class Response; public sealed record Hidden : IQuery<Response[]>; }")]
    public void Generate_InaccessibleRequest_ReportsDiagnosticAndSkipsDispatch(string declaration)
    {
        // Arrange
        var source = $$"""
            using SecureHive.MediatR;

            {{declaration}}
            public sealed record Visible : ICommand;
            """;

        // Act
        var result = RunGenerator(source);

        // Assert
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("SHMED003", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("Hidden", diagnostic.GetMessage(), StringComparison.Ordinal);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Contains("global::Visible request", generated);
        Assert.DoesNotContain("Hidden", generated);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(item => item.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("Hidden", "internal")]
    [InlineData("System.Collections.Generic.List<Hidden>", "internal")]
    [InlineData("Hidden[]", "internal")]
    [InlineData("Container.Nested", "internal")]
    [InlineData("(int, Hidden)", "internal")]
    [InlineData("System.Collections.Generic.List<int[]>", "public")]
    public void Generate_PublicRequest_UsesResponseAccessibility(string responseType, string expectedAccessibility)
    {
        // Arrange
        var source = $$"""
            using SecureHive.MediatR;

            namespace Sample;

            internal sealed class Hidden;

            internal static class Container
            {
                public sealed class Nested;
            }

            public sealed record Read : IQuery<{{responseType}}>;
            """;

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Contains($"    {expectedAccessibility} static global::System.Threading.Tasks.ValueTask<", generated);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("", "[GlobalPipelineBehavior]", "IResult")]
    [InlineData("[PipelineBehavior(typeof(ResultBehavior<,>))]", "", "IResult")]
    [InlineData("", "[GlobalPipelineBehavior]", "IResult<int>")]
    [InlineData("[PipelineBehavior(typeof(ResultBehavior<,>))]", "", "IResult<int>")]
    public void Generate_ResponseIsConstraintInterface_AppliesBehavior(string handlerAttribute, string behaviorAttribute, string responseType)
    {
        // Arrange
        var source = $$"""
            using SecureHive.MediatR;
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public interface IResult;
            public interface IResult<T>;

            public sealed record Read : IQuery<{{responseType}}>;

            {{handlerAttribute}}
            public sealed class ReadHandler : IQueryHandler<Read, {{responseType}}>
            {
                public ValueTask<{{responseType}}> HandleAsync(Read request, CancellationToken cancellationToken) => throw new NotSupportedException();
            }

            {{behaviorAttribute}}
            public sealed class ResultBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
                where TResponse : {{responseType}}
            {
                public static ValueTask<TResponse> HandleAsync(IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
            }
            """;

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Contains("next = () => InvokeBehavior<global::Sample.ResultBehavior<global::Sample.Read, global::Sample.IResult", generated);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("[GlobalPipelineBehavior]", "")]
    [InlineData("", "[PipelineBehavior(typeof(CommandBehavior))] [PipelineBehavior(typeof(QueryBehavior<>))]")]
    public void Generate_BehaviorForRequestInterface_AppliesToImplementingRequests(string behaviorAttribute, string handlerAttributes)
    {
        // Arrange
        var source = $$"""
            using SecureHive.MediatR;
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public readonly record struct Write : ICommand;
            public sealed record Read : IQuery<int>;

            {{handlerAttributes}}
            public sealed class Handler : ICommandHandler<Write>, IQueryHandler<Read, int>
            {
                public ValueTask HandleAsync(Write request, CancellationToken cancellationToken) => ValueTask.CompletedTask;
                public ValueTask<int> HandleAsync(Read request, CancellationToken cancellationToken) => ValueTask.FromResult(1);
            }

            {{behaviorAttribute}}
            public sealed class CommandBehavior : IPipelineBehavior<IRequest>
            {
                public static ValueTask HandleAsync(IServiceProvider services, IRequest request, RequestHandlerDelegate next, CancellationToken cancellationToken) => next();
            }

            {{behaviorAttribute}}
            public sealed class QueryBehavior<TResponse> : IPipelineBehavior<IRequest<TResponse>, TResponse>
            {
                public static ValueTask<TResponse> HandleAsync(IServiceProvider services, IRequest<TResponse> request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
            }
            """;

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Contains("InvokeBehavior<global::Sample.CommandBehavior, global::SecureHive.MediatR.IRequest>(", generated);
        Assert.Contains("InvokeBehavior<global::Sample.QueryBehavior<global::System.Int32>, global::SecureHive.MediatR.IRequest<global::System.Int32>, global::System.Int32>(", generated);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("CommandBehavior<>")]
    [InlineData("CommandBehavior<Other>")]
    [InlineData("Unrelated<>")]
    public void Generate_IncompatibleHandlerBehavior_ReportsError(string behaviorType)
    {
        // Arrange
        var source = $$"""
            using SecureHive.MediatR;
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record Other : ICommand;
            public sealed record Read : IQuery<int>;

            [PipelineBehavior(typeof({{behaviorType}}))]
            public sealed class ReadHandler : IQueryHandler<Read, int>
            {
                public ValueTask<int> HandleAsync(Read request, CancellationToken cancellationToken) => ValueTask.FromResult(1);
            }

            public sealed class CommandBehavior<TRequest> : IPipelineBehavior<TRequest> where TRequest : IRequest
            {
                public static ValueTask HandleAsync(IServiceProvider services, TRequest request, RequestHandlerDelegate next, CancellationToken cancellationToken) => next();
            }

            public sealed class Unrelated<T>;
            """;

        // Act
        var result = RunGenerator(source);

        // Assert
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("SHMED004", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.StartsWith("PipelineBehavior(", source[diagnostic.Location.SourceSpan.Start..], StringComparison.Ordinal);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(item => item.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("public sealed class Unrelated { public int Value => 2; }", true)]
    [InlineData("public sealed record Added : SecureHive.MediatR.ICommand;", false)]
    public void Generate_CompilationEdited_RegeneratesOnlyForRelevantChanges(string editedSource, bool expectedCached)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var source = CreateGlobalBehaviorSource("services.AddGlobalPipelineBehavior(typeof(FirstBehavior<,>));");
        var unrelatedTree = CSharpSyntaxTree.ParseText("public sealed class Unrelated { public int Value => 1; }", cancellationToken: cancellationToken);
        var compilation = CSharpCompilation.Create(
            assemblyName: "GeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, cancellationToken: cancellationToken), unrelatedTree],
            references: GetReferences(),
            options: new(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(
                [new MediatorSourceGenerator().AsSourceGenerator()],
                driverOptions: new(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true))
            .RunGenerators(compilation, cancellationToken);
        var editedCompilation = compilation.ReplaceSyntaxTree(
            unrelatedTree,
            CSharpSyntaxTree.ParseText(editedSource, cancellationToken: cancellationToken));

        // Act
        var result = driver.RunGenerators(editedCompilation, cancellationToken).GetRunResult().Results.Single();

        // Assert
        var outputs = result.TrackedOutputSteps.SelectMany(step => step.Value).SelectMany(step => step.Outputs).ToArray();
        Assert.NotEmpty(outputs);
        Assert.Equal(expectedCached, outputs.All(output => output.Reason == IncrementalStepRunReason.Cached));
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

        Assert.Contains("InvokeBehavior<global::Sample.AuditBehavior, global::Sample.Increment, global::System.Int32>(serviceProvider, request, nextBehavior, cancellationToken)", generated);
        Assert.DoesNotContain("GeneratedPipelineBehaviorAttribute", generated);
    }

    [Fact]
    public void Generate_HandlerWithMultipleRequests_AppliesEachCompatibleBehavior()
    {
        // Arrange
        const string Source = """
            using SecureHive.MediatR;
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public sealed record First : ICommand;
            public readonly record struct Second : ICommand;

            [PipelineBehavior(typeof(Audit<>))]
            [PipelineBehavior(typeof(Shared))]
            [PipelineBehavior(typeof(SecondOnly))]
            public sealed class Handler : ICommandHandler<First>, ICommandHandler<Second>
            {
                public ValueTask HandleAsync(First request, CancellationToken cancellationToken) => ValueTask.CompletedTask;
                public ValueTask HandleAsync(Second request, CancellationToken cancellationToken) => ValueTask.CompletedTask;
            }

            public sealed class Audit<TRequest> : IPipelineBehavior<TRequest> where TRequest : IRequest
            {
                public static ValueTask HandleAsync(IServiceProvider services, TRequest request, RequestHandlerDelegate next, CancellationToken cancellationToken)
                    => next();
            }

            public sealed class SecondOnly : IPipelineBehavior<Second>
            {
                public static ValueTask HandleAsync(IServiceProvider services, Second request, RequestHandlerDelegate next, CancellationToken cancellationToken)
                    => next();
            }

            public sealed class Shared : IPipelineBehavior<IRequest>
            {
                static ValueTask IPipelineBehavior<IRequest>.HandleAsync(IServiceProvider services, IRequest request, RequestHandlerDelegate next, CancellationToken cancellationToken)
                    => next();
            }
            """;

        // Act
        var result = RunGenerator(Source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Contains("InvokeBehavior<global::Sample.Audit<global::Sample.First>, global::Sample.First>", generated);
        Assert.Contains("InvokeBehavior<global::Sample.Audit<global::Sample.Second>, global::Sample.Second>", generated);
        Assert.Contains("InvokeBehavior<global::Sample.SecondOnly, global::Sample.Second>", generated);
        Assert.Equal(2, generated.Split('\n').Count(line => line.Contains("InvokeBehavior<global::Sample.Shared, global::SecureHive.MediatR.IRequest>", StringComparison.Ordinal)));
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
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
        const string OuterCall = "InvokeBehavior<global::Sample.OuterBehavior<global::Sample.Increment, global::System.Int32>,";
        const string InnerCall = "InvokeBehavior<global::Sample.InnerBehavior<global::Sample.Increment, global::System.Int32>,";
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

            [GlobalPipelineBehavior]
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

        Assert.Contains("InvokeBehavior<global::Sample.AuditBehavior<global::Sample.Increment>, global::Sample.Increment>(serviceProvider, request, nextBehavior, cancellationToken)", generated);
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

            [GlobalPipelineBehavior]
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
        Assert.Contains("global::Sample.PassThroughBehavior<global::Sample.FindName, global::System.String?>,", generated);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    [Theory]
    [InlineData("", "[GlobalPipelineBehavior]")]
    [InlineData("[PipelineBehavior(typeof(ResultBehavior<,>), Order = 1)]", "")]
    [InlineData("[PipelineBehavior(typeof(ResultBehavior<,>), Order = 1)]", "[GlobalPipelineBehavior]")]
    [InlineData("[PipelineBehavior(typeof(ResultBehavior<Wrapped, int>), Order = 1)]", "[GlobalPipelineBehavior]")]
    public void Generate_BehaviorForWrappedResponse_InfersWrappedType(string handlerAttribute, string behaviorAttribute)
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

            {{behaviorAttribute}}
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
        Assert.Contains("global::Sample.ResultBehavior<global::Sample.Wrapped, global::System.Int32>,", generated);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generate_UnmarkedBehavior_IsNotApplied()
    {
        // Arrange
        var source = CreateGlobalBehaviorSource(registration: "");

        // Act
        var result = RunGenerator(source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        // Assert
        Assert.DoesNotContain("Behavior", generated);
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData("services.AddGlobalPipelineBehavior(typeof(FirstBehavior<,>));")]
    [InlineData("services?.AddGlobalPipelineBehavior(order: 5, behaviorType: typeof(FirstBehavior<,>));")]
    [InlineData("ServiceCollectionExtensions.AddGlobalPipelineBehavior(services, typeof(FirstBehavior<Increment, int>));")]
    public void Generate_RegisteredGlobalBehavior_GeneratesStaticWrapper(string registration)
    {
        // Arrange
        var source = CreateGlobalBehaviorSource(registration);

        // Act
        var result = RunGenerator(source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        // Assert
        Assert.Single(generated.Split('\n'), line => line.Contains("next = () => InvokeBehavior<", StringComparison.Ordinal));
        Assert.Contains("global::Sample.FirstBehavior<global::Sample.Increment, global::System.Int32>,", generated);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("", "[GlobalPipelineBehavior(Order = 2)]", "[GlobalPipelineBehavior(Order = 1)]", "")]
    [InlineData("services.AddGlobalPipelineBehavior(typeof(FirstBehavior<,>), 3);", "[GlobalPipelineBehavior(Order = 1)]", "[GlobalPipelineBehavior(Order = 2)]", "")]
    [InlineData("services.AddGlobalPipelineBehavior(typeof(FirstBehavior<,>), 1);", "", "[GlobalPipelineBehavior(Order = 2)]", "[PipelineBehavior(typeof(FirstBehavior<,>), Order = 3)]")]
    public void Generate_GlobalBehaviorOrders_AppliesMostSpecificOrderOnce(string registration, string firstAttribute, string secondAttribute, string handlerAttribute)
    {
        // Arrange
        var source = CreateGlobalBehaviorSource(registration, firstAttribute, secondAttribute, handlerAttribute);

        // Act
        var result = RunGenerator(source);
        var calls = GetGeneratedText(result, "GeneratedMediatorExtensions")
            .Split('\n')
            .Where(line => line.Contains("next = () => InvokeBehavior<", StringComparison.Ordinal))
            .ToArray();

        // Assert
        Assert.Collection(
            calls,
            innermost => Assert.Contains("FirstBehavior", innermost, StringComparison.Ordinal),
            outermost => Assert.Contains("SecondBehavior", outermost, StringComparison.Ordinal));
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Generate_IgnoreGlobalPipelineBehavior_SkipsAllGlobalBehaviors()
    {
        // Arrange
        var source = CreateGlobalBehaviorSource(
            registration: "services.AddGlobalPipelineBehavior(typeof(FirstBehavior<,>));",
            secondAttribute: "[GlobalPipelineBehavior]",
            handlerAttribute: "[IgnoreGlobalPipelineBehavior]") + """

            public sealed record Other : ICommand<int>;
            """;

        // Act
        var result = RunGenerator(source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        // Assert
        Assert.DoesNotContain("Behavior<global::Sample.Increment,", generated);
        Assert.Contains("FirstBehavior<global::Sample.Other,", generated);
        Assert.Contains("SecondBehavior<global::Sample.Other,", generated);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Generate_IgnoreGlobalWithHandlerBehavior_KeepsHandlerBehavior()
    {
        // Arrange
        var source = CreateGlobalBehaviorSource(
            registration: "",
            firstAttribute: "[GlobalPipelineBehavior]",
            secondAttribute: "[GlobalPipelineBehavior]",
            handlerAttribute: "[IgnoreGlobalPipelineBehavior, PipelineBehavior(typeof(FirstBehavior<,>))]");

        // Act
        var result = RunGenerator(source);
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");

        // Assert
        Assert.Contains("FirstBehavior<global::Sample.Increment,", generated);
        Assert.DoesNotContain("SecondBehavior", generated);
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData("var type = typeof(FirstBehavior<,>); services.AddGlobalPipelineBehavior(type);")]
    [InlineData("var order = 1; services.AddGlobalPipelineBehavior(typeof(FirstBehavior<,>), order);")]
    [InlineData("services.AddGlobalPipelineBehavior(typeof(string));")]
    [InlineData("services.AddGlobalPipelineBehavior(typeof(HiddenBehavior<,>));")]
    public void Generate_InvalidGlobalRegistration_ReportsError(string registration)
    {
        // Arrange
        var source = CreateGlobalBehaviorSource(registration);

        // Act
        var result = RunGenerator(source);

        // Assert
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("SHMED002", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    }

    [Theory]
    [InlineData("", "[PipelineBehavior(typeof(AuditBehavior<,>))]", true)]
    [InlineData("[GlobalPipelineBehavior]", "[IgnoreGlobalPipelineBehavior]", false)]
    public void Generate_GenericHandlerWithRenamedTypeParameters_AppliesHandlerAttributes(string behaviorAttribute, string handlerAttribute, bool expectedApplied)
    {
        // Arrange
        var source = CreateBehaviorSource(
            request: "public sealed record Read<T>(T Value) : IQuery<int>;",
            handler: $"{handlerAttribute} public sealed class ReadHandler<TItem> : IQueryHandler<Read<TItem>, int> {{ public ValueTask<int> HandleAsync(Read<TItem> request, CancellationToken cancellationToken) => new(1); }}",
            behaviorAttribute: behaviorAttribute);

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Equal(expectedApplied, generated.Contains("AuditBehavior<global::Sample.Read<T>, global::System.Int32>", StringComparison.Ordinal));
        Assert.Empty(result.Diagnostics);
        AssertCompilesWithoutWarnings(result);
    }

    [Fact]
    public void Generate_BehaviorOnClosedGenericRequestHandler_ReportsError()
    {
        // Arrange
        var source = CreateBehaviorSource(
            request: "public sealed record Read<T>(T Value) : IQuery<int>;",
            handler: "[PipelineBehavior(typeof(AuditBehavior<,>))] public sealed class ReadHandler : IQueryHandler<Read<int>, int> { public ValueTask<int> HandleAsync(Read<int> request, CancellationToken cancellationToken) => new(1); }");

        // Act
        var result = RunGenerator(source);

        // Assert
        Assert.Equal("SHMED004", Assert.Single(result.Diagnostics).Id);
        AssertCompilesWithoutWarnings(result);
    }

    [Theory]
    [InlineData("struct", "int", true)]
    [InlineData("struct", "int?", false)]
    [InlineData("unmanaged", "int", true)]
    [InlineData("unmanaged", "int?", false)]
    [InlineData("unmanaged", "Managed", false)]
    [InlineData("notnull", "string", true)]
    [InlineData("notnull", "string?", false)]
    [InlineData("notnull", "int?", false)]
    [InlineData("class", "string", true)]
    [InlineData("class", "string?", false)]
    [InlineData("class?", "string?", true)]
    public void Generate_ConstrainedGlobalBehavior_AppliesOnlyToMatchingResponse(string constraint, string responseType, bool expectedApplied)
    {
        // Arrange
        var source = CreateBehaviorSource(
            request: $"public record struct Managed(string Value); public sealed record Read : IQuery<{responseType}>;",
            behaviorAttribute: "[GlobalPipelineBehavior]",
            responseConstraint: $"where TResponse : {constraint}");

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Equal(expectedApplied, generated.Contains("AuditBehavior<", StringComparison.Ordinal));
        Assert.Empty(result.Diagnostics);
        AssertCompilesWithoutWarnings(result);
    }

    [Theory]
    [InlineData("where T : notnull", true)]
    [InlineData("where T : struct", true)]
    [InlineData("where T : class", true)]
    [InlineData("where T : class?", false)]
    [InlineData("", false)]
    public void Generate_NotNullBehaviorForGenericResponse_RespectsTypeParameterConstraints(string requestConstraint, bool expectedApplied)
    {
        // Arrange
        var source = CreateBehaviorSource(
            request: $"public sealed record Read<T> : IQuery<T> {requestConstraint};",
            behaviorAttribute: "[GlobalPipelineBehavior]",
            responseConstraint: "where TResponse : notnull");

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Equal(expectedApplied, generated.Contains("AuditBehavior<", StringComparison.Ordinal));
        AssertCompilesWithoutWarnings(result);
    }

    [Theory]
    [InlineData("where T : new()", true)]
    [InlineData("where T : struct", true)]
    [InlineData("where T : unmanaged", true)]
    [InlineData("where T : class", false)]
    [InlineData("", false)]
    public void Generate_ConstructorBehaviorForGenericResponse_RespectsTypeParameterConstraints(string requestConstraint, bool expectedApplied)
    {
        // Arrange
        var source = CreateBehaviorSource(
            request: $"public sealed record Read<T> : IQuery<T> {requestConstraint};",
            behaviorAttribute: "[GlobalPipelineBehavior]",
            responseConstraint: "where TResponse : new()");

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Equal(expectedApplied, generated.Contains("AuditBehavior<", StringComparison.Ordinal));
        Assert.Empty(result.Diagnostics);
        AssertCompilesWithoutWarnings(result);
    }

    [Theory]
    [InlineData("List<string>", "IEnumerable<object>", true)]
    [InlineData("IEnumerable<string>", "IEnumerable<object>", true)]
    [InlineData("string[]", "IEnumerable<object>", true)]
    [InlineData("IComparer<object>", "IComparer<string>", true)]
    [InlineData("int", "IComparable<int>", true)]
    [InlineData("DayOfWeek", "Enum", true)]
    [InlineData("List<int>", "IEnumerable<object>", false)]
    [InlineData("List<object>", "IEnumerable<string>", false)]
    [InlineData("List<string>", "IList<object>", false)]
    [InlineData("int?", "IComparable", false)]
    [InlineData("Convertible", "Target", false)]
    public void Generate_ResponseTypeConstraint_FollowsConversionRules(string responseType, string constraint, bool expectedApplied)
    {
        // Arrange
        var source = "using System.Collections.Generic;\n" + CreateBehaviorSource(
            request: $$"""
                public class Target;
                public class Convertible { public static implicit operator Target(Convertible value) => new(); }
                public sealed record Read : IQuery<{{responseType}}>;
                """,
            behaviorAttribute: "[GlobalPipelineBehavior]",
            responseConstraint: $"where TResponse : {constraint}");

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Equal(expectedApplied, generated.Contains("AuditBehavior<", StringComparison.Ordinal));
        Assert.Empty(result.Diagnostics);
        AssertCompilesWithoutWarnings(result);
    }

    [Theory]
    [InlineData("List<string>", "object", "IEnumerable<TItem>", true)]
    [InlineData("List<object>", "string", "IEnumerable<TItem>", false)]
    [InlineData("List<string[]>", "object", "IEnumerable<TItem[]>", true)]
    [InlineData("List<object[]>", "string", "IEnumerable<TItem[]>", false)]
    [InlineData("Nested", "int", "Outer<TItem>.IInner", true)]
    [InlineData("Nested", "string", "Outer<TItem>.IInner", false)]
    [InlineData("Nested", "int", "Outer<TItem>.IInner<TItem>", true)]
    [InlineData("Nested", "string", "Outer<TItem>.IInner<TItem>", false)]
    public void Generate_ConstraintReferencesTypeParameter_FollowsConversionRules(string responseType, string itemType, string constraint, bool expectedApplied)
    {
        // Arrange
        var source = $$"""
            #nullable enable
            using SecureHive.MediatR;
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            public class Outer<T> { public interface IInner; public interface IInner<TInner>; }
            public class Nested : Outer<int>.IInner, Outer<int>.IInner<int>;
            public interface IItemQuery<TItem, TResponse> : IQuery<TResponse>;
            public sealed record Read : IItemQuery<{{itemType}}, {{responseType}}>;

            [GlobalPipelineBehavior]
            public sealed class ItemBehavior<TItem, TResponse> : IPipelineBehavior<IItemQuery<TItem, TResponse>, TResponse>
                where TResponse : {{constraint}}
            {
                public static ValueTask<TResponse> HandleAsync(IServiceProvider services, IItemQuery<TItem, TResponse> request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
            }
            """;

        // Act
        var result = RunGenerator(source);

        // Assert
        var generated = GetGeneratedText(result, "GeneratedMediatorExtensions");
        Assert.Equal(expectedApplied, generated.Contains("ItemBehavior<", StringComparison.Ordinal));
        Assert.Empty(result.Diagnostics);
        AssertCompilesWithoutWarnings(result);
    }

    [Fact]
    public void Generate_FileLocalGlobalBehavior_ReportsError()
    {
        // Arrange
        var source = CreateBehaviorSource(
            request: "public sealed record Read : IQuery<int>;",
            behaviorAttribute: "[GlobalPipelineBehavior]",
            behaviorAccessibility: "file");

        // Act
        var result = RunGenerator(source);

        // Assert
        Assert.Equal("SHMED002", Assert.Single(result.Diagnostics).Id);
        AssertCompilesWithoutWarnings(result);
    }

    [Fact]
    public void Generate_PrivateHandlerBehavior_ReportsError()
    {
        // Arrange
        var source = CreateBehaviorSource(
            request: "public sealed record Read : IQuery<int>;",
            handler: """
                [PipelineBehavior(typeof(HiddenBehavior))]
                public sealed class ReadHandler : IQueryHandler<Read, int>
                {
                    public ValueTask<int> HandleAsync(Read request, CancellationToken cancellationToken) => new(1);

                    private sealed class HiddenBehavior : IPipelineBehavior<Read, int>
                    {
                        public static ValueTask<int> HandleAsync(IServiceProvider services, Read request, RequestHandlerDelegate<int> next, CancellationToken cancellationToken) => next();
                    }
                }
                """);

        // Act
        var result = RunGenerator(source);

        // Assert
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("SHMED004", diagnostic.Id);
        Assert.Contains("not accessible", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        AssertCompilesWithoutWarnings(result);
    }

    private static string CreateBehaviorSource(
        string request,
        string handler = "",
        string behaviorAttribute = "",
        string behaviorAccessibility = "public",
        string responseConstraint = "")
    {
        return $$"""
            #nullable enable
            using SecureHive.MediatR;
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace Sample;

            {{request}}

            {{handler}}

            {{behaviorAttribute}}
            {{behaviorAccessibility}} sealed class AuditBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
                {{responseConstraint}}
            {
                public static ValueTask<TResponse> HandleAsync(IServiceProvider services, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
            }
            """;
    }

    private static void AssertCompilesWithoutWarnings(GeneratorRunResult result)
        => Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));

    private static string CreateGlobalBehaviorSource(
        string registration,
        string firstAttribute = "",
        string secondAttribute = "",
        string handlerAttribute = "")
    {
        return $$"""
            using Microsoft.Extensions.DependencyInjection;
            using SecureHive.MediatR;
            using System.Threading;
            using System.Threading.Tasks;
            using ServiceCollectionExtensions = SecureHive.MediatR.ServiceCollectionExtensions;

            namespace Sample;

            public sealed record Increment(int Value) : ICommand<int>;

            {{handlerAttribute}}
            public sealed class IncrementHandler : ICommandHandler<Increment, int>
            {
                public ValueTask<int> HandleAsync(Increment request, CancellationToken cancellationToken) => ValueTask.FromResult(request.Value + 1);
            }

            {{firstAttribute}}
            public sealed class FirstBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
            {
                public static ValueTask<TResponse> HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
            }

            {{secondAttribute}}
            public sealed class SecondBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                where TRequest : IRequest<TResponse>
            {
                public static ValueTask<TResponse> HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
            }

            public static class Startup
            {
                public static void Configure(IServiceCollection services)
                {
                    {{registration}}
                }

                private sealed class HiddenBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
                    where TRequest : IRequest<TResponse>
                {
                    public static ValueTask<TResponse> HandleAsync(System.IServiceProvider serviceProvider, TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
                }
            }
            """;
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
        references.Add(MetadataReference.CreateFromFile(typeof(ServiceCollectionExtensions).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Task).GetTypeInfo().Assembly.Location));

        return [.. references];
    }

    private sealed record GeneratorRunResult(
        ImmutableArray<SyntaxTree> GeneratedTrees,
        ImmutableArray<Diagnostic> Diagnostics,
        Compilation Compilation);
}
