using System;
using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.Tests.ContractEffectPipelineRegression
{
    /// <summary>
    /// An in-memory <see cref="IContractEffectLedgerStore"/>: holds the last saved text (null once
    /// deleted), counts every write, and fails on demand.
    /// </summary>
    internal sealed class FakeLedgerStore : IContractEffectLedgerStore
    {
        internal string Stored;
        internal bool Throw;
        internal int Saves;
        internal int Deletes;

        internal int Writes => Saves + Deletes;

        public void Save(string encoded)
        {
            if (Throw)
                throw new InvalidOperationException("store unavailable");
            Saves++;
            Stored = encoded;
        }

        public void Delete()
        {
            if (Throw)
                throw new InvalidOperationException("store unavailable");
            Deletes++;
            Stored = null;
        }
    }
}
