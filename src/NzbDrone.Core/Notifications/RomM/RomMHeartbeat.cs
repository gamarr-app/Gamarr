namespace NzbDrone.Core.Notifications.RomM
{
    public class RomMHeartbeat
    {
        public RomMSystemInfo System { get; set; }
    }

    public class RomMSystemInfo
    {
        public string Version { get; set; }
    }
}
