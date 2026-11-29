using System.Net;
using NzbDrone.Core.Exceptions;

namespace NzbDrone.Core.Profiles.Qualities
{
    // A client exception so the API answers 409 with this message instead of a
    // generic 500 that the UI cannot explain.
    public class QualityProfileInUseException : NzbDroneClientException
    {
        public QualityProfileInUseException(int profileId, string usedBy)
            : base(HttpStatusCode.Conflict, "Quality profile [{0}] is in use by {1} and cannot be deleted. Assign those to another profile first.", profileId, usedBy)
        {
        }

        public QualityProfileInUseException(int profileId)
            : this(profileId, "games, import lists or collections")
        {
        }
    }
}
