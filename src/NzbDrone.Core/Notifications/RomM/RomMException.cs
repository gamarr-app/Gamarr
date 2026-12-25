using System;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.Notifications.RomM
{
    public class RomMException : NzbDroneException
    {
        public RomMException(string message, params object[] args)
            : base(message, args)
        {
        }

        public RomMException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
