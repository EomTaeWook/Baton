using Baton.Core;
using Baton.Server.Enums;

namespace Baton.Server.Internals
{
    internal class ServerAccess
    {
        internal string LocalKey { get; }
        // 로컬 전용 서버에서는 비어 있다.
        internal string TeamKey { get; }

        internal ServerAccess(string localKey, string teamKey)
        {
            LocalKey = localKey;
            TeamKey = teamKey;
        }

        internal AccessRole FindRole(ServerRequest request)
        {
            if (request.Operation != ServerOperation.Connect)
            {
                return AccessRole.None;
            }
            if (AccessKey.Matches(request.Key, LocalKey) == true)
            {
                return AccessRole.Local;
            }
            if (AccessKey.Matches(request.Key, TeamKey) == true)
            {
                return AccessRole.Team;
            }
            return AccessRole.None;
        }
    }
}
