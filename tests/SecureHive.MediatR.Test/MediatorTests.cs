using Microsoft.Extensions.DependencyInjection;

namespace SecureHive.MediatR.Test;

public sealed class MediatorTests
{
    [Fact]
    public async Task SendAsync_Command_DispatchesToRegisteredHandler()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddSingleton(new List<string>())
            .AddSingleton<Counter>()
            .AddTransient<IRequestHandler<IncrementCounter>, IncrementCounterHandler>()
            .AddSecureHiveMediator();

        await using var provider = services.BuildServiceProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        // Act
        await mediator.SendAsync(new IncrementCounter(3), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, provider.GetRequiredService<Counter>().Value);
    }

    [Fact]
    public async Task SendAsync_Query_DispatchesToRegisteredHandler()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddSingleton(new Counter { Value = 7 })
            .AddTransient<IRequestHandler<GetCounter, int>, GetCounterHandler>()
            .AddSecureHiveMediator();

        await using var provider = services.BuildServiceProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        // Act
        var value = await mediator.SendAsync(new GetCounter(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(7, value);
    }

    [Fact]
    public async Task SendAsync_GlobalRequestBehavior_RunsBehavior()
    {
        // Arrange
        var events = new List<string>();
        var services = new ServiceCollection()
            .AddSingleton(events)
            .AddSingleton<Counter>()
            .AddTransient<IRequestHandler<IncrementCounter>, IncrementCounterHandler>()
            .AddSecureHiveMediator();

        await using var provider = services.BuildServiceProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        // Act
        await mediator.SendAsync(new IncrementCounter(2), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["before IncrementCounter", "after IncrementCounter"], events);
    }

    [Fact]
    public async Task SendAsync_SpecificGeneratedBehavior_RunsBehavior()
    {
        // Arrange
        var events = new List<string>();
        var services = new ServiceCollection()
            .AddSingleton(events)
            .AddSingleton<Counter>()
            .AddTransient<IRequestHandler<SpecificCounterCommand>, SpecificCounterHandler>()
            .AddSecureHiveMediator();

        await using var provider = services.BuildServiceProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        // Act
        await mediator.SendAsync(new SpecificCounterCommand(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["specific before", "specific after"], events);
    }

    [Fact]
    public async Task SendAsync_MultipleSpecificGeneratedBehaviors_RunsInOrder()
    {
        // Arrange
        var events = new List<string>();
        var services = new ServiceCollection()
            .AddSingleton(events)
            .AddTransient<IRequestHandler<OrderedCounterCommand>, OrderedCounterHandler>()
            .AddSecureHiveMediator();

        await using var provider = services.BuildServiceProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        // Act
        await mediator.SendAsync(new OrderedCounterCommand(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["first before", "second before", "handler", "second after", "first after"], events);
    }

    [Theory]
    [InlineData(10, 2, 5, null)]
    [InlineData(10, 0, 0, "Divisor must not be zero.")]
    public async Task SendAsync_ConsumerDefinedResult_ReturnsResultFromPipeline(int dividend, int divisor, int expectedValue, string? expectedError)
    {
        // Arrange
        var services = new ServiceCollection()
            .AddTransient<IRequestHandler<Divide, Outcome<int>>, DivideHandler>()
            .AddSecureHiveMediator();

        await using var provider = services.BuildServiceProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        // Act
        var outcome = await mediator.SendAsync(new Divide(dividend, divisor), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new Outcome<int>(expectedValue, expectedError), outcome);
    }

    [Fact]
    public async Task SendAsync_RegisteredGlobalBehavior_RunsOnlyAppliedBehaviors()
    {
        // Arrange
        var events = new List<string>();
        var services = new ServiceCollection()
            .AddSingleton(events)
            .AddTransient<IRequestHandler<RegisteredCommand>, RegisteredHandler>()
            .AddGlobalPipelineBehavior(typeof(RegisteredBehavior<>))
            .AddSecureHiveMediator();

        await using var provider = services.BuildServiceProvider();
        var mediator = provider.GetRequiredService<IMediator>();

        // Act
        await mediator.SendAsync(new RegisteredCommand(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["registered", "handler"], events);
    }

    private sealed class Counter
    {
        public int Value { get; set; }
    }

    private sealed class IncrementCounterHandler(Counter counter) : ICommandHandler<IncrementCounter>
    {
        public ValueTask HandleAsync(IncrementCounter request, CancellationToken cancellationToken = default)
        {
            counter.Value += request.Amount;

            return ValueTask.CompletedTask;
        }
    }

    private sealed class GetCounterHandler(Counter counter) : IQueryHandler<GetCounter, int>
    {
        public ValueTask<int> HandleAsync(GetCounter request, CancellationToken cancellationToken = default) => ValueTask.FromResult(counter.Value);
    }

    [GlobalPipelineBehavior]
    internal sealed class EventRequestBehavior<TRequest> : IPipelineBehavior<TRequest>
        where TRequest : ICounterEventRequest
    {
        public static async ValueTask HandleAsync(
            IServiceProvider serviceProvider,
            TRequest request,
            RequestHandlerDelegate next,
            CancellationToken cancellationToken = default)
        {
            var events = serviceProvider.GetRequiredService<List<string>>();
            events.Add($"before {typeof(TRequest).Name}");
            await next();
            events.Add($"after {typeof(TRequest).Name}");
        }
    }
}

internal interface ICounterEventRequest : IRequest;

internal sealed record IncrementCounter(int Amount) : ICommand, ICounterEventRequest;

internal sealed record GetCounter : IQuery<int>;

public sealed record SpecificCounterCommand : ICommand;

[PipelineBehavior(typeof(SpecificCounterBehavior))]
public sealed class SpecificCounterHandler : ICommandHandler<SpecificCounterCommand>
{
    public ValueTask HandleAsync(SpecificCounterCommand request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}

public sealed class SpecificCounterBehavior : IPipelineBehavior<SpecificCounterCommand>
{
    static async ValueTask IPipelineBehavior<SpecificCounterCommand>.HandleAsync(
        IServiceProvider serviceProvider,
        SpecificCounterCommand request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken)
    {
        var events = serviceProvider.GetRequiredService<List<string>>();
        events.Add("specific before");
        await next();
        events.Add("specific after");
    }
}

public sealed record OrderedCounterCommand : ICommand;

[PipelineBehavior(typeof(FirstOrderedCounterBehavior), Order = 1)]
[PipelineBehavior(typeof(SecondOrderedCounterBehavior), Order = 2)]
public sealed class OrderedCounterHandler(List<string> events) : ICommandHandler<OrderedCounterCommand>
{
    public ValueTask HandleAsync(OrderedCounterCommand request, CancellationToken cancellationToken = default)
    {
        events.Add("handler");

        return ValueTask.CompletedTask;
    }
}

public sealed class FirstOrderedCounterBehavior : IPipelineBehavior<OrderedCounterCommand>
{
    public static async ValueTask HandleAsync(
        IServiceProvider serviceProvider,
        OrderedCounterCommand request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        var events = serviceProvider.GetRequiredService<List<string>>();
        events.Add("first before");
        await next();
        events.Add("first after");
    }
}

public sealed class SecondOrderedCounterBehavior : IPipelineBehavior<OrderedCounterCommand>
{
    public static async ValueTask HandleAsync(
        IServiceProvider serviceProvider,
        OrderedCounterCommand request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        var events = serviceProvider.GetRequiredService<List<string>>();
        events.Add("second before");
        await next();
        events.Add("second after");
    }
}

public sealed record Outcome<T>(T? Value, string? Error);

public interface IValidatable
{
    string? Validate();
}

public sealed record Divide(int Dividend, int Divisor) : IQuery<Outcome<int>>, IValidatable
{
    public string? Validate() => Divisor == 0 ? "Divisor must not be zero." : null;
}

public sealed class DivideHandler : IQueryHandler<Divide, Outcome<int>>
{
    public ValueTask<Outcome<int>> HandleAsync(Divide request, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(new Outcome<int>(request.Dividend / request.Divisor, null));
}

[GlobalPipelineBehavior]
public sealed class ValidationBehavior<TRequest, TValue> : IPipelineBehavior<TRequest, Outcome<TValue>>
    where TRequest : IRequest<Outcome<TValue>>, IValidatable
{
    static async ValueTask<Outcome<TValue>> IPipelineBehavior<TRequest, Outcome<TValue>>.HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate<Outcome<TValue>> next,
        CancellationToken cancellationToken)
        => request.Validate() is { } error ? new(default, error) : await next();
}

public interface IRegisteredRequest : IRequest;

public sealed record RegisteredCommand : ICommand, IRegisteredRequest;

public sealed class RegisteredHandler(List<string> events) : ICommandHandler<RegisteredCommand>
{
    public ValueTask HandleAsync(RegisteredCommand request, CancellationToken cancellationToken = default)
    {
        events.Add("handler");

        return ValueTask.CompletedTask;
    }
}

public sealed class RegisteredBehavior<TRequest> : IPipelineBehavior<TRequest>
    where TRequest : IRegisteredRequest
{
    public static ValueTask HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        serviceProvider.GetRequiredService<List<string>>().Add("registered");

        return next();
    }
}

public sealed class UnappliedBehavior<TRequest> : IPipelineBehavior<TRequest>
    where TRequest : IRegisteredRequest
{
    public static ValueTask HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        serviceProvider.GetRequiredService<List<string>>().Add("unapplied");

        return next();
    }
}
