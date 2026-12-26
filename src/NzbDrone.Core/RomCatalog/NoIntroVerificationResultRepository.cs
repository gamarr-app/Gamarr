using System.Collections.Generic;
using System.Data;
using Dapper;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.RomCatalog
{
    public interface INoIntroVerificationResultRepository : IBasicRepository<NoIntroVerificationResult>
    {
        void ReplaceAll(List<NoIntroVerificationResult> results);
    }

    public class NoIntroVerificationResultRepository : BasicRepository<NoIntroVerificationResult>, INoIntroVerificationResultRepository
    {
        public NoIntroVerificationResultRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        // One transaction, so a failure part way leaves the previous run's
        // results as they were.
        public void ReplaceAll(List<NoIntroVerificationResult> results)
        {
            using var conn = _database.OpenConnection();
            using var tran = conn.BeginTransaction(IsolationLevel.ReadCommitted);

            conn.Execute($"DELETE FROM \"{_table}\"", transaction: tran);

            foreach (var result in results)
            {
                Insert(conn, tran, result);
            }

            tran.Commit();
        }
    }
}
