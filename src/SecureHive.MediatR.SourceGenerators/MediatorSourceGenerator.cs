using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

[Generator(LanguageNames.CSharp)]
public sealed class MediatorSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var requests = RequestProvider.Collect(context);
        var pipelineBehaviors = PipelineBehaviorProvider.Collect(context);

        RegisterDiagnostics(context, HandlerDiagnosticsProvider.Collect(context));
        RegisterDiagnostics(context, requests.Select(static (result, _) => result.Diagnostics));
        RegisterDiagnostics(context, pipelineBehaviors.Select(static (result, _) => result.Diagnostics));

        // Diagnostics carry source locations, so they stay out of the models that decide whether to regenerate the source.
        var requestTypes = requests
            .Select(static (result, _) => result.Requests)
            .WithComparer(ImmutableArrayComparer<RequestType>.Instance);
        var behaviorTypes = pipelineBehaviors
            .Select(static (result, _) => result.Behaviors)
            .WithComparer(ImmutableArrayComparer<PipelineBehaviorType>.Instance);

        context.RegisterSourceOutput(requestTypes.Combine(behaviorTypes), static (sourceContext, collected) =>
        {
            if (collected.Left.Length == 0)
            {
                return;
            }

            sourceContext.AddSource(
                "SecureHive.MediatR.GeneratedSendAsync.g.cs",
                MediatorExtensionSourceWriter.Generate(collected.Left, collected.Right));
        });
    }

    private static void RegisterDiagnostics(
        IncrementalGeneratorInitializationContext context,
        IncrementalValueProvider<ImmutableArray<Diagnostic>> diagnostics)
    {
        context.RegisterSourceOutput(
            diagnostics.WithComparer(ImmutableArrayComparer<Diagnostic>.Instance),
            static (sourceContext, collected) =>
            {
                foreach (var diagnostic in collected)
                {
                    sourceContext.ReportDiagnostic(diagnostic);
                }
            });
    }
}
