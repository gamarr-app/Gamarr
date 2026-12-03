using NzbDrone.Common.Exceptions;

namespace NzbDrone.Update.UpdateEngine
{
    public class NotProgramFolderException : NzbDroneException, IEnvironmentalException
    {
        public NotProgramFolderException(string message, params object[] args)
            : base(message, args)
        {
        }
    }
}
