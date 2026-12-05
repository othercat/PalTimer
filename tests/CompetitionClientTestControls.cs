using System;
using System.Linq;
using System.Threading;

namespace Pal98Timer
{
    internal sealed partial class CompetitionClient
    {
        // Protocol fixtures advance scheduled work to exercise independent responses.
        internal void Retry()
        {
            commands.Enqueue(() => {
                waitingForGameRestart = false;
                registrationRejected = false; nextRegister = DateTime.MinValue; registeredKey = ""; nextQuery = DateTime.MinValue;
                registrationStatus = 0; registrationFailure = "无法连接联机服务器";
                approvals.Clear();
                candidates.Clear();
                RetryLiveConnection();
                if (gameManaged && observedGame != null && !readingGameSettings && gameSettingsError.Length != 0)
                    ObserveGameCore(observedGame, Interlocked.Read(ref requestedTarget), true);
                foreach (var record in pending.Where(p => !p.LocalRejected)) { record.Rejected = false; record.NextAttemptUtc = DateTime.MinValue; storage.SavePending(record); }
            });
        }
    }
}
