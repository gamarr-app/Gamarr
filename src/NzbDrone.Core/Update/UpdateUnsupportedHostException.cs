using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.Update
{
    public class UpdateUnsupportedHostException : UpdateFailedException, IEnvironmentalException
    {
        public UpdateUnsupportedHostException(string message, params object[] args)
            : base(message, args)
        {
        }
    }
}
