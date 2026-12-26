using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Exceptions;
using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    /// <summary>
    /// Whether a manual import run is a failed command.
    /// </summary>
    internal static class ManualImportOutcome
    {
        public static void ThrowIfNothingImported(List<ImportResult> imported)
        {
            // A run where nothing was imported must not finish as a success:
            // the UI closes the modal on completion and the user sees nothing
            // happen (gamarr-app/Gamarr#276). Partial success stays a success.
            if (imported.Count > 0 && imported.All(i => i.Result != ImportResultType.Imported))
            {
                var reasons = imported
                    .SelectMany(i => i.Errors)
                    .Distinct()
                    .ToList();

                var failureMessage = string.Format(
                    "Manual import failed for {0} file(s): {1}",
                    imported.Count,
                    reasons.Any() ? string.Join("; ", reasons) : "see the log for details");

                // Hand Sentry the first cause that points at a Gamarr bug so it
                // gets a real stack. When every cause is the user's environment
                // or a deliberate refusal, there is nothing for us to fix.
                var bug = imported
                    .Select(i => i.Exception)
                    .FirstOrDefault(e => e != null && !IsEnvironmentalImportFailure(e));

                if (bug != null)
                {
                    throw new CommandFailedException(failureMessage, bug);
                }

                throw new ManualImportRefusedException(failureMessage);
            }
        }

        // A failed import whose cause is the user's own setup rather than a Gamarr
        // bug: a marked environmental exception (root folder gone, recycle bin
        // missing), an existing destination, or a disk the OS refused (read-only,
        // full, permissions). Classified by type and errno, never by message.
        private static bool IsEnvironmentalImportFailure(Exception exception)
        {
            return exception is IEnvironmentalException ||
                   exception is DestinationAlreadyExistsException ||
                   DiskErrors.IsEnvironmental(exception);
        }
    }
}
