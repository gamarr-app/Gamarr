using NzbDrone.Common.Exceptions;
using NzbDrone.Core.Messaging.Commands;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    // A manual import where nothing was imported and every reason is the user's
    // situation or a deliberate refusal (a guard rejection, a file that is gone,
    // a destination that exists, a read-only or full disk), not a Gamarr fault.
    // Still a CommandFailedException so the UI shows the message; marked
    // environmental so Sentry does not report it.
    public class ManualImportRefusedException : CommandFailedException, IEnvironmentalException
    {
        public ManualImportRefusedException(string message)
            : base(message)
        {
        }
    }
}
