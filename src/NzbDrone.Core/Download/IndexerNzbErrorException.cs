namespace NzbDrone.Core.Download
{
    // The indexer answered the NZB request with its own error document (grab limit,
    // bad API key, release removed) instead of an NZB. That is the indexer's state,
    // not a Gamarr bug, so SentryTarget filters it by name while every other
    // InvalidNzbException (an NZB we could not parse) is still reported.
    public class IndexerNzbErrorException : InvalidNzbException
    {
        public IndexerNzbErrorException(string code, string description)
            : base("Invalid NZB: Contains indexer error: {0} - {1}", code, description)
        {
        }
    }
}
