namespace NzbDrone.Core.MediaCover
{
    // Games have multiple screenshots; without an index they all mapped to the
    // same screenshot.jpg (each refresh re-downloaded every one, overwriting the
    // last). Every caller counts over the images list in order, so the file
    // written and the URL handed out agree.
    internal static class ScreenshotNumbering
    {
        // 1, 2, 3 for the screenshots in list order, 0 for any other cover
        public static int Next(MediaCoverTypes coverType, ref int screenshotCount)
        {
            return coverType == MediaCoverTypes.Screenshot ? ++screenshotCount : 0;
        }

        // The first keeps the unindexed name so existing installs don't re-fetch it
        public static string Suffix(int index)
        {
            return index >= 2 ? index.ToString() : "";
        }
    }
}
