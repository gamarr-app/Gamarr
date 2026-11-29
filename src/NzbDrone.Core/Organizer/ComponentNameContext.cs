using NzbDrone.Core.Games.Components;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Organizer
{
    /// <summary>
    /// What a file is, as far as naming goes: an update of a given version or
    /// a DLC of a given title. A null context means the base game (or anything
    /// that is not an update or DLC), which is named by the standard format.
    /// </summary>
    public class ComponentNameContext
    {
        public GameComponentType Type { get; set; }

        // DLC only. Unknown values stay blank and the tokens degrade.
        public string DlcTitle { get; set; }

        // Update only.
        public GameVersion UpdateVersion { get; set; }

        public static ComponentNameContext ForUpdate(GameVersion version)
        {
            return new ComponentNameContext { Type = GameComponentType.Update, UpdateVersion = version };
        }

        public static ComponentNameContext ForDlc(string title)
        {
            return new ComponentNameContext { Type = GameComponentType.Dlc, DlcTitle = title };
        }
    }
}
