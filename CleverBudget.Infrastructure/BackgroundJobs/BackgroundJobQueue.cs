using System.Threading.Channels;
using CleverBudget.Core.Interfaces;

namespace CleverBudget.Infrastructure.BackgroundJobs;

public sealed class BackgroundJobQueue : IBackgroundJobQueue
{
    private readonly Channel<BackgroundJob> _channel = Channel.CreateBounded<BackgroundJob>(
        new BoundedChannelOptions(capacity: 500)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

    public void Enqueue(string description, Func<IServiceProvider, CancellationToken, Task> job)
    {
        ArgumentNullException.ThrowIfNull(job);
        _channel.Writer.TryWrite(new BackgroundJob(description, job));
    }

    internal IAsyncEnumerable<BackgroundJob> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    internal sealed record BackgroundJob(string Description, Func<IServiceProvider, CancellationToken, Task> Work);
}
