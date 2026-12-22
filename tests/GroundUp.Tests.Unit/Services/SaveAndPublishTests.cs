using FluentAssertions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using GroundUp.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services;

/// <summary>
/// <see cref="BaseService"/>'s save-and-publish helper (GU-125): the save and the publish run inside the unit of work;
/// nothing is published for a failed save; the result is the save's.
/// </summary>
public sealed class SaveAndPublishTests
{
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private bool _inTransaction;

    public SaveAndPublishTests()
    {
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task<OperationResult<string>>>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                _inTransaction = true;
                try { return await call.Arg<Func<CancellationToken, Task<OperationResult<string>>>>()(CancellationToken.None); }
                finally { _inTransaction = false; }
            });
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task<OperationResult<bool>>>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                _inTransaction = true;
                try { return await call.Arg<Func<CancellationToken, Task<OperationResult<bool>>>>()(CancellationToken.None); }
                finally { _inTransaction = false; }
            });
    }

    private Sut Create() => new(_bus, new ServiceCollection().BuildServiceProvider(), _unitOfWork);

    [Fact]
    public async Task ASucceededSave_PublishesItsEvent_InsideTheTransaction()
    {
        var publishedInside = false;
        _bus.PublishAsync(Arg.Any<EntityCreatedEvent<string>>(), Arg.Any<CancellationToken>()).Returns(_ => { publishedInside = _inTransaction; return Task.CompletedTask; });

        var result = await Create().SaveAsync(OperationResult<string>.Ok("saved", statusCode: 201));

        result.StatusCode.Should().Be(201);
        result.Data.Should().Be("saved");
        publishedInside.Should().BeTrue();
        await _bus.Received(1).PublishAsync(Arg.Is<EntityCreatedEvent<string>>(e => e.Entity == "saved"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFailedSave_PublishesNothing_AndIsReturned()
    {
        var result = await Create().SaveAsync(OperationResult<string>.Fail("No", 409));

        result.StatusCode.Should().Be(409);
        await _bus.DidNotReceiveWithAnyArgs().PublishAsync<EntityCreatedEvent<string>>(default!, default);
    }

    [Fact]
    public async Task AFailedPublish_FailsTheOperation_SoTheTransactionRollsBack()
    {
        _bus.PublishAsync(Arg.Any<EntityCreatedEvent<string>>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("outbox down")));

        var save = () => Create().SaveAsync(OperationResult<string>.Ok("saved"));

        await save.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ADelete_PublishesWhenItSucceeds_AndKeepsItsStatus()
    {
        var id = Guid.NewGuid();

        var ok = await Create().DeleteAsync(OperationResult.Ok(statusCode: 204), id);
        var failed = await Create().DeleteAsync(OperationResult.Fail("Gone", 404), Guid.NewGuid());

        ok.StatusCode.Should().Be(204);
        failed.StatusCode.Should().Be(404);
        await _bus.Received(1).PublishAsync(Arg.Is<EntityDeletedEvent<string>>(e => e.EntityId == id), Arg.Any<CancellationToken>());
    }

    private sealed class Sut(IEventBus bus, IServiceProvider services, IUnitOfWork unitOfWork) : BaseService(bus, services)
    {
        public Task<OperationResult<string>> SaveAsync(OperationResult<string> saved)
            => SaveAndPublishAsync(unitOfWork, _ => Task.FromResult(saved), data => new EntityCreatedEvent<string> { Entity = data });

        public Task<OperationResult> DeleteAsync(OperationResult deleted, Guid id)
            => SaveAndPublishAsync(unitOfWork, _ => Task.FromResult(deleted), () => new EntityDeletedEvent<string> { EntityId = id });
    }
}