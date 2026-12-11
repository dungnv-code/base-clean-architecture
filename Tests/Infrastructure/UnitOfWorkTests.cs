using Infrastructure.Persistence;

namespace Basebe.Tests.Infrastructure;

public class UnitOfWorkTests
{
    [Fact]
    public async Task CommitAsync_WithoutBegin_Throws()
    {
        await using var context = TestDbContextFactory.Create();
        await using var sut = new UnitOfWork(context);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.CommitAsync());
    }

    [Fact]
    public async Task BeginTransactionAsync_CalledTwice_Throws()
    {
        await using var context = TestDbContextFactory.Create();
        await using var sut = new UnitOfWork(context);

        await sut.BeginTransactionAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.BeginTransactionAsync());
    }

    [Fact]
    public async Task BeginThenCommit_Succeeds_AndSecondCommitThrows()
    {
        await using var context = TestDbContextFactory.Create();
        await using var sut = new UnitOfWork(context);

        await sut.BeginTransactionAsync();
        await sut.CommitAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.CommitAsync());
    }

    [Fact]
    public async Task RollbackAsync_WithoutBegin_IsNoOp()
    {
        await using var context = TestDbContextFactory.Create();
        await using var sut = new UnitOfWork(context);

        await sut.RollbackAsync();

        await sut.RollbackAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.CommitAsync());
    }

    [Fact]
    public async Task BeginThenRollback_Succeeds()
    {
        await using var context = TestDbContextFactory.Create();
        await using var sut = new UnitOfWork(context);

        await sut.BeginTransactionAsync();
        await sut.RollbackAsync();
        await sut.RollbackAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.CommitAsync());
    }

    [Fact]
    public async Task DisposeAsync_AfterBegin_DoesNotThrow()
    {
        var context = TestDbContextFactory.Create();
        var sut = new UnitOfWork(context);

        await sut.BeginTransactionAsync();
        await sut.DisposeAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.CommitAsync());

        await context.DisposeAsync();
    }
}
