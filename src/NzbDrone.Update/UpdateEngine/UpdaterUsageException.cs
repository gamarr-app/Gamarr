using NzbDrone.Common.Exceptions;

namespace NzbDrone.Update.UpdateEngine
{
    public class UpdaterUsageException : NzbDroneException, IEnvironmentalException
    {
        public UpdaterUsageException(string message, params object[] args)
            : base(message + " Gamarr starts this program itself. To update, use System > Updates in Gamarr.", args)
        {
        }
    }
}
