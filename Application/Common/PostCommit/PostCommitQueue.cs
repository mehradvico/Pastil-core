using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Common.PostCommit
{
    public interface IPostCommitQueue
    {
        bool IsActive { get; }
        void Activate();
        void Deactivate();
        void Add(string name, Func<IServiceProvider, Task> action);
        void Clear();
        void Flush();
    }

    public sealed class PostCommitQueue : IPostCommitQueue
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<PostCommitQueue> _logger;
        private readonly List<(string Name, Func<IServiceProvider, Task> Action)> _items = new();
        private readonly object _gate = new();

        public PostCommitQueue(IServiceScopeFactory scopeFactory, ILogger<PostCommitQueue> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        private volatile bool _active;

        public bool IsActive => _active;
        public void Activate() => _active = true;
        public void Deactivate() => _active = false;

        public void Add(string name, Func<IServiceProvider, Task> action)
        {
            lock (_gate)
                _items.Add((name, action));
        }

        public void Clear()
        {
            lock (_gate)
                _items.Clear();
        }

        public void Flush()
        {
            List<(string Name, Func<IServiceProvider, Task> Action)> batch;
            lock (_gate)
            {
                if (_items.Count == 0)
                    return;
                batch = new(_items);
                _items.Clear();
            }

            _ = Task.Run(async () =>
            {
                foreach (var (name, action) in batch)
                {
                    try
                    {
                        using var scope = _scopeFactory.CreateScope();
                        await action(scope.ServiceProvider);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Post-commit action {ActionName} failed.", name);
                    }
                }
            });
        }
    }
}
