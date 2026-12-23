using Microsoft.Extensions.DependencyInjection;
using SecureHive.ErrorOr;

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

    private sealed class Counter
    {
        public int Value { get; set; }
    }

    private sealed class IncrementCounterHandler(Counter counter) : ICommandHandler<IncrementCounter>
    {
        public ValueTask<ErrorOr<Success>> HandleAsync(IncrementCounter request, CancellationToken cancellationToken = default)
        {
            counter.Value += request.Amount;

            return ValueTask.FromResult<ErrorOr<Success>>(Result.Success);
        }
    }

    private sealed class GetCounterHandler(Counter counter) : IQueryHandler<GetCounter, int>
    {
        public ValueTask<ErrorOr<int>> HandleAsync(GetCounter request, CancellationToken cancellationToken = default) => ValueTask.FromResult<ErrorOr<int>>(counter.Value);
    }

    internal sealed class EventRequestBehavior<TRequest> : IPipelineBehavior<TRequest>
        where TRequest : ICounterEventRequest
    {
        public static async ValueTask<ErrorOr<Success>> HandleAsync(
            IServiceProvider serviceProvider,
            TRequest request,
            RequestHandlerDelegate next,
            CancellationToken cancellationToken = default)
        {
            var events = serviceProvider.GetRequiredService<List<string>>();
            events.Add($"before {typeof(TRequest).Name}");
            var result = await next();
            events.Add($"after {typeof(TRequest).Name}");

            return result;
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
    public ValueTask<ErrorOr<Success>> HandleAsync(SpecificCounterCommand request, CancellationToken cancellationToken = default) => ValueTask.FromResult<ErrorOr<Success>>(Result.Success);
}

public sealed class SpecificCounterBehavior : IPipelineBehavior<SpecificCounterCommand>
{
    public static async ValueTask<ErrorOr<Success>> HandleAsync(
        IServiceProvider serviceProvider,
        SpecificCounterCommand request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        var events = serviceProvider.GetRequiredService<List<string>>();
        events.Add("specific before");
        var result = await next();
        events.Add("specific after");

        return result;
    }
}

public sealed record OrderedCounterCommand : ICommand;

[PipelineBehavior(typeof(FirstOrderedCounterBehavior), Order = 1)]
[PipelineBehavior(typeof(SecondOrderedCounterBehavior), Order = 2)]
public sealed class OrderedCounterHandler(List<string> events) : ICommandHandler<OrderedCounterCommand>
{
    public ValueTask<ErrorOr<Success>> HandleAsync(OrderedCounterCommand request, CancellationToken cancellationToken = default)
    {
        events.Add("handler");

        return ValueTask.FromResult<ErrorOr<Success>>(Result.Success);
    }
}

public sealed class FirstOrderedCounterBehavior : IPipelineBehavior<OrderedCounterCommand>
{
    public static async ValueTask<ErrorOr<Success>> HandleAsync(
        IServiceProvider serviceProvider,
        OrderedCounterCommand request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        var events = serviceProvider.GetRequiredService<List<string>>();
        events.Add("first before");
        var result = await next();
        events.Add("first after");

        return result;
    }
}

public sealed class SecondOrderedCounterBehavior : IPipelineBehavior<OrderedCounterCommand>
{
    public static async ValueTask<ErrorOr<Success>> HandleAsync(
        IServiceProvider serviceProvider,
        OrderedCounterCommand request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        var events = serviceProvider.GetRequiredService<List<string>>();
        events.Add("second before");
        var result = await next();
        events.Add("second after");

        return result;
    }
}
