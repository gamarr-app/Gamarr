using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Seeded user-flow fixtures. They also carry the base "AutomationTest"
    /// category (inherited), so the blocking CI filter must exclude this one
    /// explicitly. They run in their own non-blocking CI step until they pass.
    /// </summary>
    public class FlowAutomationTestAttribute : CategoryAttribute
    {
        public FlowAutomationTestAttribute()
            : base("FlowAutomationTest")
        {
        }
    }
}
