namespace NzbDrone.Core.Download
{
    // What came of handing one decision to a download client: the verdict, and for the verdicts
    // that mean "it did not happen" the reason, so a caller that grabs inside a request can say
    // why instead of pointing at the log.
    public readonly struct GrabOutcome
    {
        public GrabOutcome(ProcessedDecisionResult result, string message = null)
        {
            Result = result;
            Message = message;
        }

        public ProcessedDecisionResult Result { get; }
        public string Message { get; }
    }
}
