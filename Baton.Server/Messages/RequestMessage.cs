using Baton.Core;
using Dignus.Actor.Abstractions;

namespace Baton.Server.Messages
{
    internal class RequestMessage : IActorMessage
    {
        internal required ServerRequest Request { get; init; }
    }
}
