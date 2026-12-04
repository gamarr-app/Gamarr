using NUnit.Framework;

namespace NzbDrone.Automation.Test
{
    /// <summary>
    /// Seeded user-flow fixtures. They also carry the base "AutomationTest"
    /// category (inherited), so the blocking CI filter must exclude this one
    /// explicitly. They run in their own CI step.
    /// </summary>
    public class FlowAutomationTestAttribute : CategoryAttribute
    {
        public FlowAutomationTestAttribute()
            : base("FlowAutomationTest")
        {
        }
    }
}
