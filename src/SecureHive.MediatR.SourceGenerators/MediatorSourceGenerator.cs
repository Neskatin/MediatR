using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

[Generator(LanguageNames.CSharp)]
public sealed class MediatorSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var requests = RequestProvider.Collect(context);
        var pipelineBehaviors = PipelineBehaviorProvider.Collect(context);
        var handlerDiagnostics = HandlerDiagnosticsProvider.Collect(context);

        context.RegisterSourceOutput(handlerDiagnostics, static (sourceContext, diagnostics) =>
        {
            foreach (var diagnostic in diagnostics)
            {
                sourceContext.ReportDiagnostic(diagnostic);
            }
        });

        context.RegisterSourceOutput(requests.Combine(pipelineBehaviors), static (sourceContext, collected) =>
        {
            foreach (var diagnostic in collected.Left.Diagnostics)
            {
                sourceContext.ReportDiagnostic(diagnostic);
            }

            foreach (var diagnostic in collected.Right.Diagnostics)
            {
                sourceContext.ReportDiagnostic(diagnostic);
            }

            if (collected.Left.Requests.Length == 0)
            {
                return;
            }

            sourceContext.AddSource(
                "SecureHive.MediatR.GeneratedSendAsync.g.cs",
                MediatorExtensionSourceWriter.Generate(collected.Left.Requests, collected.Right.Behaviors));
        });
    }
}
