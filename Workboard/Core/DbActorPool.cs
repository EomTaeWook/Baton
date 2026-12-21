using Dignus.Actor.Core;
using Dignus.Collections;
using Dignus.DependencyInjection;
using Dignus.DependencyInjection.Extensions;

namespace Workboard.Core
{
    internal class DbActorPool : IDisposable
    {
        private readonly ActorSystem _actorSystem;
        private readonly ArrayQueue<DbActor> _dbActors = new();
        private readonly Lock _disposeLock = new();
        private int _index;

        internal static IServiceProvider CreateServices()
        {
            ServiceContainer container = new();
            container.RegisterType<ActorSystem, ActorSystem>(LifeScope.Singleton);
            container.RegisterType(provider => new DbActorPool(provider.GetService<ActorSystem>()), LifeScope.Singleton);
            container.RegisterType(provider => provider.GetService<DbActorPool>().GetDbActor(), LifeScope.Transient);
            return container.Build();
        }

        private DbActorPool(ActorSystem actorSystem)
        {
            _actorSystem = actorSystem;
            _actorSystem.OnDeadLetterDetected += DbActor.OnDeadLetter;
            try
            {
                for (var index = 0; index < _actorSystem.DispatcherCount; index++)
                {
                    DbActor dbActor = new();
                    _actorSystem.SpawnOnDispatcher(() => dbActor, index);
                    _dbActors.Add(dbActor);
                }
            }
            catch
            {
                _actorSystem.OnDeadLetterDetected -= DbActor.OnDeadLetter;
                _actorSystem.Dispose();
                throw;
            }
        }

        private DbActor GetDbActor()
        {
            while (true)
            {
                var currentIndex = Volatile.Read(ref _index);
                var nextIndex = currentIndex + 1;
                if (nextIndex >= _dbActors.Count)
                {
                    nextIndex = 0;
                }
                if (Interlocked.CompareExchange(ref _index, nextIndex, currentIndex) == currentIndex)
                {
                    return _dbActors[currentIndex];
                }
            }
        }

        public void Dispose()
        {
            foreach (var actor in _dbActors)
            {
                if (actor.IsDispatcherThread)
                {
                    throw new InvalidOperationException("실행 중인 DB 작업 안에서는 DbActorPool을 종료할 수 없습니다.");
                }
            }
            lock (_disposeLock)
            {
                foreach (var actor in _dbActors)
                {
                    actor.StopAccepting();
                }
                foreach (var actor in _dbActors)
                {
                    actor.WaitForCompletion();
                }
                _actorSystem.OnDeadLetterDetected -= DbActor.OnDeadLetter;
                _actorSystem.Dispose();
            }
        }
    }
}
